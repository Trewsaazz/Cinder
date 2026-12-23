# Cinder 0.1.0 release notes

This is the initial release candidate implementing the approved version 1 scope. The local
application is built for Windows x64 on .NET 10 with its native Rust engine.

- Open and navigate very large local logs, including a previously measured 10 GiB case.
- Search and filter incrementally; highlight levels and custom rules, add bookmarks and notes.
- Navigate by timestamp, follow growing logs, recover from rotation and truncation.
- Use multiple tabs and split panes, inspect gzip and ZIP archives, merge by timestamp.
- Inspect complete JSON objects as selectable columns, export filtered results or source
  ranges, save filter presets and file sessions, or copy a bounded excerpt.
- Choose any of the 29 palettes or create a custom theme. Set density, interface/code fonts,
  log font size, ligatures and English or Spanish.
- Licensed distribution builds verify signed, machine- and product-bound Cinder leases.

Build the installer and unsigned MSIX using `eng/package-release.ps1`. See
[release packaging](release-packaging.md) for identity and deployment requirements.
