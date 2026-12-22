//! The Cinder log engine, exposed to the .NET app as a plain C API.
//!
//! Rules every exported function follows (docs/architecture.md, "The C API"):
//! - A panic must never cross `extern "C"` (it aborts the whole app), so each export wraps its body in
//!   `guard` and turns a panic into an error value.
//! - Rust owns what Rust allocates. The app holds opaque handles and hands them back to the matching
//!   `cinder_*_free` function. The app never frees Rust memory itself.
//! - Strings cross as UTF-8 pointer plus length, never as NUL-terminated text.

mod file_session;
mod gzip;
mod line_index;
mod search;
mod search_text;
mod text_format;
mod timestamp;

use file_session::{FileSession, LineSlice};
use gzip::GzipReader;
use line_index::IndexProgress;
use search::{SearchCursor, SearchMatch, SearchProgress};
use std::cell::RefCell;
use std::panic::{UnwindSafe, catch_unwind};
use std::{path::Path, ptr, slice, str};
use text_format::{FormatInfo, FormatOptions};
use timestamp::{TimestampCursor, TimestampProgress, TimestampRecord};

/// Bumped on every change to the C API that the app must know about. The app refuses to start on a mismatch.
pub const ABI_VERSION: u32 = 10;

const OK: i32 = 0;
const INVALID_ARGUMENT: i32 = 1;
const IO_ERROR: i32 = 2;
const PANIC: i32 = 3;

thread_local! {
    static LAST_ERROR: RefCell<String> = const { RefCell::new(String::new()) };
}

/// Runs `body`, returning `on_panic` if it panics.
fn guard<T>(on_panic: T, body: impl FnOnce() -> T + UnwindSafe) -> T {
    catch_unwind(body).unwrap_or(on_panic)
}

/// The C API version this DLL implements. Returns 0 only if the call itself panicked.
#[unsafe(no_mangle)]
pub extern "C" fn cinder_abi_version() -> u32 {
    guard(0, || ABI_VERSION)
}

fn fail(code: i32, message: impl ToString) -> i32 {
    LAST_ERROR.with(|error| *error.borrow_mut() = message.to_string());
    code
}

fn call(body: impl FnOnce() -> i32 + UnwindSafe) -> i32 {
    guard(PANIC, || {
        LAST_ERROR.with(|error| error.borrow_mut().clear());
        body()
    })
}

/// Returns the error message length and copies it into an optional caller buffer. The caller must
/// retrieve the message on the same thread, before making another operation on the C API.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_last_error(buffer: *mut u8, capacity: usize) -> usize {
    guard(0, || {
        LAST_ERROR.with(|error| {
            let error = error.borrow();
            if !buffer.is_null() && capacity != 0 {
                unsafe {
                    ptr::copy_nonoverlapping(error.as_ptr(), buffer, error.len().min(capacity))
                };
            }
            error.len()
        })
    })
}

/// Opens a streaming gzip decoder. The caller owns the output buffer used by each read.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_gzip_open(
    path: *const u8,
    path_length: usize,
    output: *mut *mut GzipReader,
) -> i32 {
    call(|| {
        if output.is_null() {
            return fail(INVALID_ARGUMENT, "Missing output pointer");
        }
        unsafe { *output = ptr::null_mut() };
        if path.is_null() || path_length == 0 || path_length > isize::MAX as usize {
            return fail(INVALID_ARGUMENT, "Missing or invalid gzip path");
        }
        let path = match str::from_utf8(unsafe { slice::from_raw_parts(path, path_length) }) {
            Ok(path) => path,
            Err(error) => return fail(INVALID_ARGUMENT, error),
        };
        match GzipReader::open(Path::new(path)) {
            Ok(reader) => {
                unsafe { *output = Box::into_raw(Box::new(reader)) };
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Reads decompressed data, validating each member's checksum and trailer. Completion is reported separately so empty members remain cancellable.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_gzip_read(
    reader: *const GzipReader,
    buffer: *mut u8,
    capacity: usize,
    written: *mut usize,
    complete: *mut u32,
) -> i32 {
    call(|| {
        if written.is_null() || complete.is_null() {
            return fail(INVALID_ARGUMENT, "Missing output count");
        }
        unsafe {
            *written = 0;
            *complete = 0
        };
        if reader.is_null() || buffer.is_null() || capacity == 0 || capacity > isize::MAX as usize {
            return fail(INVALID_ARGUMENT, "Invalid gzip reader or buffer");
        }
        let buffer = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*reader }.read(buffer) {
            Ok((count, finished)) => {
                unsafe {
                    *written = count;
                    *complete = u32::from(finished)
                };
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_gzip_free(reader: *mut GzipReader) {
    guard((), || {
        if !reader.is_null() {
            drop(unsafe { Box::from_raw(reader) });
        }
    });
}

/// Opens a session. The caller provides a UTF-8 path and writable output pointers. The returned
/// handle is valid until it is freed; never free it while an operation is in flight.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_open(
    path: *const u8,
    path_length: usize,
    encoding: u32,
    line_mode: u32,
    output: *mut *mut FileSession,
    length: *mut u64,
    format: *mut FormatInfo,
) -> i32 {
    call(|| {
        if output.is_null() || length.is_null() || format.is_null() {
            return fail(INVALID_ARGUMENT, "Missing output pointer");
        }
        unsafe {
            *output = ptr::null_mut();
            *length = 0;
            *format = FormatInfo::default();
        }
        if path.is_null() || path_length == 0 || path_length > isize::MAX as usize {
            return fail(INVALID_ARGUMENT, "Missing or invalid file path");
        }
        let path = match str::from_utf8(unsafe { slice::from_raw_parts(path, path_length) }) {
            Ok(path) => path,
            Err(error) => return fail(INVALID_ARGUMENT, error),
        };
        let options = match FormatOptions::from_codes(encoding, line_mode) {
            Ok(options) => options,
            Err(error) => return fail(INVALID_ARGUMENT, error),
        };
        match FileSession::open(Path::new(path), options) {
            Ok(session) => {
                unsafe {
                    *length = session.length();
                    *format = session.format().info();
                    *output = Box::into_raw(Box::new(session));
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Reads at most `capacity` bytes at the given offset. The caller owns the buffer and the output
/// count. A successful read at or beyond the end of the session returns zero bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_read(
    session: *const FileSession,
    offset: u64,
    buffer: *mut u8,
    capacity: usize,
    written: *mut usize,
) -> i32 {
    call(|| {
        if written.is_null() {
            return fail(INVALID_ARGUMENT, "Missing output count");
        }
        unsafe {
            *written = 0;
        }
        if session.is_null()
            || (buffer.is_null() && capacity != 0)
            || capacity > isize::MAX as usize
        {
            return fail(INVALID_ARGUMENT, "Invalid session or buffer");
        }
        if capacity == 0 {
            return OK;
        }
        let buffer = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*session }.read(offset, buffer) {
            Ok(count) => {
                unsafe {
                    *written = count;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_free(session: *mut FileSession) {
    guard((), || {
        if !session.is_null() {
            drop(unsafe { Box::from_raw(session) });
        }
    })
}

/// Poll the original path and extend the current snapshot when it has only appended.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_refresh(
    session: *const FileSession,
    change: *mut u32,
    length: *mut u64,
) -> i32 {
    call(|| {
        if session.is_null() || change.is_null() || length.is_null() {
            return fail(INVALID_ARGUMENT, "Invalid file refresh output");
        }
        let session = unsafe { &*session };
        match session.refresh() {
            Ok(value) => {
                unsafe {
                    *change = value as u32;
                    *length = session.length();
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Index one bounded chunk. Call repeatedly until `complete` is nonzero, stopping between calls to cancel.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_index_next(
    session: *const FileSession,
    progress: *mut IndexProgress,
) -> i32 {
    call(|| {
        if session.is_null() || progress.is_null() {
            return fail(INVALID_ARGUMENT, "Invalid session or progress pointer");
        }
        match unsafe { &*session }.index_next() {
            Ok(value) => {
                unsafe {
                    *progress = value;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Read a bounded byte range of a zero-based indexed line, without its terminator. The requested
/// offset and buffer end are adjusted to whole encoded characters. The result reports the full
/// line byte length, actual starting offset and bytes copied to the caller's buffer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_session_read_line(
    session: *const FileSession,
    line: u64,
    offset: u64,
    buffer: *mut u8,
    capacity: usize,
    result: *mut LineSlice,
) -> i32 {
    call(|| {
        if session.is_null()
            || buffer.is_null()
            || capacity == 0
            || capacity > 64 * 1024
            || result.is_null()
        {
            return fail(
                INVALID_ARGUMENT,
                "Invalid session, line buffer or output pointer",
            );
        }
        let buffer = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*session }.read_line_slice(line, offset, buffer) {
            Ok(slice) => {
                unsafe {
                    *result = slice;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Open a bounded scanner for timestamped lines in the current snapshot.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_timestamp_new(
    session: *const FileSession,
    output: *mut *mut TimestampCursor,
) -> i32 {
    call(|| {
        if session.is_null() || output.is_null() {
            return fail(INVALID_ARGUMENT, "Invalid timestamp session or output");
        }
        unsafe {
            *output = ptr::null_mut();
        }
        match TimestampCursor::new(unsafe { &*session }) {
            Ok(cursor) => {
                unsafe {
                    *output = Box::into_raw(Box::new(cursor));
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_timestamp_step(
    session: *const FileSession,
    cursor: *const TimestampCursor,
    buffer: *mut TimestampRecord,
    capacity: usize,
    progress: *mut TimestampProgress,
    written: *mut usize,
) -> i32 {
    call(|| {
        if session.is_null()
            || cursor.is_null()
            || buffer.is_null()
            || progress.is_null()
            || written.is_null()
            || capacity == 0
            || capacity > 512
        {
            return fail(INVALID_ARGUMENT, "Invalid timestamp page buffer");
        }
        let records = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*cursor }.step(unsafe { &*session }, records) {
            Ok((value, count)) => {
                unsafe {
                    *progress = value;
                    *written = count;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_timestamp_free(cursor: *mut TimestampCursor) {
    guard((), || {
        if !cursor.is_null() {
            drop(unsafe { Box::from_raw(cursor) });
        }
    });
}

/// Create a search cursor for an open file snapshot. Flags are case-sensitive (1), whole-word
/// (2) and regular expression (4). The caller must pass the same file session to each step.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_new(
    session: *const FileSession,
    query: *const u8,
    length: usize,
    flags: u32,
    output: *mut *mut SearchCursor,
) -> i32 {
    call(|| {
        if output.is_null() {
            return fail(INVALID_ARGUMENT, "Missing search output");
        }
        unsafe {
            *output = ptr::null_mut();
        }
        if session.is_null() || query.is_null() || length == 0 || length > isize::MAX as usize {
            return fail(INVALID_ARGUMENT, "Missing search pattern or file session");
        }
        let query = match str::from_utf8(unsafe { slice::from_raw_parts(query, length) }) {
            Ok(query) => query,
            Err(error) => return fail(INVALID_ARGUMENT, error),
        };
        match SearchCursor::new(unsafe { &*session }, query, flags) {
            Ok(search) => {
                unsafe {
                    *output = Box::into_raw(Box::new(search));
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_step(
    session: *const FileSession,
    search: *const SearchCursor,
    progress: *mut SearchProgress,
) -> i32 {
    call(|| {
        if session.is_null() || search.is_null() || progress.is_null() {
            return fail(
                INVALID_ARGUMENT,
                "Invalid search session or progress pointer",
            );
        }
        match unsafe { &*search }.step(unsafe { &*session }) {
            Ok(value) => {
                unsafe {
                    *progress = value;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_progress(
    search: *const SearchCursor,
    progress: *mut SearchProgress,
) -> i32 {
    call(|| {
        if search.is_null() || progress.is_null() {
            return fail(INVALID_ARGUMENT, "Invalid search or progress pointer");
        }
        match unsafe { &*search }.progress() {
            Ok(value) => {
                unsafe {
                    *progress = value;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_page(
    search: *const SearchCursor,
    start: u64,
    buffer: *mut SearchMatch,
    capacity: usize,
    written: *mut usize,
) -> i32 {
    call(|| {
        if search.is_null()
            || buffer.is_null()
            || written.is_null()
            || capacity == 0
            || capacity > 512
        {
            return fail(INVALID_ARGUMENT, "Invalid search result page buffer");
        }
        let buffer = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*search }.page(start, buffer) {
            Ok(count) => {
                unsafe {
                    *written = count;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_lower_bound(
    search: *const SearchCursor,
    line: u64,
    output: *mut u64,
) -> i32 {
    call(|| {
        if search.is_null() || output.is_null() {
            return fail(INVALID_ARGUMENT, "Invalid search or line lookup output");
        }
        match unsafe { &*search }.lower_bound(line) {
            Ok(value) => {
                unsafe {
                    *output = value;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_line_matches(
    search: *const SearchCursor,
    line: u64,
    start: u64,
    end: u64,
    buffer: *mut SearchMatch,
    capacity: usize,
    written: *mut usize,
) -> i32 {
    call(|| {
        if search.is_null()
            || buffer.is_null()
            || written.is_null()
            || end < start
            || capacity == 0
            || capacity > 16384
        {
            return fail(INVALID_ARGUMENT, "Invalid visible match buffer");
        }
        let buffer = unsafe { slice::from_raw_parts_mut(buffer, capacity) };
        match unsafe { &*search }.line_matches(line, start, end, buffer) {
            Ok(count) => {
                unsafe {
                    *written = count;
                }
                OK
            }
            Err(error) => fail(IO_ERROR, error),
        }
    })
}

/// Signal cancellation without waiting for the search state lock. The partial result store stays valid.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_cancel(search: *const SearchCursor) {
    guard((), || {
        if !search.is_null() {
            unsafe { &*search }.cancel();
        }
    })
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn cinder_search_free(search: *mut SearchCursor) {
    guard((), || {
        if !search.is_null() {
            drop(unsafe { Box::from_raw(search) });
        }
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn timestamp_and_refresh_exports_keep_scan_snapshots_bounded() {
        use std::io::Write;
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("timestamps.log");
        std::fs::write(&path, b"2026-03-01 10:00:00 first\n").unwrap();
        let utf8 = path.to_str().unwrap().as_bytes();
        let mut file = ptr::null_mut();
        let mut length = 0;
        let mut format = FormatInfo::default();
        let mut cursor = ptr::null_mut();
        let mut progress = TimestampProgress::default();
        let mut page = [TimestampRecord::default(); 2];
        let mut written = 0;
        unsafe {
            assert_eq!(
                cinder_session_open(
                    utf8.as_ptr(),
                    utf8.len(),
                    0,
                    0,
                    &mut file,
                    &mut length,
                    &mut format
                ),
                OK
            );
            assert_eq!(cinder_timestamp_new(file, &mut cursor), OK);
            assert_eq!(
                cinder_timestamp_step(
                    file,
                    cursor,
                    page.as_mut_ptr(),
                    page.len(),
                    &mut progress,
                    &mut written
                ),
                OK
            );
            assert_eq!(written, 1);
            assert_eq!(page[0].line, 0);
            assert_eq!(page[0].byte_offset, 0);
            let mut writer = std::fs::OpenOptions::new()
                .append(true)
                .open(&path)
                .unwrap();
            writer.write_all(b"2026-03-01 10:01:00 second\n").unwrap();
            writer.flush().unwrap();
            let mut change = 0;
            assert_eq!(cinder_session_refresh(file, &mut change, &mut length), OK);
            assert_eq!(change, 1);
            assert_eq!(
                cinder_timestamp_step(
                    file,
                    cursor,
                    page.as_mut_ptr(),
                    page.len(),
                    &mut progress,
                    &mut written
                ),
                IO_ERROR
            );
            cinder_timestamp_free(cursor);
            assert_eq!(cinder_timestamp_new(file, &mut cursor), OK);
            assert_eq!(
                cinder_timestamp_step(
                    file,
                    cursor,
                    page.as_mut_ptr(),
                    page.len(),
                    &mut progress,
                    &mut written
                ),
                OK
            );
            assert_eq!(written, 2);
            assert_eq!(
                page[1].byte_offset,
                b"2026-03-01 10:00:00 first\n".len() as u64
            );
            assert_eq!(page[1].line, 1);
            cinder_timestamp_free(cursor);
            cinder_session_free(file);
        }
    }

    #[test]
    fn abi_version_is_the_constant() {
        assert_eq!(cinder_abi_version(), ABI_VERSION);
        assert_ne!(ABI_VERSION, 0, "0 means the call panicked");
    }

    #[test]
    fn guard_turns_a_panic_into_the_fallback() {
        assert_eq!(guard(7, || -> u32 { panic!("boom") }), 7);
        assert_eq!(guard(7, || 1), 1);
    }

    #[test]
    fn file_session_can_be_opened_read_and_freed_through_ffi() {
        let path = std::env::temp_dir().join(format!("cinder-ffi-{}.log", std::process::id()));
        std::fs::write(&path, b"one\r\ntwo\n").unwrap();
        let path_bytes = path.to_str().unwrap().as_bytes();
        let mut session = ptr::null_mut();
        let mut length = 0;
        let mut format = FormatInfo::default();
        let mut bytes = [0; 8];
        let mut written = 0;
        unsafe {
            assert_eq!(
                cinder_session_open(
                    path_bytes.as_ptr(),
                    path_bytes.len(),
                    0,
                    0,
                    &mut session,
                    &mut length,
                    &mut format
                ),
                OK
            );
            assert_eq!(length, 9);
            assert_eq!(format.encoding, 1);
            assert_eq!(format.detected_endings, 3);
            assert_eq!(
                cinder_session_read(session, 5, bytes.as_mut_ptr(), bytes.len(), &mut written),
                OK
            );
            assert_eq!(&bytes[..written], b"two\n");
            assert_eq!(
                cinder_session_read(
                    session,
                    length,
                    bytes.as_mut_ptr(),
                    bytes.len(),
                    &mut written
                ),
                OK
            );
            assert_eq!(written, 0);
            cinder_session_free(session);
        }
        std::fs::remove_file(&path).unwrap();
        unsafe {
            assert_eq!(
                cinder_session_open(
                    path_bytes.as_ptr(),
                    path_bytes.len(),
                    0,
                    0,
                    &mut session,
                    &mut length,
                    &mut format
                ),
                IO_ERROR
            );
            assert!(session.is_null());
            assert!(cinder_last_error(ptr::null_mut(), 0) > 0);
        }
    }

    #[test]
    fn search_exports_return_matching_occurrences_and_release_handles() {
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("query.log");
        std::fs::write(&path, b"error ERROR\nother\n").unwrap();
        let path = path.to_str().unwrap().as_bytes();
        let mut file = ptr::null_mut();
        let mut length = 0;
        let mut format = FormatInfo::default();
        let mut search = ptr::null_mut();
        let mut progress = SearchProgress::default();
        let mut page = [SearchMatch::default(); 2];
        let mut written = 0;
        unsafe {
            assert_eq!(
                cinder_session_open(
                    path.as_ptr(),
                    path.len(),
                    0,
                    0,
                    &mut file,
                    &mut length,
                    &mut format
                ),
                OK
            );
            assert_eq!(
                cinder_search_new(file, b"error".as_ptr(), 5, 0, &mut search),
                OK
            );
            assert_eq!(cinder_search_step(file, search, &mut progress), OK);
            assert_eq!(progress.match_count, 2);
            assert_eq!(
                cinder_search_page(search, 0, page.as_mut_ptr(), page.len(), &mut written),
                OK
            );
            assert_eq!(written, 2);
            assert_eq!((page[1].line, page[1].offset), (0, 6));
            assert_eq!(
                cinder_search_line_matches(
                    search,
                    0,
                    7,
                    9,
                    page.as_mut_ptr(),
                    page.len(),
                    &mut written
                ),
                OK
            );
            assert_eq!(written, 1);
            assert_eq!(page[0].index, 1);
            cinder_search_cancel(search);
            cinder_search_free(search);
            assert_eq!(
                cinder_search_new(file, b"error".as_ptr(), 5, 16, &mut search),
                OK
            );
            assert_eq!(cinder_search_step(file, search, &mut progress), OK);
            assert_eq!(progress.match_count, 1);
            let mut ordinal = u64::MAX;
            assert_eq!(cinder_search_lower_bound(search, 1, &mut ordinal), OK);
            assert_eq!(ordinal, 0);
            assert_eq!(cinder_search_lower_bound(search, 2, &mut ordinal), OK);
            assert_eq!(ordinal, 1);
            assert_eq!(
                cinder_search_page(search, 0, page.as_mut_ptr(), page.len(), &mut written),
                OK
            );
            assert_eq!(written, 1);
            assert_eq!(page[0].line, 1);
            cinder_search_free(search);
            cinder_session_free(file);
        }
    }
}
