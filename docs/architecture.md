# Architecture

**Status:** Cinder opens read-only local files in tabs, with a resizable split view for two logs.
The shell supports multiple paths through the file dialog, drag and drop and command-line opening,
as well as recent files. Gzip and ZIP open as static, searchable snapshots, and separate files can be
merged by timestamp into a new tab. Background indexing reports progress and can be
cancelled. A virtual line view displays indexed lines with line numbers, scrolling and jump to line.
UTF-8, UTF-16 LE/BE, Windows-1252 and LF/CRLF are detected and can be overridden per open session.
The viewer horizontally scrolls long lines and retrieves bounded portions of exceptionally long
lines. Large-file navigation and all four Phase 1 performance targets were verified on a 10 GiB log.
Phase 2 provides Find, incremental cancellable search results, next/previous navigation and in-view
match highlighting. Phase 3 includes include/exclude text or regex filters, labeled log levels,
custom highlight rules, per-file bookmarks and notes, timestamp jumps and a timeline. Phase 4
provides live following with pause/resume and recovery from rotation and truncation.
Version 1 adds appearance and Spanish preferences, signed licensing, structured JSON columns,
streaming export, bounded excerpts and portable filter/session files.

## Decided

- **Product:** Cinder opens very large log files fast and lets you search, filter and follow them live.
  The aim is that a multi-GB file opens instantly and stays responsive.
- **Platform:** Windows 10 and 11, x64.
- **Stack (decided 2026-12-20):** a Rust core, a C API between them, a WPF UI on .NET 10. Rust was
  chosen over C++20 for the `regex`, `memchr` and `aho-corasick` crates (ripgrep's search engine, with
  linear-time regex), memory safety while parsing untrusted files, and a plain P/Invoke boundary instead
  of C++/CLI. Initial Phase 1 performance measurements are in [performance.md](performance.md).
- **Look:** FireStudio's design system, generated from `src/Cinder.App/Theming/design-tokens.json`
  (see [theme.md](theme.md)).

## Layers

1. **Core** (`src/Cinder.Core`, Rust, a Cargo workspace member at the repo root). Built as a `cdylib`
   (`cinder_core.dll`) and an `rlib` so `cargo test` works. File access, line indexing, search and
   tailing live here. `FileSession` owns a read-only file and its observed snapshot length, and provides bounded
   byte reads. `TextFormat` detects BOMs, BOM-less UTF-16 zero-byte patterns, valid UTF-8 prefixes and
   Windows-1252 fallback in a 64 KiB sample. Ambiguous BOM-less files may need an override. `LineIndex`
   scans one bounded chunk at a time and stores sparse byte-offset checkpoints. Automatic line-ending
   handling accepts LF and CRLF, while a manual mode uses only its selected delimiter.
   On Windows, the core maps short-lived read-only windows when the original file can be reopened
   with write/delete sharing denied, and uses bounded reads when it cannot. Reads stay within the
   observed length even when a writer appends; bounded head/tail samples validate the original
   snapshot on observed growth. Refresh updates the length and extends the sparse index, retracting
   a provisional final line and rewinding an incomplete UTF-16 code unit when needed. Refresh
   compares the open handle identity to the current path (Windows volume serial and file index),
   length, modification time and bounded samples. It reports missing, unchanged, appended or
   replaced content. An in-place rewrite that preserves metadata and all sampled bytes may go
   undetected. No UI concepts.
   `SearchCursor` scans the same file snapshot sequentially in bounded chunks, independently of
   the index. `search_text` decodes source windows and maps UTF-8 regex match positions back to
   original byte offsets. Literal search uses overlaps to inspect lines of arbitrary length;
   regex search uses Rust's line-oriented regex engine with a 32 MiB source-line limit. It reports
   an error at longer regex lines and preserves prior matches. Ordered match positions are stored
   in a temporary Rust-owned result file and paged by ordinal or visible line range. Filter modes
   reuse the same scanner and result store, recording one result per completed included line
   (32 bytes per record). A lower-bound lookup maps original line numbers to result ordinals.
   `TimestampCursor` scans 256 KiB chunks and a 1 KiB source prefix per line, returning bounded
   pages of original line numbers, source byte offsets and UTC microseconds. It recognizes ISO-style leading
   timestamps with optional fractions and Z/numeric offsets. Zone-free timestamps are UTC.
   Search and timestamp cursors are bound to their original snapshot length. `GzipReader` uses
   flate2 to stream and validate concatenated gzip members with a bounded output buffer.
   Each step stops at a member boundary, including empty members, for cancellation.
2. **Interop** (`src/Cinder.App/Interop/NativeCore.cs`). One `[LibraryImport]` method per export. No
   logic: convert, call, convert back.
3. **App** (`src/Cinder.App`, WPF on .NET 10). `ShellViewModel` owns the document collection, two pane assignments, active document and
   file-opening commands. Each tab owns its session and independent viewer state. Opening an
   already open path selects its tab. New tabs can index concurrently, and closing a tab disposes
   its session and cancels its operations. Split view assigns two different documents to panes;
   the focused or selected tab receives Find and Close. The recent-file sidebar hides on entering
   split view and is available from the File menu. Narrow viewers wrap their controls and dock
   the tools below the log. The view tracks horizontal scroll position per document.
   `LogSource` owns the original path, optional archive member, backing file and display identity.
   Temporary sources are reference counted across documents, format replacements and the native
   session safe handle, including in-flight reads. Window
   shutdown cancels and waits for pending preparations so partial snapshots can be released.
   `Features/Archives` lists ZIP regular-file members and prompts for selection if several exist.
   The ZIP reader verifies the uncompressed length and CRC32 with System.IO.Hashing. Encrypted
   entries are rejected. Entry paths are display strings and never used as extraction filenames.
   Gzip uses the native decoder for strict checksum and truncation checks. Both formats stream
   256 KiB output buffers to unique temporary files, then use an ordinary Rust session. Recent
   files remember the original archive. ZIP annotation keys include the exact member name and
   duplicate occurrence. Archive snapshots can be reinterpreted with format overrides and have
   live following disabled.
   `Features/Merge` opens independent snapshot sessions for two or more selected files, including
   one selected member per ZIP archive. The native timestamp cursor supplies event byte offsets.
   Timestamped lines and their following continuation lines form events. Undated prefixes and
   wholly undated sources are placed in a marked section at the end. Events sort by UTC timestamp,
   input order and original byte offset, with batches of up to 65,536 fixed-size references
   written to temporary runs. External merging opens at most 32 sort runs at once. An eight-page,
   256 KiB read-ahead cache and incremental source decoding stream the original text to UTF-8.
   Source labels identify the input and original header line, with full paths in the merged
   tab and path tooltips. CRLF delimiters become LF. An unterminated event gets a separator.
   The resulting ordinary log tab supports search, filters, timeline and navigation. Its format
   is fixed to UTF-8, annotations are session-local and live following is disabled. Preparing,
   scanning, sorting and writing report progress and can be cancelled. Merges require temporary
   disk space for the output and sorting runs, plus decompressed inputs where applicable.
   Snapshot file validation has the same sampled-byte limitation as ordinary source sessions.
   `Features/LogViewer` wraps the native session and owns the virtual line
   viewport. It fetches bounded pages asynchronously, reuses overlapping rows and cancels outdated
   page requests. The scrollbar reflects the indexed line count; the view model uses 64-bit offsets.
   The session decodes raw source bytes in the detected or selected encoding; applying a format
   override reopens and reindexes the file without modifying it. Line reads report the full byte
   length and an aligned, bounded slice. The virtual view uses horizontal scrolling inside each
   loaded portion and a byte-position scrollbar for lines exceeding the slice budget.
   `Features/Search` owns query options, progress, result paging and selected-match navigation.
   The viewer resumes indexing when needed to navigate to a matching line, loads the appropriate
   long-line portion and highlights the intersecting ranges in visible rows. Closing or changing
   a search releases its temporary result store and clears marks; cancelling retains partial results.
   `Features/Filters` runs a separate cancellable search cursor in include or exclude mode. The virtual
   viewport displays only filtered lines already indexed, pages by filtered ordinal and keeps the
   original line numbers. Clearing restores the full viewport; navigation outside the available
   filtered results reports an inline message.
   `LogLevelDetector` recognises conventional delimited level tokens in the first 256 decoded
   characters, with labels and semantic theme colours; noninitial slices read a bounded prefix.
   `Features/Annotations` manages up to 32 ordered highlight rules and original-line bookmarks and
   notes. The first matching rule colours the displayed decoded portion using a theme foreground.
   Regex rules use the .NET nonbacktracking engine with a timeout. Search spans retain their own
   highlights. Rules and annotations persist as per-file JSON under local app data using a hash of
   the canonical case-insensitive path. Annotations are tied to original line numbers; relocation
   after file changes is not implemented.
   `Features/Timeline` incrementally aggregates timestamps into at most 120 minute-based aligned
   intervals, widening the interval as the range grows. It navigates to the first original line in
   a clicked interval, or streams a separate cancellable scan to find the nearest timestamp to an
   entered time, including unordered logs.
   The log viewer follow loop polls about every 500 ms, extends indexing on append and moves to
   the latest indexed viewport. Pause and explicit navigation stop polling and auto-scroll. Following
   uses the full viewport, clears snapshot search/filter/timeline results on start, and invalidates
   obsolete results on append.
   `ShellViewModel` retries a missing or temporarily unavailable replacement while following, and
   replaces the originating tab when a rotation or truncation invalidates its index. Format
   overrides and rotation operations are associated with their originating document and cannot
   replace a different or closed tab. The current format overrides and path-based annotations
   are retained. A warning identifies that the stored
   original line numbers may now refer to different content.
   `RecentFilesStore` persists successful opens under local app data. Async session methods run
   bounded native operations off the UI thread, and the managed safe handle releases the Rust session.

Tests: `cargo test` for the core, `tests/Cinder.App.Tests` (xUnit v3) for the app.

## The C API

Rules for every export (also in the header comment of `src/Cinder.Core/src/lib.rs`):

- **No panic crosses `extern "C"`.** Since Rust 1.81 that aborts the whole process. Every export runs its
  body through `guard`, which returns a fallback value (an error code) on panic.
- **Rust owns what Rust allocates.** The app holds opaque handles and passes them back to the matching
  `cinder_*_free` function. The app never frees Rust memory, and Rust never frees .NET memory.
- **Strings are UTF-8 pointer plus length**, never NUL-terminated.
- **Versioning:** `ABI_VERSION` in `lib.rs` and `NativeCore.ExpectedAbiVersion` change together on any
  change the app must know about. `App.OnStartup` refuses to start on a mismatch. Version 10 supports
  session open/free with format selection and metadata, bounded reads, incremental indexing, indexed
  line slices, and search handles with incremental steps, progress, result pages, visible match
  ranges and cancellation. The app passes the originating file session to each search step and
  releases the search handle when its results are obsolete. Include/exclude flags and the line
  lower-bound export support filtered line paging and original-line lookup. Timestamp cursor
  exports return bounded records with original byte offsets and progress. The session refresh
  export returns a change kind and the current snapshot length. Gzip open/read/free exports
  manage an opaque decompressor and return a written byte count and completion flag.
- **Errors** are returned as codes. `cinder_last_error` copies the UTF-8 error message into a caller-owned
  buffer on the same thread, before the next operation. `NativeCore` turns a failed status into
  `CoreException` on the managed side.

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

File > Preferences (`Ctrl+,`) opens the Appearance picker. `Features/Preferences` groups 29
built-in swatches and owns the custom theme editor. `SettingsStore` atomically saves the last
built-in, one custom theme and the active mode to `%LOCALAPPDATA%\Cinder\settings.json`.
The app applies saved preferences at startup, then any valid `CINDER_THEME` override without saving
it. Density, UI/code fonts, code size and ligature preferences update the dynamic resource dictionaries
and viewport line height. The saved English or Spanish language is applied on startup.
While Windows following is enabled, `WindowsThemeMonitor` dispatches app-mode changes to the UI
thread and selects Forge or Ignition. Turning it off restores the previous choice.

`CustomThemeColors` uses the embedded tokens and the shared palette library to keep a starter's
hand-tuned overrides until a seed edit affects them. Local samples use a scoped resource dictionary.
The app accepts a draft only after colour parsing and contrast checks pass. Closing the editor
restores the original palette unless Apply saved the new one. The FireStudio controls and editor
are adapted under the [included FireStudio notice and licence](../third_party/FireStudio/LICENSE).

## Structured logs, export and saved sessions

StructuredRows parses complete visible line slices with System.Text.Json, discovering up to
64 top-level fields from sampled rows. The original source text remains available, including
malformed and incomplete rows. The virtual viewer projects only its bounded page.

LogTransfer reads existing raw or filtered result pages and streams one original line at a
time, including successive character-aligned slices for long lines. Export writes UTF-8 with
LF separators to a sibling temporary file and moves it into the chosen destination after
completion; cancellation preserves an existing destination. Shareable excerpts carry the
source path and inclusive original line range and are bounded to one million characters.
Cinder guards open source paths against output writes.

SessionFile serializes a versioned, size-limited JSON envelope for filter presets and
sessions. ShellViewModel captures ordinary and archive tabs with exact ZIP member identity,
format, navigation, filter, structured fields and split assignments. Restore reuses the
existing open/index/filter workflow, reports unavailable paths and supports cancellation.
Merged snapshots remain session-local.

## Licensing

The licensed release build uses ServerLicenseService and HttpLicenseApi to start a per-product,
14-day trial or activate a key. The server signs Ed25519 leases including product, machine,
tier, issue and expiry times. LeaseVerifier checks the signature, product, machine and dates;
paid leases last at most 30 days. The local license JSON in LocalAppData stores the signed
leases and activation key for renewal. The service checks in at startup and once per hour;
the local standing is checked every minute. LicenseWindow gates access when required
and offers activation, retry and the EASystems Cinder product/account link. Ordinary
development builds run without enforcement. See [release packaging](release-packaging.md).

## Testing

- `Theming/DesignTokensTests`: the committed palettes are what the JSON generates; every `AppTheme` has a
  JSON entry and a palette file.
- `Theming/PaletteContrastTests`: every palette meets the WCAG AA rules in `ContrastRules`.
- `Theming/ThemeRulesTests`: no colour, font or spacing literals in views; only existing resource keys.
- `Theming/ThemeServiceTests`, `CoreInteropTests` (the Rust DLL loads and reports the expected version),
  and `Snapshots/ScreenSnapshots` (see [snapshots.md](snapshots.md)).
- `Features/Preferences` tests cover starter fidelity, Windows mode, settings failures, theme switching
  with an open log, picker and editor interaction, live preview rollback and persisted overrides.
- Log viewer tests cover opening, recent files, indexing/cancellation, virtual page navigation and
  the WPF entry points. Multi-file tests cover concurrent indexing, tab selection, split resize and
  focus, independent scroll and search, closing, format replacement, late cancellation and inactive
  log recovery. Interop tests use temporary logs to verify native reads and the line index.
  Archive and merge tests cover gzip concatenation and truncation, ZIP CRC and member selection,
  temporary ownership, mixed encodings, stable timestamp ordering, continuation lines, undated
  content, multiple sort runs, cancellation and shutdown. Larger regression inputs exercise an
  8 MiB decompressed line and a reverse-ordered merge exceeding the production sort batch size.
- Encoding and long-line tests cover automatic and manual formats, character-aligned slices, and
  horizontal navigation. The opt-in 10 GiB benchmark verifies offsets beyond 4 GiB and records
  throughput, memory use and navigation timings (see [performance.md](performance.md)).
- Search tests cover case, word boundaries, regex including zero-length matches and invalid syntax,
  byte offsets for multiple encodings, literal window boundaries, the explicit regex-line limit,
  incremental/cancelled results and paging, match navigation, stale-query handling and highlights.

- Filter, level and annotation tests cover include/exclude modes, original-number navigation,
  partial results, encoded long-line levels, custom rules, and persistence. Main window snapshots
  include filter and annotation states.

- Timestamp and live tests cover ordered/unordered timestamps, encoded scanning, bounded pages,
  bucket widening, navigation and cancellation; append with partial lines, split UTF-16/CRLF,
  pause/resume, rotation, missing paths, truncation/regrowth and retry after a transient open error.
