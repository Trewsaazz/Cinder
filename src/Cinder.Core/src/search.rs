use crate::{file_session::FileSession, search_text::Decoded, text_format::TextFormat};
use regex::{Regex, RegexBuilder};
use std::fs::File;
use std::io::{self, Read, Seek, SeekFrom, Write};
use std::sync::{
    Mutex,
    atomic::{AtomicBool, Ordering},
};

const CHUNK_BYTES: usize = 256 * 1024;
const REGEX_LINE_LIMIT: usize = 32 * 1024 * 1024;
const RECORD_BYTES: usize = 32;

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct SearchProgress {
    pub bytes_scanned: u64,
    pub match_count: u64,
    pub complete: u32,
}

#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct SearchMatch {
    pub index: u64,
    pub line: u64,
    pub line_start: u64,
    pub offset: u64,
    pub length: u64,
}

struct MatchStore {
    file: File,
    count: u64,
    pending: Vec<u8>,
}

impl MatchStore {
    fn new() -> io::Result<Self> {
        Ok(Self {
            file: tempfile::tempfile()?,
            count: 0,
            pending: Vec::with_capacity(64 * 1024),
        })
    }
    fn append(&mut self, line: u64, line_start: u64, offset: u64, length: u64) -> io::Result<()> {
        for value in [line, line_start, offset, length] {
            self.pending.extend(value.to_le_bytes());
        }
        if self.pending.len() >= 64 * 1024 {
            self.flush()?;
        }
        Ok(())
    }
    fn flush(&mut self) -> io::Result<()> {
        if self.pending.is_empty() {
            return Ok(());
        }
        let previous = self
            .count
            .checked_mul(RECORD_BYTES as u64)
            .ok_or_else(|| io::Error::other("Search result store is full"))?;
        self.file.seek(SeekFrom::Start(previous))?;
        let result = self.file.write_all(&self.pending);
        if result.is_ok() {
            self.count += (self.pending.len() / RECORD_BYTES) as u64;
        } else {
            let _ = self.file.set_len(previous);
        }
        self.pending.clear();
        result
    }
    fn get(&mut self, index: u64) -> io::Result<SearchMatch> {
        self.file
            .seek(SeekFrom::Start(index * RECORD_BYTES as u64))?;
        self.read_record(index)
    }
    fn read_record(&mut self, index: u64) -> io::Result<SearchMatch> {
        let mut bytes = [0; RECORD_BYTES];
        self.file.read_exact(&mut bytes)?;
        let value = |offset| u64::from_le_bytes(bytes[offset..offset + 8].try_into().unwrap());
        Ok(SearchMatch {
            index,
            line: value(0),
            line_start: value(8),
            offset: value(16),
            length: value(24),
        })
    }
    fn page(&mut self, start: u64, destination: &mut [SearchMatch]) -> io::Result<usize> {
        let count = self
            .count
            .saturating_sub(start)
            .min(destination.len() as u64) as usize;
        if count == 0 {
            return Ok(0);
        }
        self.file
            .seek(SeekFrom::Start(start * RECORD_BYTES as u64))?;
        for (index, record) in destination[..count].iter_mut().enumerate() {
            *record = self.read_record(start + index as u64)?;
        }
        Ok(count)
    }
    fn lower_bound(&mut self, line: u64) -> io::Result<u64> {
        let (mut low, mut high) = (0, self.count);
        while low < high {
            let middle = low + (high - low) / 2;
            if self.get(middle)?.line < line {
                low = middle + 1;
            } else {
                high = middle;
            }
        }
        Ok(low)
    }
    fn line_matches(
        &mut self,
        line: u64,
        start: u64,
        end: u64,
        destination: &mut [SearchMatch],
    ) -> io::Result<usize> {
        // Nonoverlapping matches are sorted by both start and end within each line.
        let (mut low, mut high) = (0, self.count);
        while low < high {
            let middle = low + (high - low) / 2;
            let record = self.get(middle)?;
            if (record.line, record.offset + record.length) < (line, start) {
                low = middle + 1;
            } else {
                high = middle;
            }
        }
        if low == self.count {
            return Ok(0);
        }
        self.file.seek(SeekFrom::Start(low * RECORD_BYTES as u64))?;
        let mut written = 0;
        for index in low..self.count {
            let record = self.read_record(index)?;
            if record.line != line || record.offset > end {
                break;
            }
            let intersects = if record.length == 0 {
                record.offset >= start && record.offset <= end
            } else {
                record.offset < end && record.offset + record.length > start
            };
            if intersects {
                if written == destination.len() {
                    return Err(io::Error::other("Visible match buffer is too small"));
                }
                destination[written] = record;
                written += 1;
            }
        }
        Ok(written)
    }
}

pub struct SearchCursor {
    session_identity: usize,
    length: u64,
    cancelled: AtomicBool,
    state: Mutex<SearchState>,
}

struct SearchState {
    regex: Regex,
    is_regex: bool,
    filter: u32,
    line_matched: bool,
    overlap: usize,
    format: TextFormat,
    offset: u64,
    line: u64,
    line_start: u64,
    previous_cr: bool,
    pending: Vec<u8>,
    base: u64,
    resume: u64,
    complete: bool,
    store: MatchStore,
}

impl SearchCursor {
    pub fn new(session: &FileSession, query: &str, flags: u32) -> io::Result<Self> {
        if query.is_empty() || flags & !31 != 0 || flags & 24 == 24 {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "Enter a valid search pattern",
            ));
        }
        let is_regex = flags & 4 != 0;
        let pattern = if is_regex {
            query.to_owned()
        } else {
            regex::escape(query)
        };
        let pattern = if flags & 2 != 0 {
            format!(r"\b(?:{pattern})\b")
        } else {
            pattern
        };
        let regex = RegexBuilder::new(&pattern)
            .case_insensitive(flags & 1 == 0)
            .build()
            .map_err(|error| io::Error::new(io::ErrorKind::InvalidInput, error))?;
        let format = session.format();
        let start = format.bom_bytes as u64;
        let overlap = query.chars().count().saturating_mul(4).saturating_add(16);
        Ok(Self {
            session_identity: session as *const FileSession as usize,
            length: session.length(),
            cancelled: AtomicBool::new(false),
            state: Mutex::new(SearchState {
                regex,
                is_regex,
                filter: flags & 24,
                line_matched: false,
                overlap,
                format,
                offset: start,
                line: 0,
                line_start: start,
                previous_cr: false,
                pending: vec![],
                base: 0,
                resume: 0,
                complete: false,
                store: MatchStore::new()?,
            }),
        })
    }
    pub fn cancel(&self) {
        self.cancelled.store(true, Ordering::Relaxed);
        if let Ok(mut state) = self.state.try_lock() {
            state.pending = Vec::new();
        }
    }
    fn state(&self) -> io::Result<std::sync::MutexGuard<'_, SearchState>> {
        self.state
            .lock()
            .map_err(|_| io::Error::other("Search session is unavailable"))
    }
    pub fn progress(&self) -> io::Result<SearchProgress> {
        Ok(self.state()?.progress())
    }
    pub fn step(&self, session: &FileSession) -> io::Result<SearchProgress> {
        if self.session_identity != session as *const FileSession as usize {
            return Err(io::Error::other("Search belongs to a different file"));
        }
        if self.length != session.length() {
            return Err(io::Error::other(
                "The file snapshot changed. Run the search again.",
            ));
        }
        let mut state = self.state()?;
        let result = state.scan(session, self.length, &self.cancelled);
        if result.is_err() || state.complete || self.cancelled.load(Ordering::Relaxed) {
            state.pending = Vec::new();
        }
        if result.is_err() {
            self.cancelled.store(true, Ordering::Relaxed);
        }
        state.store.flush()?;
        result?;
        Ok(state.progress())
    }
    pub fn page(&self, start: u64, destination: &mut [SearchMatch]) -> io::Result<usize> {
        self.state()?.store.page(start, destination)
    }
    pub fn lower_bound(&self, line: u64) -> io::Result<u64> {
        self.state()?.store.lower_bound(line)
    }
    pub fn line_matches(
        &self,
        line: u64,
        start: u64,
        end: u64,
        destination: &mut [SearchMatch],
    ) -> io::Result<usize> {
        self.state()?
            .store
            .line_matches(line, start, end, destination)
    }
}

impl SearchState {
    fn progress(&self) -> SearchProgress {
        SearchProgress {
            bytes_scanned: self.offset,
            match_count: self.store.count,
            complete: u32::from(self.complete),
        }
    }

    fn scan(
        &mut self,
        session: &FileSession,
        length: u64,
        cancelled: &AtomicBool,
    ) -> io::Result<()> {
        if self.complete || cancelled.load(Ordering::Relaxed) {
            return Ok(());
        }
        let mut buffer = vec![0; (length - self.offset).min(CHUNK_BYTES as u64) as usize];
        let start = self.offset;
        let count = session.read(start, &mut buffer)?;
        let bytes = &buffer[..count];
        self.offset += count as u64;
        let format = self.format;
        let mut segment = 0;
        let mut outcome = Ok(());
        format.visit_newlines(bytes, self.previous_cr, |end, crlf| {
            if !format.accepts(crlf) {
                return false;
            }
            if cancelled.load(Ordering::Relaxed) {
                return true;
            }
            self.pending.extend_from_slice(&bytes[segment..end]);
            self.pending
                .truncate(self.pending.len() - format.delimiter_bytes(crlf));
            outcome = self.finish_line(cancelled);
            if outcome.is_err() || cancelled.load(Ordering::Relaxed) {
                return true;
            }
            self.pending.clear();
            self.line += 1;
            self.line_start = start + end as u64;
            self.base = 0;
            self.resume = 0;
            segment = end;
            false
        });
        outcome?;
        if cancelled.load(Ordering::Relaxed) {
            return Ok(());
        }
        self.pending.extend_from_slice(&bytes[segment..]);
        self.previous_cr = format.ends_with_cr(bytes);
        if self.offset == length {
            if self.line_start < self.offset {
                self.finish_line(cancelled)?;
            }
            self.complete = !cancelled.load(Ordering::Relaxed);
        } else if self.is_regex {
            if self.pending.len() > REGEX_LINE_LIMIT + 4 {
                return Err(self.line_limit_error());
            }
        } else if self.pending.len() >= CHUNK_BYTES.saturating_add(self.overlap) {
            self.search_window(false, cancelled)?;
        }
        Ok(())
    }

    fn finish_line(&mut self, cancelled: &AtomicBool) -> io::Result<()> {
        self.search_window(true, cancelled)?;
        if !cancelled.load(Ordering::Relaxed)
            && self.filter != 0
            && self.line_matched == (self.filter == 8)
        {
            self.store.append(self.line, self.line_start, 0, 0)?;
        }
        self.line_matched = false;
        Ok(())
    }

    fn line_limit_error(&self) -> io::Error {
        io::Error::other(format!(
            "Regular expression search cannot inspect line {} because it exceeds 32 MiB. Use literal search for this line.",
            self.line + 1
        ))
    }

    fn search_window(&mut self, final_window: bool, cancelled: &AtomicBool) -> io::Result<()> {
        if self.is_regex && self.pending.len() > REGEX_LINE_LIMIT {
            return Err(self.line_limit_error());
        }
        if self.filter != 0 && self.line_matched {
            if !final_window && self.pending.len() > 4 {
                self.pending.drain(..self.pending.len() - 4);
            }
            // Retain delimiter bytes across chunk boundaries, even after a match.
            return Ok(());
        }
        let decoded = Decoded::new(&self.pending, self.format.encoding, final_window);
        if self.is_regex {
            for matched in self.regex.find_iter(&decoded.text) {
                if cancelled.load(Ordering::Relaxed) {
                    break;
                }
                let start = decoded.raw_at(matched.start()) as u64;
                let end = decoded.raw_at(matched.end()) as u64;
                if self.filter != 0 {
                    self.line_matched = true;
                    break;
                }
                self.store
                    .append(self.line, self.line_start, start, end - start)?;
            }
            return Ok(());
        }
        // Literal expressions have bounded match width. Leave enough UTF-8/UTF-16 source bytes
        // for the longest possible match plus word-boundary context. A match whose start is in
        // that overlap is deferred to the next window; retain a preceding scalar for the boundary.
        let cutoff = if final_window {
            decoded.raw_len
        } else {
            decoded.raw_len.saturating_sub(self.overlap)
        };
        let mut position = decoded.text_at(self.resume.saturating_sub(self.base) as usize);
        while let Some(matched) = self.regex.find_at(&decoded.text, position) {
            if cancelled.load(Ordering::Relaxed) {
                return Ok(());
            }
            let start = decoded.raw_at(matched.start());
            if !final_window && start >= cutoff {
                break;
            }
            let end = decoded.raw_at(matched.end());
            if self.filter != 0 {
                self.line_matched = true;
                break;
            }
            self.store.append(
                self.line,
                self.line_start,
                self.base + start as u64,
                (end - start) as u64,
            )?;
            self.resume = self.base + end as u64;
            position = matched.end();
        }
        if !final_window {
            let next = decoded.raw_at(decoded.text_at(cutoff));
            self.resume = self.resume.max(self.base + next as u64);
            let drop_bytes = decoded.raw_at_or_before(next.saturating_sub(4));
            self.pending.drain(..drop_bytes);
            self.base += drop_bytes as u64;
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::text_format::FormatOptions;

    fn file(bytes: &[u8]) -> (tempfile::TempDir, FileSession) {
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("search.log");
        std::fs::write(&path, bytes).unwrap();
        let file = FileSession::open(&path, FormatOptions::default()).unwrap();
        (directory, file)
    }

    fn matches(file: &FileSession, query: &str, flags: u32) -> Vec<SearchMatch> {
        let search = SearchCursor::new(file, query, flags).unwrap();
        while search.step(file).unwrap().complete == 0 {}
        let count = search.progress().unwrap().match_count;
        let mut results = vec![SearchMatch::default(); count as usize];
        assert_eq!(search.page(0, &mut results).unwrap(), count as usize);
        results
    }

    #[test]
    fn filter_records_each_completed_line_once_and_supports_complements() {
        let (_directory, session) = file(b"error error\n\nINFO\nERROR\nlast");
        let included = matches(&session, "error", 8);
        assert_eq!(included.iter().map(|m| m.line).collect::<Vec<_>>(), [0, 3]);
        let excluded = matches(&session, "error", 16);
        assert_eq!(
            excluded.iter().map(|m| m.line).collect::<Vec<_>>(),
            [1, 2, 4]
        );
        let cursor = SearchCursor::new(&session, "^$", 4 | 8).unwrap();
        cursor.step(&session).unwrap();
        assert_eq!(cursor.lower_bound(1).unwrap(), 0);
        assert_eq!(cursor.lower_bound(2).unwrap(), 1);
        assert!(SearchCursor::new(&session, "error", 24).is_err());
    }

    #[test]
    fn filter_does_not_publish_unfinished_long_lines() {
        let mut bytes = b"error ".to_vec();
        bytes.extend(std::iter::repeat_n(b'x', 3 * CHUNK_BYTES));
        bytes.extend_from_slice(b"\r\nother\n");
        let (_directory, session) = file(&bytes);
        let cursor = SearchCursor::new(&session, "error", 8).unwrap();
        assert_eq!(cursor.step(&session).unwrap().match_count, 0);
        assert_eq!(cursor.step(&session).unwrap().match_count, 0);
        while cursor.step(&session).unwrap().complete == 0 {}
        assert_eq!(cursor.progress().unwrap().match_count, 1);
        assert_eq!(matches(&session, "error", 16)[0].line, 1);
    }

    #[test]
    fn case_word_regex_and_zero_length_matches() {
        let (_directory, session) = file("error ERROR terror\r\nerror42\nlast error".as_bytes());
        assert_eq!(matches(&session, "error", 0).len(), 5);
        assert_eq!(matches(&session, "error", 1).len(), 4);
        assert_eq!(matches(&session, "error", 2).len(), 3);
        assert_eq!(matches(&session, r"error\d+", 4)[0].line, 1);
        let anchors = matches(&session, "^", 4);
        assert_eq!(anchors.len(), 3);
        assert!(
            anchors
                .iter()
                .all(|item| item.offset == 0 && item.length == 0)
        );
        assert!(SearchCursor::new(&session, "[", 4).is_err());
        assert!(SearchCursor::new(&session, "", 0).is_err());
    }

    #[test]
    fn unicode_source_offsets_match_each_encoding() {
        let text = "café 😀 ERROR\r\nerror";
        let utf16: Vec<u8> = std::iter::once(0xfeff)
            .chain(text.encode_utf16())
            .flat_map(u16::to_le_bytes)
            .collect();
        let (_directory, session) = file(&utf16);
        let result = matches(&session, "error", 0);
        assert_eq!(result[0].offset, 16);
        assert_eq!(result[0].length, 10);
        assert_eq!(result[0].line_start, 2);
        assert_eq!(result[1].offset, 0);
        let (_directory, session) = file(b"caf\xe9 ERROR\n");
        let result = matches(&session, "é", 0);
        assert_eq!((result[0].offset, result[0].length), (3, 1));
        let (_directory, session) = file(text.as_bytes());
        let result = matches(&session, "😀", 0);
        assert_eq!((result[0].offset, result[0].length), (6, 4));
    }

    #[test]
    fn literal_windows_preserve_matches_and_cancellation_keeps_records() {
        let mut bytes = b"ERROR\n".to_vec();
        bytes.extend(std::iter::repeat_n(b'x', 3 * CHUNK_BYTES - 8));
        let start = bytes.len() as u64 - 6;
        bytes.extend_from_slice(b" ERROR end\nerror\n");
        let (_directory, session) = file(&bytes);
        let cursor = SearchCursor::new(&session, "error", 2).unwrap();
        let first = cursor.step(&session).unwrap();
        assert_eq!(first.match_count, 1);
        assert_eq!(first.complete, 0);
        cursor.cancel();
        assert_eq!(cursor.step(&session).unwrap().match_count, 1);
        let mut partial = [SearchMatch::default()];
        assert_eq!(cursor.page(0, &mut partial).unwrap(), 1);
        let results = matches(&session, "error", 2);
        assert_eq!(results.len(), 3);
        assert_eq!(results[1].line, 1);
        assert_eq!(results[1].offset, start + 1);
        assert_eq!(results[2].line, 2);
    }

    #[test]
    fn visible_ranges_include_crossing_matches_and_page_without_truncating() {
        let (_directory, session) = file(b"aaa aaa aaa\naaa\n");
        let cursor = SearchCursor::new(&session, "aaa", 0).unwrap();
        cursor.step(&session).unwrap();
        let mut buffer = [SearchMatch::default(); 2];
        assert_eq!(cursor.page(1, &mut buffer).unwrap(), 2);
        assert_eq!(buffer[0].offset, 4);
        assert_eq!(cursor.line_matches(0, 5, 9, &mut buffer).unwrap(), 2);
        assert_eq!([buffer[0].offset, buffer[1].offset], [4, 8]);
    }

    #[test]
    fn literal_match_crossing_the_window_cutoff_is_emitted_once() {
        let query = "ERROR";
        let cutoff = 2 * CHUNK_BYTES - (query.len() * 4 + 16);
        let mut bytes = vec![b' '; cutoff - 2];
        bytes.extend_from_slice(b"ERROR ");
        bytes.extend(std::iter::repeat_n(b' ', CHUNK_BYTES));
        bytes.extend_from_slice(b"xERROR ERROR\n");
        let (_directory, session) = file(&bytes);
        let results = matches(&session, query, 2);
        assert_eq!(results.len(), 2);
        assert_eq!(results[0].offset, cutoff as u64 - 2);
        assert_eq!(results[1].offset, bytes.len() as u64 - 6);
    }

    #[test]
    fn regex_reports_oversized_line_without_losing_previous_matches() {
        let mut bytes = b"match\n".to_vec();
        bytes.extend(std::iter::repeat_n(b'x', REGEX_LINE_LIMIT + CHUNK_BYTES));
        let (_directory, session) = file(&bytes);
        let search = SearchCursor::new(&session, "match", 4).unwrap();
        let error = loop {
            match search.step(&session) {
                Ok(progress) => assert_eq!(progress.complete, 0),
                Err(error) => break error,
            }
        };
        assert!(error.to_string().contains("32 MiB"));
        assert_eq!(search.progress().unwrap().match_count, 1);
        let mut page = [SearchMatch::default()];
        assert_eq!(search.page(0, &mut page).unwrap(), 1);
        assert_eq!(page[0].line, 0);
    }

    #[test]
    fn many_matches_are_paged_from_the_store_across_flush_boundaries() {
        let bytes = b"error\n".repeat(60_000);
        let (_directory, session) = file(&bytes);
        let cursor = SearchCursor::new(&session, "error", 0).unwrap();
        let progress = cursor.step(&session).unwrap();
        assert!(progress.match_count > 40_000 && progress.complete == 0);
        assert_eq!(cursor.step(&session).unwrap().match_count, 60_000);
        let mut page = [SearchMatch::default(); 32];
        assert_eq!(cursor.page(2040, &mut page).unwrap(), page.len());
        assert_eq!(page[0].line, 2040);
        assert_eq!(page[31].line_start, 2071 * 6);
        assert_eq!(cursor.page(59_999, &mut page).unwrap(), 1);
        assert_eq!(page[0].line, 59_999);
    }
}
