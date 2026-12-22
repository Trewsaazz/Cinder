# Notes for AI coding agents

## Status

Cinder (a viewer for very large log files) has its scaffold, a Rust file session with bounded read-only
access and a sparse line index through the C API, and a WPF file-opening workflow with recent files,
background indexing, a virtual line view and navigation, encoding detection and overrides, and
horizontal long-line navigation, multi-file tabs and split view, gzip and ZIP snapshots, timestamp merging, Find with incremental search results and match highlighting,
include/exclude filtering, labeled log levels, custom highlight rules, per-file bookmarks and notes,
timestamp navigation and timeline, live following with pause/resume, rotation/truncation recovery,
and Appearance preferences with 29 themes, a custom theme editor and Windows theme following.
Phase 1 performance targets were measured and met on a 10 GiB log
(see [docs/performance.md](docs/performance.md)). The stack is Rust core + C API + WPF on .NET 10
(decided 2026-12-20, see
[docs/architecture.md](docs/architecture.md)). Do not describe anything as built that is not.

## Start here

1. **Use the code graph first.** When `graphify-out/graph.json` exists, answer "where is X / what is in
   this file / what is around this idea" from the graph before searching or reading raw files:
   - `graphify def NAME`: where a type, method or function is defined.
   - `graphify outline FILE`: a file's symbols with line numbers.
   - `graphify explain NAME`: a node and its connections.
   - `graphify query "<question>" --seed NAME --depth 1`: a focused view around a known symbol.

   Use the full graph as a symbol index. It includes calls and references, including inferred links.
   Confirm callers, call sites, and test coverage with `rg` and the source. Check the commit recorded
   in `graphify-out/GRAPH_REPORT.md` against `HEAD` when freshness matters.

   For architecture reviews, use the smaller `graphify-out/architecture-preview/graph.html` when
   available. To recreate it, group `Cinder.App` by feature or infrastructure folder and treat
   `Cinder.Core` (the Rust crate) and `Cinder.App/Interop` as their own areas. Keep `EXTRACTED` calls, imports, references,
   inheritance, and implementation links between those areas. Draw one line for each pair with at
   least three such links. Tests, docs, and nodes without a source path stay out of this view.

   Missing the full graph? Build it with `/graphify .`.
   After substantial changes, refresh it with `/graphify . --update`. Never commit `graphify-out/`.
   Details: [docs/README.md](docs/README.md#the-code-graph).
2. **Find the right doc in [docs/README.md](docs/README.md).** It is the index of every project
   document, with a table that maps common questions to sections. Every doc lives in `docs/`.
3. Before implementing, read and follow [docs/adding-a-feature.md](docs/adding-a-feature.md),
   [docs/architecture.md](docs/architecture.md) and [docs/project-layout.md](docs/project-layout.md).
   These docs and the relevant feature specifications are the source of truth. Do not invent
   architecture, APIs, conventions or workflows.

## Working style: ponytail

- At the start of a session, activate the `ponytail` skill at its default `full` level and keep it on
  until the user says "stop ponytail" or "normal mode".
- Make the smallest complete change: reuse existing code, finish every caller, test and fixture the
  change touches, and name what was skipped or not checked at the end of the reply.

## Git and collaboration

- USE A BRANCH FOR YOUR IMPLEMENTATION DO NOT COMMIT/PUSH TO MAIN
- Check `git status` and the current branch before modifying anything.
- Always work on a dedicated branch when implementing changes.
- Never commit, push, merge or rewrite Git history without explicit approval.
- Never discard, reset, clean, revert or delete existing work without explicit approval.
- Never add an AI as co-author: no `Co-Authored-By: Claude …` (or any other AI) trailer in commit
  messages, and no AI attribution line in pull request descriptions.

## Understanding the project

Before implementing a feature:

- Read the relevant documentation and design specifications.
- Inspect the existing implementation and tests. Read complete relevant classes and interfaces, not
  just isolated snippets.
- Search for existing methods, properties, commands and types before introducing new ones
  (`graphify def` first).
- Understand the layer boundaries in [docs/architecture.md](docs/architecture.md).
- Reuse established project patterns instead of creating parallel implementations.

## Planning

For substantial features or changes affecting multiple components:

1. Inspect the roadmap and the relevant design specification.
2. Identify affected projects, classes, interfaces, XAML, resources and tests.
3. Identify dependencies, architectural constraints, risks and edge cases.
4. Divide the implementation into small, independently verifiable phases.
5. Define concrete acceptance criteria for every phase.

Save the plan as `docs/plans/<feature>.md` (create the folder if needed), never in the repository root.
Delete it once the feature is merged and its outcome is in architecture.md, project-layout.md and the
roadmap, so finished plans don't pile up.

Do not begin substantial implementation before the plan has been reviewed and approved. Small,
isolated bug fixes do not need a formal plan.

**Only if you are Claude Opus:** in plan mode, make plans more detailed than strictly necessary.
Simpler implementation tasks are often delegated to Sonnet, which benefits from explicit steps,
affected files, dependencies and acceptance criteria.

## Implementation

- Implement one phase at a time, in small, coherent changes instead of rewriting entire subsystems.
- Preserve existing APIs and architecture unless the specification explicitly requires changes.
- Reuse existing infrastructure, commands, interfaces and utilities. No duplicated logic, and no
  duplicate classes, members, properties or commands.
- No placeholder implementations, empty methods or fabricated functionality.
- Do not silently ignore method arguments or configuration options.
- Implement complete functionality, including UI wiring, event handling, error handling and state
  management where applicable.
- Do not modify unrelated functionality to make a feature appear complete.

## Build and verification

After each coherent implementation phase: build the affected project, run the relevant tests, fix
errors before the next phase, and check for regressions.

Before declaring a feature complete: build the complete applicable solution, run the relevant test
suites, verify every acceptance criterion, and inspect the final Git diff.

Pay particular attention to:

- C# async, cancellation, threading and resource disposal.
- The Rust/.NET boundary: no panic across `extern "C"`, Rust frees what Rust allocates, strings as UTF-8
  pointer plus length, and `ABI_VERSION` bumped with every API change (docs/architecture.md, "The C API").
- WPF XAML, bindings, commands, resources and event wiring.
- Very large files: stream or memory-map, never load whole; every long operation is cancellable and reports progress.
- File encodings, line endings, a file that grows, rotates or is truncated while open, and error handling.
- Correct reporting of progress, results and execution timings.

Build everything with `dotnet build Cinder.slnx`: the app project runs `cargo build` first, so the Rust DLL
is always current. Run only the tests relevant to the change unless the user asks for the full suite.
Use filtered `cargo test` or the built app test executable with `--filter-class` as applicable. Look at UI
changes with `./eng/snapshots.ps1` (see [docs/snapshots.md](docs/snapshots.md)). Rust needs the MSVC
linker (Visual Studio Build Tools).

Never claim that something compiled or passed tests unless you actually ran the relevant command. If a
required compiler, dependency or environment is missing, report the limitation explicitly.

## Testing

- Add or update tests for new functionality: normal operation, error conditions and edge cases.
- Use temporary files for tests. Never open, modify or delete the user's own logs in a test.
- Do not weaken, remove or bypass existing tests merely to obtain a passing result.
- Report tests that could not be executed.

## Documentation

- Every project document lives in `docs/` and is listed in [docs/README.md](docs/README.md). Do not
  add Markdown files to the repository root; add a new doc to `docs/` and to that index.
- After implementing a feature, review `docs/architecture.md` and `docs/project-layout.md` and update
  both whenever responsibilities or structure changed.
- Update the roadmap only when the corresponding acceptance criteria have actually been met.
- Keep documentation consistent with the code. Never document planned or incomplete functionality as
  implemented.

## Final report

At the end of an implementation, report:

1. What was implemented.
2. Which files and projects were changed.
3. Build results, including the commands executed.
4. Test results.
5. Acceptance criteria that were met or not met.
6. Remaining limitations and anything requiring manual verification.

Be precise. Never exaggerate completion.
