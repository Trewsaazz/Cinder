use crate::text_format::Encoding;
use std::borrow::Cow;

/// Decoded text and its scalar boundaries in the original encoded window. Valid UTF-8 needs
/// neither a copy nor a mapping; other encodings record only scalar boundaries.
pub struct Decoded<'a> {
    pub text: Cow<'a, str>,
    pub raw_len: usize,
    boundaries: Vec<(u32, u32)>,
}

impl<'a> Decoded<'a> {
    pub fn new(bytes: &'a [u8], encoding: Encoding, complete: bool) -> Self {
        if encoding == Encoding::Utf8 {
            match str::from_utf8(bytes) {
                Ok(text) => {
                    return Self {
                        text: Cow::Borrowed(text),
                        raw_len: bytes.len(),
                        boundaries: vec![],
                    };
                }
                Err(error) if !complete && error.error_len().is_none() => {
                    let length = error.valid_up_to();
                    return Self {
                        text: Cow::Borrowed(str::from_utf8(&bytes[..length]).unwrap()),
                        raw_len: length,
                        boundaries: vec![],
                    };
                }
                _ => {}
            }
        }
        let mut text = String::new();
        let mut boundaries = Vec::new();
        let mut position = 0;
        while position < bytes.len() {
            let remaining = &bytes[position..];
            let unit = match encoding {
                Encoding::Utf8 => utf8_unit(remaining, complete),
                Encoding::Utf16Le | Encoding::Utf16Be => utf16_unit(remaining, encoding, complete),
                Encoding::Windows1252 => Some((windows1252(remaining[0]), 1)),
            };
            let Some((character, length)) = unit else {
                break;
            };
            boundaries.push((text.len() as u32, position as u32));
            text.push(character);
            position += length;
        }
        boundaries.push((text.len() as u32, position as u32));
        Self {
            text: Cow::Owned(text),
            raw_len: position,
            boundaries,
        }
    }

    pub fn raw_at(&self, text_offset: usize) -> usize {
        if self.boundaries.is_empty() {
            return text_offset;
        }
        let index = self
            .boundaries
            .binary_search_by_key(&(text_offset as u32), |pair| pair.0)
            .unwrap();
        self.boundaries[index].1 as usize
    }

    /// First scalar boundary at or after a source byte offset.
    pub fn text_at(&self, raw_offset: usize) -> usize {
        let mut offset = raw_offset.min(self.raw_len);
        if self.boundaries.is_empty() {
            while !self.text.is_char_boundary(offset) {
                offset += 1;
            }
            return offset;
        }
        let index = self
            .boundaries
            .partition_point(|pair| (pair.1 as usize) < offset);
        self.boundaries[index].0 as usize
    }

    pub fn raw_at_or_before(&self, raw_offset: usize) -> usize {
        let text_offset = self.text_at(raw_offset);
        let aligned = self.raw_at(text_offset);
        if aligned <= raw_offset {
            aligned
        } else {
            self.raw_at(
                self.text[..text_offset]
                    .char_indices()
                    .next_back()
                    .map_or(0, |(position, _)| position),
            )
        }
    }
}

fn utf8_unit(bytes: &[u8], complete: bool) -> Option<(char, usize)> {
    let width = match bytes[0] {
        0..=0x7f => return Some((bytes[0] as char, 1)),
        0xc2..=0xdf => 2,
        0xe0..=0xef => 3,
        0xf0..=0xf4 => 4,
        _ => return Some(('\u{fffd}', 1)),
    };
    let length = width.min(bytes.len());
    match str::from_utf8(&bytes[..length]) {
        Ok(text) => Some((text.chars().next().unwrap(), length)),
        Err(error) if error.error_len().is_none() && !complete => None,
        Err(error) => Some(('\u{fffd}', error.error_len().unwrap_or(length))),
    }
}

fn utf16_unit(bytes: &[u8], encoding: Encoding, complete: bool) -> Option<(char, usize)> {
    if bytes.len() < 2 {
        return complete.then_some(('\u{fffd}', 1));
    }
    let unit = |pair: &[u8]| {
        if encoding == Encoding::Utf16Le {
            u16::from_le_bytes([pair[0], pair[1]])
        } else {
            u16::from_be_bytes([pair[0], pair[1]])
        }
    };
    let first = unit(bytes);
    if (0xd800..=0xdbff).contains(&first) {
        if bytes.len() < 4 && !complete {
            return None;
        }
        if bytes.len() >= 4 {
            let second = unit(&bytes[2..]);
            if (0xdc00..=0xdfff).contains(&second) {
                let scalar = 0x10000 + ((first as u32 - 0xd800) << 10) + second as u32 - 0xdc00;
                return Some((char::from_u32(scalar).unwrap(), 4));
            }
        }
    }
    Some((char::from_u32(first as u32).unwrap_or('\u{fffd}'), 2))
}

fn windows1252(byte: u8) -> char {
    const SPECIAL: [char; 32] = [
        '€', '\u{81}', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\u{8d}', 'Ž',
        '\u{8f}', '\u{90}', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\u{9d}',
        'ž', 'Ÿ',
    ];
    if (0x80..=0x9f).contains(&byte) {
        SPECIAL[(byte - 0x80) as usize]
    } else {
        byte as char
    }
}
