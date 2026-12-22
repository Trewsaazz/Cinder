# Cinder

A fast Windows viewer for very large log files. Cinder opens read-only local log files in tabs, indexes their
lines in the background and displays virtual line views with scrolling and jump to line. Split view
shows two logs side by side. Open gzip or ZIP logs as searchable snapshots and use File > Merge logs
by timestamp to combine multiple sources into one chronological view. It supports
UTF-8, UTF-16 and Windows-1252, has been benchmarked on a 10 GiB file, and supports literal and
regular expression search with incremental results and match highlighting.
Open **File > Preferences** (`Ctrl+,`) to pick one of 29 FireStudio themes, follow Windows
light or dark mode, or create a custom theme with live preview.
See [docs/README.md](docs/README.md) for the docs and
[docs/roadmap.md](docs/roadmap.md) for what is next.

Rust core (`src/Cinder.Core`) behind a C API, WPF on .NET 10 for the UI, FireStudio's design system.

## Building

Needs the .NET 10 SDK, Rust (stable, `x86_64-pc-windows-msvc`) and Visual Studio Build Tools with the C++
workload (Rust's linker).

```powershell
dotnet build Cinder.slnx                 # builds the Rust core, the app and the tests
./eng/run-tests.ps1                      # cargo test + the app tests
./eng/snapshots.ps1                      # renders screens to artifacts/snapshots/<Theme>/*.png
./eng/benchmark-logs.ps1                 # opt-in 10 GiB Release benchmark
./eng/generate-tokens.ps1                # regenerates the palettes (-Check only lists files that differ)
dotnet run --project src/Cinder.App      # starts the app (CINDER_THEME=Ignition picks a theme)
dotnet run --project src/Cinder.App -- "C:\Logs\sample.log"   # opens a log by path
```
