# Roadmap

## Where things stand

Scaffold only. The Rust core, the WPF shell with FireStudio's theming, the tests and the snapshot tooling build
and pass; the app opens an empty themed window. There is no file-reading code yet.

**The feature phases below are a draft, not agreed.** I wrote them from what a viewer for very large
log files needs. Cut, reorder or add before building. Tick an item only when its acceptance criteria
are met (AGENTS.md).

## Done

- [x] Repository set up with FireStudio's agent infrastructure (AGENTS.md, docs index, graphify config)
- [x] Design tokens, palette generator, fonts and icons copied from FireStudio and regenerating cleanly

## Phase 0: decisions and scaffolding

- [ ] Product spec: what version 1 opens and does, and what it leaves out
- [x] Stack decision recorded in [architecture.md](architecture.md): Rust core, C API, WPF on .NET 10
- [x] Solution, app, Rust core and test projects; `dotnet build Cinder.slnx`, `eng/run-tests.ps1`
      (`cargo test` and the app tests pass; the build runs `cargo build` first)
- [ ] CI workflow: written in `.github/workflows/build.yml`, **never run**, so not ticked
- [x] Theming code copied from FireStudio, so the generated palettes are used by the app (data grid,
      SQL editor, docking and the custom-theme editor left out on purpose)
- [x] Screen snapshot tooling: `eng/snapshots.ps1`, `Snapshot` harness, [snapshots.md](snapshots.md),
      one screen (the empty main window)
- [ ] Logo, brand colour and trademark check (the window has no icon yet)

## Phase 1: open and read a big file

- [ ] Open a file by dialog, drag and drop or command line; recent files list
- [ ] Memory-mapped access and a background line index; the first screen shows before indexing ends,
      with progress and Cancel
- [ ] Virtual line list with smooth scrolling, line numbers, jump to line, scroll bar that is accurate
      once indexed
- [ ] Encodings (UTF-8, UTF-16, Windows-1252) and line endings (LF, CRLF), detected and overridable
- [ ] Files over 4 GB, and lines longer than the screen (horizontal scroll or wrap)
- [ ] Performance targets written down and measured, for example time to first screen and memory use on a
      10 GB file

## Phase 2: search

- [ ] Find with match case, whole word and regular expression; next and previous
- [ ] Search results list that fills while the search runs, cancellable, click to jump
- [ ] Match highlighting in the view (`Brush.Editor.SearchMatch`)

## Phase 3: filters and highlighting

- [ ] Filter to lines that include or exclude text or a pattern, with the original line numbers kept
- [ ] Log level detection and colouring, never by colour alone
- [ ] Custom highlight rules; bookmarks and notes on lines
- [ ] Timestamp detection, jump to time, and a timeline of lines per interval

## Phase 4: live logs

- [ ] Follow the end of a growing file (tail), with pause and resume
- [ ] Survive rotation and truncation

## Phase 5: more than one file

- [ ] Tabs for several files; split view
- [ ] Open `.gz` and `.zip` logs
- [ ] Merge several files by timestamp

## Phase 6: ship it

- [ ] Preferences (theme, density, fonts, ligatures), English and Spanish
- [ ] Licensing and account flow, as FireStudio's
- [ ] Installer and Microsoft Store package, logo and store art
- [ ] Listing on the EASystems website, release notes

## Later, not scheduled

- Structured logs (JSON lines) shown as columns
- Export the filtered view or a selection
- Saved filters and sessions
- Copy as a shareable excerpt
