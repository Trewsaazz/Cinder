//! The Cinder log engine, exposed to the .NET app as a plain C API.
//!
//! Rules every exported function follows (docs/architecture.md, "The C API"):
//! - A panic must never cross `extern "C"` (it aborts the whole app), so each export wraps its body in
//!   `guard` and turns a panic into an error value.
//! - Rust owns what Rust allocates. The app holds opaque handles and hands them back to the matching
//!   `cinder_*_free` function. The app never frees Rust memory itself.
//! - Strings cross as UTF-8 pointer plus length, never as NUL-terminated text.

mod file_session;
mod line_index;
mod text_format;

use file_session::{FileSession, LineSlice};
use line_index::IndexProgress;
use std::cell::RefCell;
use std::panic::{UnwindSafe, catch_unwind};
use std::{path::Path, ptr, slice, str};
use text_format::{FormatInfo, FormatOptions};

/// Bumped on every change to the C API that the app must know about. The app refuses to start on a mismatch.
pub const ABI_VERSION: u32 = 5;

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

#[cfg(test)]
mod tests {
    use super::*;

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
}
