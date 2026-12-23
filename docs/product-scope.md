# Version 1 product scope

The owner approved the complete roadmap including the four additional log-analysis features.
Cinder targets Windows 10 and 11 x64 and opens local log/text files and gzip and ZIP
archives as read-only sources. The Rust engine streams reads, builds a sparse line index
and searches incrementally. The WPF interface virtualizes the viewport.

- UTF-8, UTF-16 LE/BE, Windows-1252 and LF/CRLF with detection and overrides.
- Tabs, resizable split view, timestamp merging and live follow with rotation recovery.
- Literal and regex Find, include/exclude filters, levels, highlights, bookmarks, notes,
  timestamp jumps and a timeline.
- JSON columns from the visible sample, with raw log text always available; complete
  8 KiB slices are parsed as JSON objects and larger or malformed rows remain raw.
- Streaming UTF-8 exports of original line ranges or all completed filtered results,
  an explicit bounded shareable excerpt, and portable saved filters and sessions.
- All 29 built-in palettes, custom themes, appearance preferences, English and Spanish UI.
- Fourteen-day trial with noncommercial or commercial licenses requested from EASystems.

The first release focuses on local inspection. Remote log ingestion, editing source files,
centralized log storage and other platforms are outside the approved scope. Merged snapshots are
temporary, and session files save ordinary and archive tabs. Store identity, publication and
production licensing deployment remain release tasks. See [release notes](release-notes.md).
