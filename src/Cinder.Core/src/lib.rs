//! The Cinder log engine, exposed to the .NET app as a plain C API.
//!
//! Rules every exported function follows (docs/architecture.md, "The C API"):
//! - A panic must never cross `extern "C"` (it aborts the whole app), so each export wraps its body in
//!   `guard` and turns a panic into an error value.
//! - Rust owns what Rust allocates. The app holds opaque handles and hands them back to the matching
//!   `cinder_*_free` function. The app never frees Rust memory itself.
//! - Strings cross as UTF-8 pointer plus length, never as NUL-terminated text.

use std::panic::{UnwindSafe, catch_unwind};

/// Bumped on every change to the C API that the app must know about. The app refuses to start on a mismatch.
pub const ABI_VERSION: u32 = 1;

/// Runs `body`, returning `on_panic` if it panics.
fn guard<T>(on_panic: T, body: impl FnOnce() -> T + UnwindSafe) -> T {
    catch_unwind(body).unwrap_or(on_panic)
}

/// The C API version this DLL implements. Returns 0 only if the call itself panicked.
#[unsafe(no_mangle)]
pub extern "C" fn cinder_abi_version() -> u32 {
    guard(0, || ABI_VERSION)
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
}
