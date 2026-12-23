# Roadmap

## Where things stand

Phases 1 through 5 are implemented. Cinder opens local log files read-only, remembers recent files,
detects and overrides UTF-8, UTF-16 and Windows-1252 text and builds a line index in the background
with progress and cancellation. The virtual view supports line numbers, scrolling, long-line portions
and jumping to an indexed line. A 10 GiB benchmark met all four agreed performance targets. Phase 2
adds case-sensitive, whole-word and regex Find, incremental cancellable results and match highlighting.
Phase 3 provides include/exclude filters, labeled log levels, user highlight rules, persistent
bookmarks and notes, timestamp navigation and a timeline. Phase 4 follows growing logs and recovers
from rotation and truncation. Phase 5 supports multiple file tabs, resizable split view, gzip and ZIP archives,
and disk-backed timestamp merging.

The approved version 1 scope is implemented, including the additional structured log, export,
saved filter/session and excerpt features. Release publication and identity verification are
pending as documented below.

## Done

- [x] Repository set up with FireStudio's agent infrastructure (AGENTS.md, docs index, graphify config)
- [x] Design tokens, palette generator, fonts and icons copied from FireStudio and regenerating cleanly

## Phase 0: decisions and scaffolding

- [x] Approved [product scope](product-scope.md) for version 1, including the measured performance targets.
- [x] Stack decision recorded in [architecture.md](architecture.md): Rust core, C API, WPF on .NET 10
- [x] Solution, app, Rust core and test projects; `dotnet build Cinder.slnx`, `eng/run-tests.ps1`
      (`cargo test` and the app tests pass; the build runs `cargo build` first)
- [x] CI workflow: [passed on the initial scaffold](https://github.com/Trewsaazz/Cinder/actions/runs/50633065970)
      (commit `de8a6de`, 2026-12-20). Debug and Release both built, checked generated palettes and
      passed the Rust and app test suites. Release uploaded the app artifact. Snapshot tests are run separately.
- [x] Theming code copied from FireStudio, so the generated palettes are used by the app (data grid,
      SQL editor and docking remain outside Cinder)
- [x] Screen snapshot tooling: `eng/snapshots.ps1`, `Snapshot` harness, [snapshots.md](snapshots.md),
      with welcome, open log, indexing, long-line, search, filter, annotation, timeline and follow
      states of the main window
- [x] Original Cinder logo, orange/charcoal brand, application icon and Store art.
- [ ] Formal name/trademark clearance. Preliminary screening is recorded in [branding.md](branding.md).

## Phase 1: open and read a big file

- [x] Open a file by dialog, drag and drop or command line; recent files list
- [x] Memory-mapped access and a background line index; the first screen shows before indexing ends,
      with progress and Cancel
- [x] Virtual line list with smooth scrolling, line numbers, jump to line, scroll bar that is accurate
      once indexed
- [x] Encodings (UTF-8, UTF-16, Windows-1252) and line endings (LF, CRLF), detected and overridable
- [x] Files over 4 GB, and lines longer than the screen (horizontal scroll and bounded long-line portions)
- [x] Performance targets written down and measured on a 10 GiB file (see [performance.md](performance.md))

## Phase 2: search

- [x] Find with match case, whole word and regular expression; next and previous. Regexes match
      within individual lines and report an error for a source line over 32 MiB.
- [x] Search results list that fills while the search runs, cancellable, click to jump
- [x] Match highlighting in the view (`Brush.Editor.SearchMatch`)

## Phase 3: filters and highlighting

- [x] Filter to lines that include or exclude text or a pattern, with the original line numbers kept
- [x] Log level detection and colouring, never by colour alone
- [x] Custom highlight rules; bookmarks and notes on lines
- [x] Timestamp detection, jump to time, and a timeline of lines per interval

## Phase 4: live logs

- [x] Follow the end of a growing file (tail), with pause and resume
- [x] Survive rotation and truncation

## Phase 5: more than one file

- [x] Tabs for several files; split view with active-pane commands, independent state and multi-file opening
- [x] Open `.gz` and `.zip` logs as cancellable, validated read-only snapshots, with ZIP member selection
- [x] Merge several files by timestamp, including unordered events and compressed sources, with source labels

## Phase 6: ship it

- [x] Theme preferences with all 29 FireStudio palettes, Windows following, a custom theme maker,
      live preview, contrast checks and saved selections
- [x] Density, interface and log fonts/size, ligature preferences, and complete Spanish resources.
- [x] Cinder-specific signed trials, activation, offline leases, startup and periodic licensing
      enforcement, account and license request flow. Production backend deployment is pending.
- [x] Self-contained Windows x64 installer and unsigned Microsoft Store package built with local
      validation identity, logo and Store art. See [release packaging](release-packaging.md).
- [x] Bilingual EASystems catalog implementation and [release notes](release-notes.md).
- [ ] Deploy licensing backend, confirm registered Partner Center identity, sign and publish
      installers, verify clean-machine installation and Store listing.

## Additional approved version 1 features

- [x] Structured JSON lines as selectable columns with bounded parsing and original text.
- [x] Cancellable export of completed filtered results or original line ranges, in UTF-8.
- [x] Portable saved filters and file/archive sessions with pane assignments, format and position.
- [x] Copy a bounded shareable excerpt with source path and inclusive original line range.
