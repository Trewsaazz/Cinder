# Adding a feature

Most features need something new from the log engine and a new piece of UI. They are built bottom
up, one layer at a time, each with its own tests. This recipe is adapted from FireStudio's, with a Rust
core and a C API in place of its C++ core and C++/CLI bridge. [architecture.md](architecture.md) says what
exists today.

Not every feature touches every layer. If the data is already available through an existing session
or engine call, start at step 4.

Before adding anything, check it doesn't exist yet: `graphify def NAME` finds a type or member,
`graphify query "..."` finds the code around an idea (see [README.md](README.md#the-code-graph)).

## 1. Core: the log logic (Rust)

- Put the logic in a module under `src/Cinder.Core/src/`, as plain Rust with no FFI types. Return
  `Result` with an error type whose messages a user can read.
- Test it with `cargo test`, against real files from a temporary folder. Never read the user's own logs in
  a test.
- Big files are the product: code that reads a file must stream or memory-map it, never load it whole, and
  must be cancellable. Test it on a file larger than the memory it is allowed to use.

## 2. C API: export it

- Add an `extern "C"` function to `src/Cinder.Core/src/lib.rs` (or a module it re-exports), following the
  rules in [architecture.md](architecture.md#the-c-api): the body runs inside `guard`, strings are UTF-8
  pointer plus length, anything Rust allocates is returned as an opaque handle with a matching
  `cinder_*_free`, and errors are codes.
- Bump `ABI_VERSION` here and `NativeCore.ExpectedAbiVersion` in the app if the change breaks or extends
  the API.
- Add a `cargo test` that calls the exported function the way C# will.

## 3. App: interop and the session interface

- Add the `[LibraryImport]` method to `src/Cinder.App/Interop/NativeCore.cs`. No logic: convert, call,
  convert back; free every handle.
- Wrap it in an app-level session interface with `async` methods, documenting what they throw. Implement
  it with `Task.Run(() => NativeCore.Method(...), cancellationToken)` so it never blocks the UI thread.
- Add it to the fake session used by tests, configurable by tests.
- Test the interop end to end against a real temporary file in `tests/Cinder.App.Tests`.

## 4. App: view model and view

- Create `Features/<Name>/` with `<Name>ViewModel.cs` and `<Name>View.xaml`.
  - A tab in the central area derives from `DocumentViewModel`, a side panel from `ToolViewModel`.
  - Use `[ObservableProperty]` and `[RelayCommand]`; `await` session calls and catch
    `CoreException` to show `ex.Message` inline. Let anything else reach the `ErrorHandler`.
- Register the view in `Shell/PaneTemplates.xaml` with a `DataTemplate` for the view model type.
- Open it from `ShellViewModel` (or register a tool panel in `App.xaml.cs` and `ShellViewModel.Tools`).
- App-wide actions become commands in `CommandRegistry` and are bound by id in XAML:
  `{Binding Commands[my.command]}`.
- Put every string in `Resources/Strings.resx` with a prefix for the area.
- Take every colour, font and size from `Theming/` through `DynamicResource` (`Brush.*`, `Font.*`,
  `FontSize.*`, `Text.*` styles). Missing a colour? Add it to the design tokens by its role, not its
  look (`src/Cinder.App/Theming/design-tokens.json`, then `./eng/generate-tokens.ps1`). Windows use
  `Style="{DynamicResource Window.Base}"`. A theme rules test catches literals.
- Icons: `<theming:Icon Glyph="{DynamicResource Icon.Name}" />`. A new one is a Lucide SVG copied to
  `third_party/lucide/icons` plus `./eng/generate-icons.ps1` (see `third_party/lucide/README.md`).
- Need a dialog or confirmation? Add it to `IDialogService` (and its fake).

## 5. Tests

- View model tests in `tests/Cinder.App.Tests/Features/…` using the fakes.
- For views with code-behind logic, build the view on an STA thread so XAML and binding mistakes
  fail in tests.
- Build with `dotnet build Cinder.slnx` and run the relevant tests for the change. For UI changes,
  run `./eng/snapshots.ps1 -Screen <name>` and inspect the affected screens.

## 6. Finish

- Tick the item in [roadmap.md](roadmap.md), only once its acceptance criteria are met.
- Update [architecture.md](architecture.md) and [project-layout.md](project-layout.md) if the change
  moved responsibilities or files.
- Refresh the code graph (`/graphify . --update`) after substantial changes.
- Work on a branch (`feature/<name>`), one commit per layer or logical step, and merge with approval after
  the build and relevant tests pass.
