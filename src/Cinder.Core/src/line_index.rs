use crate::text_format::TextFormat;
use std::io;

pub const SCAN_BYTES: usize = 1024 * 1024;
const CHECKPOINT_LINES: u64 = 1024;
const CHECKPOINT_BYTES: u64 = 256 * 1024;

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct IndexProgress {
    pub bytes_scanned: u64,
    pub line_count: u64,
    pub complete: u32,
    pub detected_endings: u32,
}

impl IndexProgress {
    pub fn finished(self) -> bool {
        self.complete != 0
    }
}

pub struct LineIndex {
    progress: IndexProgress,
    checkpoints: Vec<(u64, u64)>,
    last_line_start: u64,
    indexed_end: u64,
    previous_cr: bool,
    format: TextFormat,
}

impl LineIndex {
    pub fn new(format: TextFormat) -> Self {
        Self {
            progress: IndexProgress::default(),
            checkpoints: vec![(0, format.bom_bytes as u64)],
            last_line_start: format.bom_bytes as u64,
            indexed_end: format.bom_bytes as u64,
            previous_cr: false,
            format,
        }
    }

    pub fn progress(&self) -> IndexProgress {
        self.progress
    }

    pub fn scan(&mut self, bytes: &[u8], length: u64) {
        let format = self.format;
        let start = self.progress.bytes_scanned;
        format.visit_newlines(bytes, self.previous_cr, |end, crlf| {
            self.progress.detected_endings |= if crlf { 2 } else { 1 };
            if !format.accepts(crlf) {
                return false;
            }
            self.progress.line_count += 1;
            self.last_line_start = start + end as u64;
            self.indexed_end = self.last_line_start;
            let (last_line, last_offset) = *self.checkpoints.last().unwrap();
            if self.progress.line_count - last_line >= CHECKPOINT_LINES
                || self.last_line_start - last_offset >= CHECKPOINT_BYTES
            {
                self.checkpoints
                    .push((self.progress.line_count, self.last_line_start));
            }
            false
        });
        self.previous_cr = format.ends_with_cr(bytes);
        self.progress.bytes_scanned += bytes.len() as u64;
        if self.progress.bytes_scanned == length {
            if self.last_line_start < length {
                self.progress.line_count += 1;
                self.indexed_end = length;
            }
            self.progress.complete = 1;
        }
    }

    pub fn extend(&mut self, old_length: u64, rewind: bool, previous_cr: bool) {
        if !self.progress.finished() {
            return;
        }
        self.progress.complete = 0;
        // The last unterminated line was counted provisionally at EOF. Its prefix and any
        // sparse checkpoints remain valid; count it again when it is complete at the new EOF.
        if self.last_line_start < old_length {
            self.progress.line_count -= 1;
            self.indexed_end = self.last_line_start;
        }
        if rewind {
            self.progress.bytes_scanned -= 1;
            self.previous_cr = previous_cr;
        }
    }

    pub fn indexed_end(&self) -> u64 {
        self.indexed_end
    }

    pub fn checkpoint(&self, line: u64) -> io::Result<(u64, u64)> {
        if line >= self.progress.line_count {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "Line is outside the indexed range",
            ));
        }
        let index = self
            .checkpoints
            .partition_point(|(number, _)| *number <= line);
        Ok(self.checkpoints[index - 1])
    }
}
