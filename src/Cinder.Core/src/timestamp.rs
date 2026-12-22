use crate::{file_session::FileSession, search_text::Decoded, text_format::TextFormat};
use chrono::{DateTime, NaiveDateTime};
use regex::Regex;
use std::{io, sync::Mutex};

const CHUNK_BYTES: usize = 256 * 1024;
const PREFIX_BYTES: usize = 1024;

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct TimestampRecord {
    pub line: u64,
    pub unix_micros: i64,
    pub byte_offset: u64,
}

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct TimestampProgress {
    pub bytes_scanned: u64,
    pub complete: u32,
}

pub struct TimestampCursor {
    session_identity: usize,
    length: u64,
    state: Mutex<TimestampState>,
}

struct TimestampState {
    format: TextFormat,
    pattern: Regex,
    offset: u64,
    line: u64,
    line_start: u64,
    previous_cr: bool,
    prefix: Vec<u8>,
    buffer: Vec<u8>,
    buffer_start: usize,
    complete: bool,
}

impl TimestampCursor {
    pub fn new(session: &FileSession) -> io::Result<Self> {
        let format = session.format();
        let offset = format.bom_bytes as u64;
        let pattern = Regex::new(r"^\s*\[?(\d{4}-\d{2}-\d{2})[ T](\d{2}:\d{2}:\d{2}(?:[.,]\d{1,9})?)(Z|[+-]\d{2}:?\d{2})?(?:$|[\s\]])")
            .map_err(io::Error::other)?;
        Ok(Self {
            session_identity: session as *const FileSession as usize,
            length: session.length(),
            state: Mutex::new(TimestampState {
                format,
                pattern,
                offset,
                line: 0,
                line_start: offset,
                previous_cr: false,
                prefix: Vec::with_capacity(PREFIX_BYTES),
                buffer: Vec::new(),
                buffer_start: 0,
                complete: false,
            }),
        })
    }

    pub fn step(
        &self,
        session: &FileSession,
        records: &mut [TimestampRecord],
    ) -> io::Result<(TimestampProgress, usize)> {
        if self.session_identity != session as *const FileSession as usize
            || self.length != session.length()
        {
            return Err(io::Error::other(
                "The file snapshot changed. Scan timestamps again.",
            ));
        }
        let mut state = self
            .state
            .lock()
            .map_err(|_| io::Error::other("Timestamp session is unavailable"))?;
        let written = if state.complete {
            0
        } else {
            state.scan(session, self.length, records)?
        };
        Ok((
            TimestampProgress {
                bytes_scanned: state.offset,
                complete: u32::from(state.complete),
            },
            written,
        ))
    }
}

impl TimestampState {
    fn add_prefix(&mut self, bytes: &[u8]) {
        let count = bytes.len().min(PREFIX_BYTES - self.prefix.len());
        self.prefix.extend_from_slice(&bytes[..count]);
    }

    fn record(&self) -> Option<TimestampRecord> {
        let decoded = Decoded::new(&self.prefix, self.format.encoding, true);
        let captures = self.pattern.captures(&decoded.text)?;
        let date = captures.get(1)?.as_str();
        let time = captures.get(2)?.as_str().replace(',', ".");
        let value = format!("{date}T{time}");
        let micros = match captures.get(3).map(|zone| zone.as_str()) {
            Some("Z") | None => NaiveDateTime::parse_from_str(&value, "%Y-%m-%dT%H:%M:%S%.f")
                .ok()?
                .and_utc()
                .timestamp_micros(),
            Some(zone) => {
                DateTime::parse_from_str(&format!("{value}{zone}"), "%Y-%m-%dT%H:%M:%S%.f%z")
                    .ok()?
                    .timestamp_micros()
            }
        };
        // DateTimeOffset on the managed side accepts years 1 through 9999.
        if !(-62135596800000000..=253402300799999999).contains(&micros) {
            return None;
        }
        Some(TimestampRecord {
            line: self.line,
            unix_micros: micros,
            byte_offset: self.line_start,
        })
    }

    fn scan(
        &mut self,
        session: &FileSession,
        length: u64,
        records: &mut [TimestampRecord],
    ) -> io::Result<usize> {
        if self.buffer_start == self.buffer.len() {
            self.buffer
                .resize((length - self.offset).min(CHUNK_BYTES as u64) as usize, 0);
            let count = session.read(self.offset, &mut self.buffer)?;
            self.buffer.truncate(count);
            self.buffer_start = 0;
        }
        // A page may fill before a chunk ends. Keep the unconsumed suffix for the next step
        // so dense timestamped logs do not reread the same source bytes for every page.
        let buffer = std::mem::take(&mut self.buffer);
        let bytes = &buffer[self.buffer_start..];
        let mut segment = 0;
        let mut scanned = bytes.len();
        let mut written = 0;
        let format = self.format;
        format.visit_newlines(bytes, self.previous_cr, |end, crlf| {
            if !format.accepts(crlf) {
                return false;
            }
            self.add_prefix(&bytes[segment..end]);
            if let Some(record) = self.record() {
                records[written] = record;
                written += 1;
            }
            self.line += 1;
            self.line_start = self.offset + end as u64;
            self.prefix.clear();
            segment = end;
            if written == records.len() {
                scanned = end;
                return true;
            }
            false
        });
        if written < records.len() {
            self.add_prefix(&bytes[segment..scanned]);
        }
        if scanned != 0 {
            self.previous_cr = format.ends_with_cr(&bytes[..scanned]);
        }
        self.offset += scanned as u64;
        self.buffer_start += scanned;
        self.buffer = buffer;
        if self.offset == length && written < records.len() {
            if self.line_start < length {
                if let Some(record) = self.record() {
                    records[written] = record;
                    written += 1;
                }
            }
            self.complete = true;
        }
        Ok(written)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::text_format::FormatOptions;

    #[test]
    fn windows1252_and_dense_pages_keep_exact_line_numbers() {
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("dense.log");
        std::fs::write(&path, b"2026-03-01 10:00:00 caf\xe9\n".repeat(2000)).unwrap();
        let file = FileSession::open(&path, FormatOptions::default()).unwrap();
        let cursor = TimestampCursor::new(&file).unwrap();
        let mut rows = [TimestampRecord::default(); 32];
        let mut line = 0;
        loop {
            let (progress, count) = cursor.step(&file, &mut rows).unwrap();
            for row in &rows[..count] {
                assert_eq!(row.line, line);
                assert_eq!(
                    row.byte_offset,
                    line * b"2026-03-01 10:00:00 caf\xe9\n".len() as u64
                );
                line += 1;
            }
            if progress.complete != 0 {
                break;
            }
        }
        assert_eq!(line, 2000);
    }

    #[test]
    fn scans_encoded_unordered_timestamps_and_skips_invalid_dates_and_long_payloads() {
        let text = format!(
            "[2026-03-01T10:00:00.125+02:00] start\r\n2026-02-30 12:00:00 invalid\n{}\n2026-03-01 07:30:00Z end\n2026-03-01 08:00:00,125 same",
            "x".repeat(3 * CHUNK_BYTES)
        );
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("time.log");
        for bytes in [
            text.as_bytes().to_vec(),
            std::iter::once(0xfeff)
                .chain(text.encode_utf16())
                .flat_map(u16::to_le_bytes)
                .collect(),
        ] {
            std::fs::write(&path, bytes).unwrap();
            let file = FileSession::open(&path, FormatOptions::default()).unwrap();
            let cursor = TimestampCursor::new(&file).unwrap();
            let mut rows = [TimestampRecord::default(); 1];
            let mut result = vec![];
            loop {
                let (progress, count) = cursor.step(&file, &mut rows).unwrap();
                result.extend_from_slice(&rows[..count]);
                if progress.complete != 0 {
                    break;
                }
            }
            assert_eq!(result.iter().map(|r| r.line).collect::<Vec<_>>(), [0, 3, 4]);
            assert_eq!(result[0].unix_micros, result[2].unix_micros);
            assert!(result[1].unix_micros < result[0].unix_micros);
        }
    }
}
