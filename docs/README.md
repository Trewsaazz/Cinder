# Cinder docs

Every project document lives in this folder. Read this page first, then only what the task needs.
Rules for AI agents are in [AGENTS.md](../AGENTS.md); build and test commands are in the
[README](../README.md).

## The code graph

A local knowledge graph of the repo lives in `graphify-out/` (`graph.json`, `GRAPH_REPORT.md`).
**Use it whenever you can, before searching or reading raw files.** It answers "where is X" in one call
instead of a dozen greps. It is gitignored, so it may be missing on a fresh clone: install graphify with
`./eng/setup-graphify.ps1`, then build the graph with `/graphify .`. There is little code yet, so the
graph is small for now. It covers C#, XAML and Rust.

| Need | Command |
| ---- | ------- |
| Where a type, method or function is defined | `graphify def NAME` |
| The symbols in a file, with line numbers | `graphify outline FILE` |
| A node and what it connects to | `graphify explain NAME` (if ambiguous, use the `FILE::Symbol()` form it suggests) |
| The code around an idea | `graphify query "<question>"` |
| The architectural hubs | `graphify god-nodes`, or read `graphify-out/GRAPH_REPORT.md` |

- The graph records extracted and inferred relationships. Treat `callers`, `callees`, `tests`,
  `importers` and `path` as symbol-index results and confirm them with `rg` and source inspection.
- The graph is a snapshot from when it was built. Confirm against the source before editing.
- After substantial changes, refresh it with `/graphify . --update`.
- Never commit `graphify-out/`.

## Which doc answers what

| Doc | Read it when you need |
| --- | --------------------- |
| [architecture.md](architecture.md) | How the layers are meant to fit together, and what is decided and what is not |
| [project-layout.md](project-layout.md) | Where a folder or file lives and what it holds |
| [adding-a-feature.md](adding-a-feature.md) | The step-by-step recipe for a new feature, layer by layer |
| [theme.md](theme.md) | The design specification inherited from FireStudio: themes, palette rules, type, shape, icons, components, motion |
| [theme-collection.md](theme-collection.md) | The draft behind the fifteen collection themes (implemented; `design-tokens.json` holds the real values) |
| [theme-collection-accessible.md](theme-collection-accessible.md) | The ten accessible themes (implemented; `design-tokens.json` holds the real values) |
| [snapshots.md](snapshots.md) | How to render screens to PNG to review the design, and how to add a screen |
| [roadmap.md](roadmap.md) | What is done, what is next, and the order of work |
| [product-scope.md](product-scope.md) | Approved version 1 capabilities and limits |
| [branding.md](branding.md) | Logo, brand colours and preliminary name screening |
| [release-notes.md](release-notes.md) | Initial release candidate features |
| [release-packaging.md](release-packaging.md) | Installer, MSIX, licensing and release prerequisites |
| [performance.md](performance.md) | Phase 1 performance targets, 10 GiB benchmark results and how to repeat the run |
| [known-bugs.md](known-bugs.md) | Runtime bugs found while testing. Code comments cite them as "known-bugs #N" |

Plans for substantial features go in `plans/<feature>.md` and are deleted once merged (see AGENTS.md).

## Quick jumps

| Question | Section |
| -------- | ------- |
| How are palettes derived and checked? | [theme.md#4-palettes](theme.md#4-palettes) |
| Which fonts and sizes does the UI use? | [theme.md#5-typography](theme.md#5-typography) |
| How does motion work? | [theme.md#12-motion](theme.md#12-motion) |
| What should I work on next? | [roadmap.md](roadmap.md) |

## Other notes in the repo

- `third_party/*/README.md`: where each vendored asset (fonts, Lucide icons) comes from, its licence,
  and how to update it.

## Docs deliberately not copied from FireStudio yet

FireStudio-only plans and roadmaps remain specific to that product.
