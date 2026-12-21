use std::fs::File;
use std::io::{self, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::Mutex;
use std::time::SystemTime;

use crate::line_index::{IndexProgress, LineIndex, SCAN_BYTES};

/// A read-only view of the file at the length observed when it was opened.
pub struct FileSession {
    file: Mutex<File>,
    length: u64,
    modified: Option<SystemTime>,
    index: Mutex<LineIndex>,
}

impl FileSession {
    pub fn open(path: &Path) -> io::Result<Self> {
        let file = File::open(path)?;
        let metadata = file.metadata()?;
        if !metadata.is_file() {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "Not a regular file",
            ));
        }
        Ok(Self {
            file: Mutex::new(file),
            length: metadata.len(),
            modified: metadata.modified().ok(),
            index: Mutex::new(LineIndex::new()),
        })
    }

    pub fn length(&self) -> u64 {
        self.length
    }

    /// Reads into caller-owned storage without allocating a file-sized buffer.
    pub fn read(&self, offset: u64, buffer: &mut [u8]) -> io::Result<usize> {
        self.read_buffer(offset, buffer, false)
    }

    fn read_buffer(&self, offset: u64, buffer: &mut [u8], mapping: bool) -> io::Result<usize> {
        let count = self.length.saturating_sub(offset).min(buffer.len() as u64) as usize;
        let mut file = self
            .file
            .lock()
            .map_err(|_| io::Error::other("File session is unavailable"))?;
        self.check_snapshot(&file)?;
        if count == 0 {
            return Ok(0);
        }
        if !mapping || !try_mapped_read(&file, offset, &mut buffer[..count]) {
            file.seek(SeekFrom::Start(offset))?;
            file.read_exact(&mut buffer[..count])?;
        }
        self.check_snapshot(&file)?;
        Ok(count)
    }

    fn check_snapshot(&self, file: &File) -> io::Result<()> {
        let metadata = file.metadata()?;
        if metadata.len() != self.length || metadata.modified().ok() != self.modified {
            return Err(io::Error::other(
                "The file changed while open. Reopen it to update the view.",
            ));
        }
        Ok(())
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
                    self.length.saturating_sub(index.progress().bytes_scanned) as usize
                )
            ];
            let count = self.read_buffer(index.progress().bytes_scanned, &mut buffer, true)?;
            index.scan(&buffer[..count], self.length);
        }
        Ok(index.progress())
    }

    pub fn read_line(&self, line: u64, buffer: &mut [u8]) -> io::Result<(usize, bool)> {
        let (mut current, mut offset) = self
            .index
            .lock()
            .map_err(|_| io::Error::other("Line index is unavailable"))?
            .checkpoint(line)?;
        let mut scratch = vec![0; 64 * 1024];
        'locate: while current < line {
            let count = self.read(offset, &mut scratch)?;
            if count == 0 {
                return Err(io::Error::other("Line no longer available"));
            }
            for (position, byte) in scratch[..count].iter().enumerate() {
                if *byte == b'\n' {
                    current += 1;
                    if current == line {
                        offset += position as u64 + 1;
                        break 'locate;
                    }
                }
            }
            offset += count as u64;
        }
        // Two additional bytes distinguish an exact fit from a truncated line and handle CRLF.
        let mut text = vec![0; buffer.len() + 2];
        let count = self.read(offset, &mut text)?;
        let newline = text[..count].iter().position(|byte| *byte == b'\n');
        let mut length = newline.unwrap_or(count);
        if newline.is_some() && length > 0 && text[length - 1] == b'\r' {
            length -= 1;
        }
        let written = length.min(buffer.len());
        buffer[..written].copy_from_slice(&text[..written]);
        Ok((written, length > written))
    }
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
    fn line_index_handles_line_endings_and_unterminated_final_line() {
        for (contents, expected) in [
            ("", vec![]),
            ("\n", vec![""]),
            ("a\r\nb\nc", vec!["a", "b", "c"]),
            ("a\n\n", vec!["a", ""]),
        ] {
            let fixture = Fixture::new();
            std::fs::write(&fixture.0, contents).unwrap();
            let session = FileSession::open(&fixture.0).unwrap();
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
        let session = FileSession::open(&fixture.0).unwrap();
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
        let session = FileSession::open(&fixture.0).unwrap();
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
        let session = FileSession::open(&fixture.0).unwrap();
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
        let session = FileSession::open(&fixture.0).unwrap();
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
}
