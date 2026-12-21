use std::io;

pub const DETECTION_BYTES: usize = 64 * 1024;

#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Encoding {
    Utf8 = 1,
    Utf16Le = 2,
    Utf16Be = 3,
    Windows1252 = 4,
}

#[repr(u32)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum LineMode {
    #[default]
    Auto = 0,
    Lf = 1,
    Crlf = 2,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct FormatOptions {
    pub encoding: Option<Encoding>,
    pub line_mode: LineMode,
}

impl FormatOptions {
    pub fn from_codes(encoding: u32, line_mode: u32) -> io::Result<Self> {
        Ok(Self {
            encoding: match encoding {
                0 => None,
                1 => Some(Encoding::Utf8),
                2 => Some(Encoding::Utf16Le),
                3 => Some(Encoding::Utf16Be),
                4 => Some(Encoding::Windows1252),
                _ => {
                    return Err(io::Error::new(
                        io::ErrorKind::InvalidInput,
                        "Unknown encoding",
                    ));
                }
            },
            line_mode: match line_mode {
                0 => LineMode::Auto,
                1 => LineMode::Lf,
                2 => LineMode::Crlf,
                _ => {
                    return Err(io::Error::new(
                        io::ErrorKind::InvalidInput,
                        "Unknown line ending",
                    ));
                }
            },
        })
    }
}

#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct FormatInfo {
    pub encoding: u32,
    // Bit 0 = LF, bit 1 = CRLF. Zero means no delimiter seen yet.
    pub detected_endings: u32,
    pub bom_bytes: u32,
}

#[derive(Clone, Copy, Debug)]
pub struct TextFormat {
    pub encoding: Encoding,
    pub mode: LineMode,
    pub bom_bytes: usize,
    pub detected_endings: u32,
}

impl TextFormat {
    pub fn detect(prefix: &[u8], complete: bool, options: FormatOptions) -> Self {
        let encoding = options
            .encoding
            .unwrap_or_else(|| detect_encoding(prefix, complete));
        let bom_bytes = match encoding {
            Encoding::Utf8 if prefix.starts_with(&[0xef, 0xbb, 0xbf]) => 3,
            Encoding::Utf16Le if prefix.starts_with(&[0xff, 0xfe]) => 2,
            Encoding::Utf16Be if prefix.starts_with(&[0xfe, 0xff]) => 2,
            _ => 0,
        };
        let mut format = Self {
            encoding,
            mode: options.line_mode,
            bom_bytes,
            detected_endings: 0,
        };
        let mut endings = 0;
        format.visit_newlines(&prefix[bom_bytes..], false, |_, crlf| {
            endings |= if crlf { 2 } else { 1 };
            false
        });
        format.detected_endings = endings;
        format
    }

    pub fn info(self) -> FormatInfo {
        FormatInfo {
            encoding: self.encoding as u32,
            detected_endings: self.detected_endings,
            bom_bytes: self.bom_bytes as u32,
        }
    }

    pub fn unit_bytes(self) -> usize {
        if matches!(self.encoding, Encoding::Utf16Le | Encoding::Utf16Be) {
            2
        } else {
            1
        }
    }

    pub fn accepts(self, crlf: bool) -> bool {
        self.mode != LineMode::Crlf || crlf
    }

    pub fn delimiter_bytes(self, crlf: bool) -> usize {
        self.unit_bytes()
            * if crlf && self.mode != LineMode::Lf {
                2
            } else {
                1
            }
    }

    pub fn ends_with_cr(self, bytes: &[u8]) -> bool {
        match self.encoding {
            Encoding::Utf16Le => bytes.ends_with(&[13, 0]) && bytes.len() % 2 == 0,
            Encoding::Utf16Be => bytes.ends_with(&[0, 13]) && bytes.len() % 2 == 0,
            _ => bytes.ends_with(b"\r"),
        }
    }

    /// Visits line-feed code units (end offset, whether preceded by CR). The visitor returns true
    /// to stop early. Byte-oriented encodings use memchr; UTF-16 scans aligned code units.
    pub fn visit_newlines(
        self,
        bytes: &[u8],
        previous_cr: bool,
        mut visitor: impl FnMut(usize, bool) -> bool,
    ) {
        if self.unit_bytes() == 1 {
            for position in memchr::memchr_iter(b'\n', bytes) {
                let crlf = if position == 0 {
                    previous_cr
                } else {
                    bytes[position - 1] == b'\r'
                };
                if visitor(position + 1, crlf) {
                    break;
                }
            }
        } else {
            let mut cr = previous_cr;
            for (position, pair) in bytes.chunks_exact(2).enumerate() {
                let unit = if self.encoding == Encoding::Utf16Le {
                    u16::from_le_bytes([pair[0], pair[1]])
                } else {
                    u16::from_be_bytes([pair[0], pair[1]])
                };
                if unit == 10 && visitor((position + 1) * 2, cr) {
                    break;
                }
                cr = unit == 13;
            }
        }
    }
}

fn detect_encoding(prefix: &[u8], complete: bool) -> Encoding {
    if prefix.starts_with(&[0xef, 0xbb, 0xbf]) {
        return Encoding::Utf8;
    }
    if prefix.starts_with(&[0xff, 0xfe]) {
        return Encoding::Utf16Le;
    }
    if prefix.starts_with(&[0xfe, 0xff]) {
        return Encoding::Utf16Be;
    }
    let pairs = prefix.len() / 2;
    if pairs >= 2 {
        let (mut even, mut odd) = (0, 0);
        for pair in prefix.chunks_exact(2) {
            even += usize::from(pair[0] == 0);
            odd += usize::from(pair[1] == 0);
        }
        // Text with repeated ASCII-range UTF-16 code units has zeros predominantly on one side.
        if odd * 4 >= pairs && even * 20 < pairs {
            return Encoding::Utf16Le;
        }
        if even * 4 >= pairs && odd * 20 < pairs {
            return Encoding::Utf16Be;
        }
    }
    match str::from_utf8(prefix) {
        Ok(_) => Encoding::Utf8,
        Err(error) if !complete && error.error_len().is_none() => Encoding::Utf8,
        Err(_) => Encoding::Windows1252,
    }
}
