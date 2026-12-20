# Architecture

**Status:** the shell exists (a themed, empty main window) and the Rust core exports one function, the
C API version. Everything else is planned. This page says which is which; update it in the same change
that builds each part.

## Decided

- **Product:** Cinder opens very large log files fast and lets you search, filter and follow them live.
  The aim is that a multi-GB file opens instantly and stays responsive.
- **Platform:** Windows 10 and 11, x64.
- **Stack (decided 2026-12-20):** a Rust core, a C API between them, a WPF UI on .NET 10. Rust was
  chosen over C++20 for the `regex`, `memchr` and `aho-corasick` crates (ripgrep's search engine, with
  linear-time regex), memory safety while parsing untrusted files, and a plain P/Invoke boundary instead
  of C++/CLI. Not benchmarked yet: measure in roadmap Phase 1.
- **Look:** FireStudio's design system, generated from `src/Cinder.App/Theming/design-tokens.json`
  (see [theme.md](theme.md)).

## Layers

1. **Core** (`src/Cinder.Core`, Rust, a Cargo workspace member at the repo root). Built as a `cdylib`
   (`cinder_core.dll`) and an `rlib` so `cargo test` works. File access, line indexing, search and
   tailing will live here. No UI concepts. Today it exports `cinder_abi_version` only.
2. **Interop** (`src/Cinder.App/Interop/NativeCore.cs`). One `[LibraryImport]` method per export. No
   logic: convert, call, convert back.
3. **App** (`src/Cinder.App`, WPF on .NET 10). Today: `App`, `MainWindow` and `Theming/`. View models,
   the session layer and features are not built yet.

Tests: `cargo test` for the core, `tests/Cinder.App.Tests` (xUnit v3) for the app.

## The C API

Rules for every export (also in the header comment of `src/Cinder.Core/src/lib.rs`):

- **No panic crosses `extern "C"`.** Since Rust 1.81 that aborts the whole process. Every export runs its
  body through `guard`, which returns a fallback value (an error code) on panic.
- **Rust owns what Rust allocates.** The app holds opaque handles and passes them back to the matching
  `cinder_*_free` function. The app never frees Rust memory, and Rust never frees .NET memory.
- **Strings are UTF-8 pointer plus length**, never NUL-terminated.
- **Versioning:** `ABI_VERSION` in `lib.rs` and `NativeCore.ExpectedAbiVersion` change together on any
  change the app must know about. `App.OnStartup` refuses to start on a mismatch.
- **Errors** are returned as codes with the message fetched by a separate call; no exceptions cross.
  (Decide the exact shape with the first export that can fail.)

## Build

`dotnet build Cinder.slnx` builds everything. `Cinder.App.csproj` runs `cargo build` before compiling
(release flags for `-c Release`) and copies `cinder_core.dll` beside the app and, through the project
reference, beside the test executable, so the DLL cannot be stale. Output goes to `bin/<Configuration>/`
for every project (`Directory.Build.props` turns off the platform folder). The projects target x64 only.

## Theming

The palettes and metrics are generated: `./eng/generate-tokens.ps1` runs `src/Cinder.DesignTokens` over
`design-tokens.json` and writes `Theming/Palettes/*.xaml` and `Theming/Metrics.xaml`; the build embeds the
JSON as `Cinder.DesignTokens.json`. `ThemeService` swaps the palette dictionary at runtime (default
Forge, light counterpart Ignition; set `CINDER_THEME` to start in another). `Typography.xaml` is
hand-written because its font families are pack URIs; fonts are in `third_party/fonts` (Google Sans Flex
for the UI, JetBrains Mono for code). How a palette is derived from its seven seed colours, and the
contrast checks, are in [theme.md](theme.md#4-palettes).

Left out of FireStudio's theming, to add when a feature needs them: the data grid, SQL editor, query
builder and object-icon styles, AvalonDock docking, the custom-theme editor, Windows light/dark
following, and the Preferences-driven appearance settings.

## Testing

- `Theming/DesignTokensTests`: the committed palettes are what the JSON generates; every `AppTheme` has a
  JSON entry and a palette file.
- `Theming/PaletteContrastTests`: every palette meets the WCAG AA rules in `ContrastRules`.
- `Theming/ThemeRulesTests`: no colour, font or spacing literals in views; only existing resource keys.
- `Theming/ThemeServiceTests`, `CoreInteropTests` (the Rust DLL loads and reports the expected version),
  and `Snapshots/ScreenSnapshots` (see [snapshots.md](snapshots.md)).
