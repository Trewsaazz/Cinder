use std::fs::File;
use std::io::{self, Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::sync::{
    Mutex,
    atomic::{AtomicU64, Ordering},
};
use std::time::SystemTime;

use crate::line_index::{IndexProgress, LineIndex, SCAN_BYTES};
use crate::text_format::{DETECTION_BYTES, Encoding, FormatOptions, TextFormat};

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct LineSlice {
    pub length: u64,
    pub offset: u64,
    pub written: usize,
}

const SAMPLE_BYTES: u64 = 4096;

#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum FileChange {
    Unchanged = 0,
    Appended = 1,
    Replaced = 2,
    Waiting = 3,
}

struct Snapshot {
    modified: Option<SystemTime>,
    head: Vec<u8>,
    tail: Vec<u8>,
}

impl Snapshot {
    fn capture(file: &mut File, length: u64, modified: Option<SystemTime>) -> io::Result<Self> {
        let count = length.min(SAMPLE_BYTES) as usize;
        let mut head = vec![0; count];
        let mut tail = vec![0; count];
        file.seek(SeekFrom::Start(0))?;
        file.read_exact(&mut head)?;
        file.seek(SeekFrom::Start(length - count as u64))?;
        file.read_exact(&mut tail)?;
        Ok(Self {
            modified,
            head,
            tail,
        })
    }

    fn matches(&self, file: &mut File, length: u64) -> io::Result<bool> {
        let current = Self::capture(file, length, None)?;
        Ok(self.head == current.head && self.tail == current.tail)
    }
}

/// A read-only snapshot with an explicitly refreshable length and a sparse line index.
pub struct FileSession {
    file: Mutex<File>,
    path: PathBuf,
    length: AtomicU64,
    snapshot: Mutex<Snapshot>,
    index: Mutex<LineIndex>,
    format: TextFormat,
}

impl FileSession {
    pub fn open(path: &Path, options: FormatOptions) -> io::Result<Self> {
        let mut file = File::open(path)?;
        let metadata = file.metadata()?;
        if !metadata.is_file() {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "Not a regular file",
            ));
        }
        let mut prefix = vec![0; metadata.len().min(DETECTION_BYTES as u64) as usize];
        file.read_exact(&mut prefix)?;
        let format = TextFormat::detect(&prefix, metadata.len() == prefix.len() as u64, options);
        let snapshot = Snapshot::capture(&mut file, metadata.len(), metadata.modified().ok())?;
        if !prefix.starts_with(&snapshot.head) {
            return Err(changed_error());
        }
        let session = Self {
            file: Mutex::new(file),
            path: path.to_owned(),
            length: AtomicU64::new(metadata.len()),
            snapshot: Mutex::new(snapshot),
            index: Mutex::new(LineIndex::new(format)),
            format,
        };
        session.check_snapshot(&mut session.file.lock().unwrap())?;
        Ok(session)
    }

    pub fn length(&self) -> u64 {
        self.length.load(Ordering::Acquire)
    }

    pub fn format(&self) -> TextFormat {
        self.format
    }

    /// Reads into caller-owned storage without allocating a file-sized buffer.
    pub fn read(&self, offset: u64, buffer: &mut [u8]) -> io::Result<usize> {
        self.read_buffer(offset, buffer, false)
    }

    fn read_buffer(&self, offset: u64, buffer: &mut [u8], mapping: bool) -> io::Result<usize> {
        let mut file = self
            .file
            .lock()
            .map_err(|_| io::Error::other("File session is unavailable"))?;
        self.check_snapshot(&mut file)?;
        let count = self
            .length()
            .saturating_sub(offset)
            .min(buffer.len() as u64) as usize;
        if count == 0 {
            return Ok(0);
        }
        if !mapping || !try_mapped_read(&file, offset, &mut buffer[..count]) {
            file.seek(SeekFrom::Start(offset))?;
            file.read_exact(&mut buffer[..count])?;
        }
        self.check_snapshot(&mut file)?;
        Ok(count)
    }

    fn check_snapshot(&self, file: &mut File) -> io::Result<()> {
        let metadata = file.metadata()?;
        let length = self.length();
        let snapshot = self.snapshot.lock().map_err(|_| changed_error())?;
        if metadata.len() < length
            || (metadata.len() == length && metadata.modified().ok() != snapshot.modified)
        {
            return Err(changed_error());
        }
        // While a writer appends, keep reading only the captured prefix of the file. Check its
        // boundary samples before accepting a changed length, so rapid truncate/regrow is caught.
        if metadata.len() > length && !snapshot.matches(file, length)? {
            return Err(changed_error());
        }
        Ok(())
    }

    pub fn refresh(&self) -> io::Result<FileChange> {
        // Use the same lock order as index_next (index -> file -> snapshot).
        let mut index = self
            .index
            .lock()
            .map_err(|_| io::Error::other("Line index is unavailable"))?;
        let mut file = self
            .file
            .lock()
            .map_err(|_| io::Error::other("File session is unavailable"))?;
        let current = match File::open(&self.path) {
            Ok(file) => file,
            Err(error) if error.kind() == io::ErrorKind::NotFound => {
                return Ok(FileChange::Waiting);
            }
            Err(error) => return Err(error),
        };
        if !same_file(&file, &current)? {
            return Ok(FileChange::Replaced);
        }
        let metadata = file.metadata()?;
        let old_length = self.length();
        let length = metadata.len();
        let modified = metadata.modified().ok();
        let mut snapshot = self.snapshot.lock().map_err(|_| changed_error())?;
        if length < old_length
            || !snapshot.matches(&mut file, old_length)?
            || (length == old_length && modified != snapshot.modified)
            || (old_length == 0 && length != 0)
        {
            return Ok(FileChange::Replaced);
        }
        if length == old_length {
            return Ok(FileChange::Unchanged);
        }
        let updated = Snapshot::capture(&mut file, length, modified)?;
        if file.metadata()?.len() < length || !snapshot.matches(&mut file, old_length)? {
            return Ok(FileChange::Replaced);
        }
        // If a UTF-16 code unit was incomplete at the previous EOF, rescan that byte with its
        // appended partner. Recover CR context from the preceding complete code unit.
        let rewind = self.format.unit_bytes() == 2 && old_length % 2 != 0;
        let previous_cr = if rewind && old_length >= 3 {
            let mut pair = [0; 2];
            file.seek(SeekFrom::Start(old_length - 3))?;
            file.read_exact(&mut pair)?;
            self.format.ends_with_cr(&pair)
        } else {
            false
        };
        index.extend(old_length, rewind, previous_cr);
        *snapshot = updated;
        self.length.store(length, Ordering::Release);
        Ok(FileChange::Appended)
    }

    pub fn index_next(&self) -> io::Result<IndexProgress> {
        let mut index = self
            .index
            .lock()
            .map_err(|_| io::Error::other("Line index is unavailable"))?;
        if !index.progress().finished() {
            let mut buffer = vec![
                0;
                SCAN_BYTES.min(
                    self.length().saturating_sub(index.progress().bytes_scanned) as usize
                )
            ];
            let count = self.read_buffer(index.progress().bytes_scanned, &mut buffer, true)?;
            index.scan(&buffer[..count], self.length());
        }
        Ok(index.progress())
    }

    fn locate_line(&self, line: u64, checkpoint: (u64, u64)) -> io::Result<u64> {
        let (mut current, mut offset) = checkpoint;
        if current == line {
            return Ok(offset);
        }
        let mut scratch = vec![0; 64 * 1024];
        let mut previous_cr = false;
        while current < line {
            let count = self.read(offset, &mut scratch)?;
            if count == 0 {
                return Err(io::Error::other("Line no longer available"));
            }
            let mut found = None;
            self.format
                .visit_newlines(&scratch[..count], previous_cr, |end, crlf| {
                    if self.format.accepts(crlf) {
                        current += 1;
                        if current == line {
                            found = Some(offset + end as u64);
                            return true;
                        }
                    }
                    false
                });
            if let Some(position) = found {
                return Ok(position);
            }
            previous_cr = self.format.ends_with_cr(&scratch[..count]);
            offset += count as u64;
        }
        Ok(offset)
    }

    fn line_bounds(&self, line: u64) -> io::Result<(u64, u64)> {
        let (first, next, indexed_end) = {
            let index = self
                .index
                .lock()
                .map_err(|_| io::Error::other("Line index is unavailable"))?;
            let first = index.checkpoint(line)?;
            let next = if line + 1 < index.progress().line_count {
                Some(index.checkpoint(line + 1)?)
            } else {
                None
            };
            (first, next, index.indexed_end())
        };
        let start = self.locate_line(line, first)?;
        let end = match next {
            Some(checkpoint) => self.locate_line(line + 1, checkpoint)?,
            None => indexed_end,
        };
        // A delimiter is at most two code units. For an odd-length UTF-16 final line, the
        // incomplete final byte is text rather than a code unit or a delimiter.
        let unit = self.format.unit_bytes();
        let mut suffix = [0; 4];
        let bytes = (end - start).min((unit * 2) as u64) as usize;
        let mut delimiter = 0;
        if bytes != 0 && (end - start) % unit as u64 == 0 {
            self.read(end - bytes as u64, &mut suffix[..bytes])?;
            self.format
                .visit_newlines(&suffix[..bytes], false, |position, crlf| {
                    if position == bytes && self.format.accepts(crlf) {
                        delimiter = self.format.delimiter_bytes(crlf);
                    }
                    false
                });
        }
        Ok((start, end - delimiter as u64))
    }

    pub fn read_line_slice(
        &self,
        line: u64,
        requested_offset: u64,
        buffer: &mut [u8],
    ) -> io::Result<LineSlice> {
        let (start, end) = self.line_bounds(line)?;
        let length = end - start;
        let offset = self.align_character(start, length, requested_offset.min(length))?;
        let limit = self.align_character(
            start,
            length,
            offset.saturating_add(buffer.len() as u64).min(length),
        )?;
        let written = self.read(start + offset, &mut buffer[..(limit - offset) as usize])?;
        Ok(LineSlice {
            length,
            offset,
            written,
        })
    }

    // At most a few bytes of look-behind/forward are needed to avoid splitting a valid UTF-8
    // scalar or UTF-16 surrogate pair. Invalid code units remain decodable with replacement.
    fn align_character(&self, start: u64, length: u64, offset: u64) -> io::Result<u64> {
        if offset == 0 || offset == length {
            return Ok(offset);
        }
        match self.format.encoding {
            Encoding::Windows1252 => Ok(offset),
            Encoding::Utf8 => {
                let probe = offset.saturating_sub(3);
                let mut bytes = [0; 7];
                let count = (length - probe).min(bytes.len() as u64) as usize;
                self.read(start + probe, &mut bytes[..count])?;
                let position = (offset - probe) as usize;
                if bytes[position] & 0xc0 != 0x80 {
                    return Ok(offset);
                }
                for candidate in (0..position).rev() {
                    let width = match bytes[candidate] {
                        0xc2..=0xdf => 2,
                        0xe0..=0xef => 3,
                        0xf0..=0xf4 => 4,
                        _ => continue,
                    };
                    if candidate + width > position
                        && candidate + width <= count
                        && str::from_utf8(&bytes[candidate..candidate + width]).is_ok()
                    {
                        return Ok(probe + candidate as u64);
                    }
                }
                Ok(offset)
            }
            Encoding::Utf16Le | Encoding::Utf16Be => {
                let aligned = offset & !1;
                if aligned >= 2 && aligned + 2 <= length {
                    let mut pair = [0; 4];
                    self.read(start + aligned - 2, &mut pair)?;
                    let unit = |a, b| {
                        if self.format.encoding == Encoding::Utf16Le {
                            u16::from_le_bytes([a, b])
                        } else {
                            u16::from_be_bytes([a, b])
                        }
                    };
                    if (0xd800..=0xdbff).contains(&unit(pair[0], pair[1]))
                        && (0xdc00..=0xdfff).contains(&unit(pair[2], pair[3]))
                    {
                        return Ok(aligned - 2);
                    }
                }
                Ok(aligned)
            }
        }
    }

    #[cfg(test)]
    pub fn read_line(&self, line: u64, buffer: &mut [u8]) -> io::Result<(usize, bool)> {
        let slice = self.read_line_slice(line, 0, buffer)?;
        Ok((slice.written, (slice.written as u64) < slice.length))
    }
}

fn changed_error() -> io::Error {
    io::Error::other(
        "The file changed while open. Reopen it or resume following to update the view.",
    )
}

#[cfg(windows)]
fn same_file(first: &File, second: &File) -> io::Result<bool> {
    use std::os::windows::io::{AsRawHandle, RawHandle};
    // BY_HANDLE_FILE_INFORMATION contains 13 DWORDs, including FILETIMEs (two DWORDs each).
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn GetFileInformationByHandle(file: RawHandle, info: *mut u32) -> i32;
    }
    let identity = |file: &File| -> io::Result<[u32; 3]> {
        let mut info = [0u32; 13];
        if unsafe { GetFileInformationByHandle(file.as_raw_handle(), info.as_mut_ptr()) } == 0 {
            return Err(io::Error::last_os_error());
        }
        Ok([info[7], info[11], info[12]])
    };
    Ok(identity(first)? == identity(second)?)
}

#[cfg(unix)]
fn same_file(first: &File, second: &File) -> io::Result<bool> {
    use std::os::unix::fs::MetadataExt;
    let first = first.metadata()?;
    let second = second.metadata()?;
    Ok((first.dev(), first.ino()) == (second.dev(), second.ino()))
}

#[cfg(windows)]
fn try_mapped_read(file: &File, offset: u64, buffer: &mut [u8]) -> bool {
    use memmap2::MmapOptions;
    use std::ffi::c_void;
    use std::os::windows::io::{AsRawHandle, FromRawHandle, RawHandle};

    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn ReOpenFile(original: RawHandle, access: u32, sharing: u32, flags: u32) -> RawHandle;
        fn GetCurrentProcess() -> RawHandle;
        fn ReadProcessMemory(
            process: RawHandle,
            source: *const c_void,
            destination: *mut c_void,
            length: usize,
            read: *mut usize,
        ) -> i32;
    }

    // Reopen the same file object rather than its path, so a replacement cannot be mapped by mistake.
    // Deny write/delete sharing only for the lifetime of this bounded mapping. A log already open for
    // writing cannot acquire this handle; use normal reads in that case.
    const GENERIC_READ: u32 = 0x80000000;
    const FILE_SHARE_READ: u32 = 1;
    let handle = unsafe { ReOpenFile(file.as_raw_handle(), GENERIC_READ, FILE_SHARE_READ, 0) };
    if handle as isize == -1 {
        return false;
    }
    let stable = unsafe { File::from_raw_handle(handle) };
    if stable.metadata().map_or(true, |metadata| {
        metadata.len() < offset + buffer.len() as u64
    }) {
        return false;
    }
    // Keep mapped bytes as raw memory and let Windows copy them into owned storage. This avoids
    // constructing Rust references to external file memory and permits an inaccessible page to
    // return an error. The restrictive handle remains open until the raw mapping is dropped.
    let mapped = MmapOptions::new()
        .offset(offset)
        .len(buffer.len())
        .map_raw_read_only(&stable);
    match mapped {
        Ok(view) => {
            let mut read = 0;
            let copied = unsafe {
                ReadProcessMemory(
                    GetCurrentProcess(),
                    view.as_ptr().cast(),
                    buffer.as_mut_ptr().cast(),
                    buffer.len(),
                    &mut read,
                )
            };
            copied != 0 && read == buffer.len()
        }
        Err(_) => false,
    }
}

#[cfg(not(windows))]
fn try_mapped_read(_file: &File, _offset: u64, _buffer: &mut [u8]) -> bool {
    false
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Write;
    use std::path::PathBuf;
    use std::sync::atomic::{AtomicU64, Ordering};

    struct Fixture(PathBuf);
    impl Fixture {
        fn new() -> Self {
            static NEXT: AtomicU64 = AtomicU64::new(0);
            let path = std::env::temp_dir().join(format!(
                "cinder-index-{}-{}.log",
                std::process::id(),
                NEXT.fetch_add(1, Ordering::Relaxed)
            ));
            Self(path)
        }
    }
    impl Drop for Fixture {
        fn drop(&mut self) {
            let _ = std::fs::remove_file(&self.0);
        }
    }

    #[test]
    fn refreshing_appends_reuses_index_and_recounts_unterminated_line() {
        let fixture = Fixture::new();
        std::fs::write(&fixture.0, b"first\r\npartial\r").unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        let original = session.index_next().unwrap();
        assert_eq!(original.line_count, 2);
        let mut writer = std::fs::OpenOptions::new()
            .append(true)
            .open(&fixture.0)
            .unwrap();
        writer.write_all(b"\nlast").unwrap();
        writer.flush().unwrap();
        let mut bytes = [0; 16];
        assert_eq!(session.read_line(0, &mut bytes).unwrap(), (5, false));
        assert_eq!(session.refresh().unwrap(), FileChange::Appended);
        assert_eq!(
            session.index.lock().unwrap().progress().bytes_scanned,
            original.bytes_scanned
        );
        let updated = session.index_next().unwrap();
        assert_eq!(updated.line_count, 3);
        assert_eq!(session.read_line(1, &mut bytes).unwrap(), (7, false));
        assert_eq!(&bytes[..7], b"partial");
        assert_eq!(session.read_line(2, &mut bytes).unwrap(), (4, false));
        assert_eq!(&bytes[..4], b"last");
        assert_eq!(session.refresh().unwrap(), FileChange::Unchanged);
    }

    #[test]
    fn refresh_rewinds_a_split_utf16_code_unit_and_preserves_crlf() {
        let fixture = Fixture::new();
        let mut bytes: Vec<u8> = std::iter::once(0xfeff)
            .chain("first\r".encode_utf16())
            .flat_map(u16::to_le_bytes)
            .collect();
        bytes.push(10);
        std::fs::write(&fixture.0, bytes).unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        let original = session.index_next().unwrap();
        let mut writer = std::fs::OpenOptions::new()
            .append(true)
            .open(&fixture.0)
            .unwrap();
        writer.write_all(&[0, b'x', 0]).unwrap();
        writer.flush().unwrap();
        assert_eq!(session.refresh().unwrap(), FileChange::Appended);
        assert_eq!(
            session.index.lock().unwrap().progress().bytes_scanned,
            original.bytes_scanned - 1
        );
        assert_eq!(session.index_next().unwrap().line_count, 2);
        let mut text = [0; 16];
        assert_eq!(session.read_line(0, &mut text).unwrap(), (10, false));
        assert_eq!(session.read_line(1, &mut text).unwrap(), (2, false));
        assert_eq!(&text[..2], &[b'x', 0]);
    }

    #[test]
    fn refresh_detects_rotation_waiting_truncation_and_regrowth() {
        let fixture = Fixture::new();
        let rotated = Fixture::new();
        std::fs::write(&fixture.0, b"first\n").unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        std::fs::rename(&fixture.0, &rotated.0).unwrap();
        assert_eq!(session.refresh().unwrap(), FileChange::Waiting);
        std::fs::write(&fixture.0, b"other\n").unwrap();
        assert_eq!(session.refresh().unwrap(), FileChange::Replaced);
        let replacement = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        std::fs::write(&fixture.0, b"x").unwrap();
        assert_eq!(replacement.refresh().unwrap(), FileChange::Replaced);
        let replacement = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        std::fs::write(&fixture.0, b"different larger\n").unwrap();
        assert_eq!(replacement.refresh().unwrap(), FileChange::Replaced);
    }

    #[test]
    fn line_index_handles_line_endings_and_unterminated_final_line() {
        for (contents, expected) in [
            ("", vec![]),
            ("\n", vec![""]),
            ("a\r\nb\nc", vec!["a", "b", "c"]),
            ("a\n\n", vec!["a", ""]),
        ] {
            let fixture = Fixture::new();
            std::fs::write(&fixture.0, contents).unwrap();
            let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
            let progress = session.index_next().unwrap();
            assert!(progress.finished());
            assert_eq!(progress.line_count, expected.len() as u64);
            assert_eq!(
                session.index_next().unwrap().line_count,
                expected.len() as u64
            );
            for (index, line) in expected.iter().enumerate() {
                let mut bytes = [0; 8];
                let (written, truncated) = session.read_line(index as u64, &mut bytes).unwrap();
                assert_eq!(&bytes[..written], line.as_bytes());
                assert!(!truncated);
            }
            assert!(
                session
                    .read_line(expected.len() as u64, &mut [0; 8])
                    .is_err()
            );
        }
    }

    #[test]
    fn incremental_index_uses_bounded_chunks_and_handles_long_lines() {
        let fixture = Fixture::new();
        {
            let mut file = File::create(&fixture.0).unwrap();
            file.write_all(b"first\n").unwrap();
            file.write_all(&vec![b'a'; SCAN_BYTES - 7]).unwrap();
            file.write_all(b"\r\nlast").unwrap();
        }
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        let first = session.index_next().unwrap();
        assert_eq!(first.bytes_scanned, SCAN_BYTES as u64);
        assert_eq!(first.line_count, 1);
        assert!(!first.finished());
        let mut bytes = [0; 8];
        assert_eq!(session.read_line(0, &mut bytes).unwrap(), (5, false));
        assert!(session.read_line(1, &mut bytes).is_err());
        let final_progress = session.index_next().unwrap();
        assert!(final_progress.finished());
        assert_eq!(final_progress.line_count, 3);
        assert_eq!(session.read_line(1, &mut bytes).unwrap(), (8, true));
        assert_eq!(session.read_line(2, &mut bytes).unwrap(), (4, false));
        assert_eq!(&bytes[..4], b"last");
    }

    #[cfg(windows)]
    #[test]
    fn mapping_uses_a_stable_handle_and_falls_back_when_a_writer_is_open() {
        let fixture = Fixture::new();
        std::fs::write(&fixture.0, b"sample\n").unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        let mut bytes = [0; 7];
        assert!(try_mapped_read(
            &session.file.lock().unwrap(),
            0,
            &mut bytes
        ));
        assert_eq!(&bytes, b"sample\n");
        let writer = std::fs::OpenOptions::new()
            .write(true)
            .open(&fixture.0)
            .unwrap();
        assert!(!try_mapped_read(
            &session.file.lock().unwrap(),
            0,
            &mut bytes
        ));
        assert_eq!(session.index_next().unwrap().line_count, 1);
        drop(writer);
    }

    #[test]
    fn file_change_is_reported_instead_of_indexing_stale_bytes() {
        let fixture = Fixture::new();
        std::fs::write(&fixture.0, b"before\n").unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        std::fs::write(&fixture.0, b"after\n").unwrap();
        assert!(session.index_next().is_err());
    }

    #[test]
    fn sparse_checkpoints_support_random_line_reads() {
        let fixture = Fixture::new();
        {
            let mut file = File::create(&fixture.0).unwrap();
            for line in 0..10_000 {
                writeln!(file, "line {line:05}").unwrap();
            }
        }
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        while !session.index_next().unwrap().finished() {}
        for line in [0, 1023, 1024, 4444, 9999] {
            let mut bytes = [0; 32];
            let (written, truncated) = session.read_line(line, &mut bytes).unwrap();
            assert!(!truncated);
            assert_eq!(
                str::from_utf8(&bytes[..written]).unwrap(),
                format!("line {line:05}")
            );
        }
    }

    #[test]
    fn utf16_crlf_crossing_chunk_boundaries_and_bom_only() {
        use crate::text_format::{Encoding, LineMode};
        for encoding in [Encoding::Utf16Le, Encoding::Utf16Be] {
            let fixture = Fixture::new();
            let encode = |unit: u16| {
                if encoding == Encoding::Utf16Le {
                    unit.to_le_bytes()
                } else {
                    unit.to_be_bytes()
                }
            };
            let mut bytes = Vec::new();
            bytes.extend(encode(0xfeff));
            for _ in 0..(SCAN_BYTES / 2 - 2) {
                bytes.extend(encode('a' as u16));
            }
            bytes.extend(encode(13));
            bytes.extend(encode(10));
            bytes.extend(encode('x' as u16));
            std::fs::write(&fixture.0, &bytes).unwrap();
            let options = FormatOptions {
                encoding: None,
                line_mode: LineMode::Crlf,
            };
            let session = FileSession::open(&fixture.0, options).unwrap();
            assert_eq!(session.format().encoding, encoding);
            assert_eq!(session.index_next().unwrap().line_count, 0);
            let progress = session.index_next().unwrap();
            assert_eq!(progress.line_count, 2);
            assert_eq!(progress.detected_endings, 2);
            let mut text = [0; 8];
            assert_eq!(session.read_line(0, &mut text).unwrap(), (8, true));
            assert_eq!(&text[..2], &encode('a' as u16));
            assert_eq!(session.read_line(1, &mut text).unwrap(), (2, false));
            assert_eq!(&text[..2], &encode('x' as u16));
            drop(session);
            std::fs::write(&fixture.0, encode(0xfeff)).unwrap();
            let empty = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
            assert_eq!(empty.index_next().unwrap().line_count, 0);
        }
    }

    #[test]
    fn line_slices_align_to_unicode_characters_and_reach_the_end() {
        let fixture = Fixture::new();
        std::fs::write(&fixture.0, "A😀éZ\n").unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        session.index_next().unwrap();
        let mut bytes = [0; 4];
        let emoji = session.read_line_slice(0, 3, &mut bytes).unwrap();
        assert_eq!((emoji.length, emoji.offset, emoji.written), (8, 1, 4));
        assert_eq!(str::from_utf8(&bytes).unwrap(), "😀");
        let last = session.read_line_slice(0, 6, &mut bytes).unwrap();
        assert_eq!((last.offset, last.written), (5, 3));
        assert_eq!(str::from_utf8(&bytes[..3]).unwrap(), "éZ");
        drop(session);

        let utf16: Vec<u8> = std::iter::once(0xfeff)
            .chain("A😀éZ\n".encode_utf16())
            .flat_map(u16::to_le_bytes)
            .collect();
        std::fs::write(&fixture.0, utf16).unwrap();
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        session.index_next().unwrap();
        let emoji = session.read_line_slice(0, 4, &mut bytes).unwrap();
        assert_eq!((emoji.length, emoji.offset, emoji.written), (10, 2, 4));
        assert_eq!(bytes, [0x3d, 0xd8, 0x00, 0xde]);
        let last = session.read_line_slice(0, 9, &mut bytes).unwrap();
        assert_eq!((last.offset, last.written), (8, 2));
        assert_eq!(&bytes[..2], &[b'Z', 0]);
    }

    #[test]
    fn long_line_slices_are_bounded_and_do_not_scan_the_entire_line_to_find_its_end() {
        let fixture = Fixture::new();
        {
            let mut file = File::create(&fixture.0).unwrap();
            let chunk = vec![b'x'; SCAN_BYTES];
            for _ in 0..3 {
                file.write_all(&chunk).unwrap();
            }
            file.write_all(b"end\nlast").unwrap();
        }
        let session = FileSession::open(&fixture.0, FormatOptions::default()).unwrap();
        while !session.index_next().unwrap().finished() {}
        let mut bytes = [0; 8];
        let length = 3 * SCAN_BYTES as u64 + 3;
        let middle = session
            .read_line_slice(0, 2 * SCAN_BYTES as u64, &mut bytes)
            .unwrap();
        assert_eq!((middle.length, middle.written), (length, 8));
        assert_eq!(&bytes, b"xxxxxxxx");
        let end = session.read_line_slice(0, length - 3, &mut bytes).unwrap();
        assert_eq!((end.offset, end.written), (length - 3, 3));
        assert_eq!(&bytes[..3], b"end");
        let empty = session.read_line_slice(0, u64::MAX, &mut bytes).unwrap();
        assert_eq!((empty.offset, empty.written), (length, 0));
        assert_eq!(session.read_line(1, &mut bytes).unwrap(), (4, false));
        assert_eq!(&bytes[..4], b"last");
    }
}
