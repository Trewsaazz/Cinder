# Project layout

What exists today. Add a row in the same change that adds a folder.

| Path | Holds |
| ---- | ----- |
| `AGENTS.md`, `README.md` | Rules for AI agents; build and run commands |
| `Cinder.slnx` | The solution: the app, the token tool, the palette library and the app tests (the Rust crate is built by the app project through cargo) |
| `Cargo.toml`, `Cargo.lock` | The Cargo workspace at the repo root; `target/` (gitignored) holds its output |
| `Directory.Build.props` | Shared MSBuild settings: output goes to `bin/<Configuration>/` |
| `global.json` | Pins the .NET SDK |
| `docs/` | Every project document, indexed in [README.md](README.md); `plans/` for feature plans |
| `eng/` | Scripts: `run-tests.ps1`, `snapshots.ps1`, `benchmark-logs.ps1`, `generate-tokens.ps1`, `generate-icons.ps1`, `generate-fonts.ps1`, `setup-graphify.ps1`; `graphify/requirements.txt` pins graphify |
| `.github/workflows/build.yml` | CI build and tests in Debug and Release, generated-palette check, and Release app artifact (see [roadmap.md](roadmap.md)) |
| `src/Cinder.Core/` | The Rust log engine, built as `cinder_core.dll`. `src/lib.rs` holds the C API, `src/file_session.rs` owns read-only file access and live snapshot refresh, `src/text_format.rs` handles encoding and delimiter detection, `src/line_index.rs` builds the sparse index, and `src/search.rs` and `src/search_text.rs` implement streaming search, filter scanning and encoded offsets, `src/timestamp.rs` scans leading timestamps and byte offsets, and `src/gzip.rs` streams validated gzip members |
| `src/Cinder.App/` | The WPF app: `App`, `MainWindow`, `Resources/Strings.resx` (strings class is generated at build), `Interop/NativeCore.cs` (the P/Invoke layer) |
| `src/Cinder.App/Shell/` | Multi-document ownership, file opening, archive/merge/split commands, tab control, dialogs, recent files, saved session documents and pane templates |
| `src/Cinder.App/Features/LogViewer/` | Async log session, source identity and temporary backing-file ownership, encoding options/decoding, indexing progress and virtual line viewport with vertical and horizontal navigation, level detection, live follow, structured JSON columns, streaming export and excerpt dialog |
| `src/Cinder.App/Features/Archives/` | ZIP member picker and cancellable streaming archive extraction |
| `src/Cinder.App/Features/Merge/` | Bounded timestamp sort runs, event range streaming, merged UTF-8 snapshots |
| `src/Cinder.App/Features/Search/` | Async search session, Find controls, paged results, match navigation and visible text highlights |
| `src/Cinder.App/Features/Filters/` | Filter controls, cancellable scanning, paged original-line mapping and saved filter presets |
| `src/Cinder.App/Features/Annotations/` | Per-file rule and annotation persistence, highlight rules, bookmarks and notes panel |
| `src/Cinder.App/Features/Timeline/` | Bounded timestamp scanning wrapper, adaptive interval counts, timestamp navigation and timeline controls |
| `src/Cinder.App/Features/Preferences/` | Appearance and language preferences, custom theme editor, settings and persistence |
| `src/Cinder.App/Licensing/` | Signed lease validation, machine identity, HTTP client, persisted license service and license dialog |
| `src/Cinder.App/Assets/`, `Resources/Strings*.resx` | Windows application icon, English and Spanish string resources |
| `logos/` | Owner-supplied original Cinder PNG, optimized logo, Microsoft Store logos and promotional art |
| `eng/installer/`, `eng/msix/`, `eng/package-release.ps1` | Installer and MSIX templates and release build tool |
| `src/Cinder.App/Theming/` | Theme service, Windows monitor, swatches, colour wheel, custom palette derivation and control styles. `design-tokens.json` (the source), plus generated `Palettes/`, `Metrics.xaml`, `Icons.xaml`. Generated files are committed |
| `src/Cinder.Palettes/` | Colour maths, palette derivation from seed colours, and the contrast rules |
| `src/Cinder.DesignTokens/` | The command-line tool that reads `design-tokens.json` and writes the XAML |
| `tests/Cinder.App.Tests/` | App tests: theming rules, palette contrast, interop, log-opening, indexing, encodings, long lines, navigation, search, filtering, levels, annotations, timestamp navigation, live following, recovery, tabs, compressed archives, timestamp merging and opt-in benchmark in `Features/LogViewer/`, and `Snapshots/` |
| `tests/Cinder.App.Tests/Features/Preferences/` | Picker, custom editor, settings, localization and Windows theme tests |
| `tests/Cinder.App.Tests/Licensing/` | Signed lease validation, offline trial/activation lifecycle tests |
| `third_party/FireStudio/` | FireStudio source notice and licence copied to build and publish output |
| `artifacts/` | Generated, gitignored: snapshot PNGs, benchmark JSON reports and release packages |
| `third_party/fonts/` | Google Sans Flex and JetBrains Mono, with their licences |
| `third_party/lucide/` | The Lucide icon SVGs and licence |
