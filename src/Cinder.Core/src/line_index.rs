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
}

impl LineIndex {
    pub fn new() -> Self {
        Self {
            progress: IndexProgress::default(),
            checkpoints: vec![(0, 0)],
            last_line_start: 0,
        }
    }

    pub fn progress(&self) -> IndexProgress {
        self.progress
    }

    pub fn scan(&mut self, bytes: &[u8], length: u64) {
        for (index, byte) in bytes.iter().enumerate() {
            if *byte != b'\n' {
                continue;
            }
            self.progress.line_count += 1;
            self.last_line_start = self.progress.bytes_scanned + index as u64 + 1;
            let (last_line, last_offset) = *self.checkpoints.last().unwrap();
            if self.progress.line_count - last_line >= CHECKPOINT_LINES
                || self.last_line_start - last_offset >= CHECKPOINT_BYTES
            {
                self.checkpoints
                    .push((self.progress.line_count, self.last_line_start));
            }
        }
        self.progress.bytes_scanned += bytes.len() as u64;
        if self.progress.bytes_scanned == length {
            if self.last_line_start < length {
                self.progress.line_count += 1;
            }
            self.progress.complete = 1;
        }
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
