use flate2::bufread::GzDecoder;
use std::fs::{File, OpenOptions};
use std::io::{self, BufRead, BufReader, Read};
use std::path::Path;
use std::sync::Mutex;

pub struct GzipReader(Mutex<Option<GzDecoder<BufReader<File>>>>);

impl GzipReader {
    pub fn open(path: &Path) -> io::Result<Self> {
        let mut options = OpenOptions::new();
        options.read(true);
        // Keep the compressed snapshot stable during extraction.
        #[cfg(windows)]
        {
            use std::os::windows::fs::OpenOptionsExt;
            options.share_mode(1); // FILE_SHARE_READ
        }
        let file = options.open(path)?;
        if !file.metadata()?.is_file() {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "Not a regular gzip file",
            ));
        }
        Ok(Self(Mutex::new(Some(GzDecoder::new(BufReader::new(file))))))
    }

    pub fn read(&self, buffer: &mut [u8]) -> io::Result<(usize, bool)> {
        let mut state = self
            .0
            .lock()
            .map_err(|_| io::Error::other("Gzip session is unavailable"))?;
        let Some(decoder) = state.as_mut() else {
            return Ok((0, true));
        };
        let count = decoder.read(buffer)?;
        if count != 0 {
            return Ok((count, false));
        }

        // A step stops at a member boundary even if the member was empty. Cancellation can
        // therefore be observed between arbitrarily many empty concatenated members.
        let mut input = state.take().unwrap().into_inner();
        if input.fill_buf()?.is_empty() {
            Ok((0, true))
        } else {
            *state = Some(GzDecoder::new(input));
            Ok((0, false))
        }
    }
}
#[cfg(test)]
mod tests {
    use crate::{cinder_gzip_free, cinder_gzip_open, cinder_gzip_read};
    use flate2::{Compression, write::GzEncoder};
    use std::{io::Write, ptr};

    #[test]
    fn gzip_c_api_streams_members_and_rejects_truncation() {
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("input.gz");
        let encode = |payload: &[u8]| {
            let mut writer = GzEncoder::new(Vec::new(), Compression::fast());
            writer.write_all(payload).unwrap();
            writer.finish().unwrap()
        };
        let mut compressed = encode(b"first\n");
        compressed.extend(encode(b""));
        compressed.extend(encode(b"second\n"));
        let path_string = path.to_str().unwrap();
        for truncated in [false, true] {
            std::fs::write(
                &path,
                &compressed[..compressed.len() - usize::from(truncated)],
            )
            .unwrap();
            let mut reader = ptr::null_mut();
            assert_eq!(
                unsafe { cinder_gzip_open(path_string.as_ptr(), path_string.len(), &mut reader) },
                0
            );
            let mut output = Vec::new();
            let mut buffer = [0; 3];
            let failed = loop {
                let mut count = 0;
                let mut complete = 0;
                let status = unsafe {
                    cinder_gzip_read(
                        reader,
                        buffer.as_mut_ptr(),
                        buffer.len(),
                        &mut count,
                        &mut complete,
                    )
                };
                if status != 0 {
                    break true;
                }
                if complete != 0 {
                    break false;
                }
                output.extend_from_slice(&buffer[..count]);
            };
            unsafe { cinder_gzip_free(reader) };
            assert_eq!(failed, truncated);
            if !truncated {
                assert_eq!(output, b"first\nsecond\n");
            }
        }
    }
}
