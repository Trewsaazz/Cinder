# Screen snapshots

Snapshots render real Cinder screens to PNG files, so a person or an AI agent can look at a screen without
starting the app and clicking to it. Every UI change should end with rendering the screens it touches and
looking at them.

## Running them

Build first (`dotnet build Cinder.slnx`), then:

```powershell
./eng/snapshots.ps1                                  # every screen, Forge and Ignition
./eng/snapshots.ps1 -Themes all                      # every theme
./eng/snapshots.ps1 -Themes Forge,Obsidian -Screen MainWindow
```

The images go to `artifacts/snapshots/<Theme>/<screen>.png` at the repository root (gitignored), at 2x
scale. `CINDER_SNAPSHOTS_DIR` puts them elsewhere. The snapshots are ordinary tests with the trait
`Category=Snapshots`, so they fail on binding errors. `./eng/run-tests.ps1` skips them unless you pass
`-IncludeSnapshots`.

## How it works

- `tests/Cinder.App.Tests/Snapshots/Snapshot.cs`: `Snapshot.Render(view, theme, name)` hosts a view on a
  panel-coloured island, `Snapshot.RenderWindow(window, theme, name)` renders a whole window. Both apply the
  theme, let deferred layout run and write the PNG with `RenderTargetBitmap`. `Snapshot.Themes()` reads
  `CINDER_SNAPSHOT_THEMES` (default Forge and Ignition).
- `tests/Cinder.App.Tests/Snapshots/ScreenSnapshots.cs`: one test per screen and state. Motion is turned off
  (`MotionSettings.OverrideForTest(false)`), so each image shows the settled state.

## Screens

| Test | Image | State |
| ---- | ----- | ----- |
| `MainWindow_Empty` | `main-window.png` | The welcome state and recent-file list |
| `MainWindow_OpenLog` | `main-window-open-log.png` | An indexed log, visible line range and navigation |
| `MainWindow_Indexing` | `main-window-indexing.png` | A partially indexed log and progress controls |
| `MainWindow_LongLine` | `main-window-long-line.png` | Horizontal scrolling within a bounded portion of a very long line |
| `MainWindow_Search` | `main-window-search.png` | Find options, matches, results and selected match highlighting |
| `MainWindow_Split` | `main-window-split.png` | Independent logs side by side with document tabs and active pane |
| `MainWindow_SplitTools` | `main-window-split-tools.png` | Narrow panes with their own tools |
| `Archive_MemberPicker` | `archive-member-picker.png` | Choose a member of a ZIP archive |
| `MainWindow_Archive` | `main-window-archive.png` | Open gzip snapshot with live following disabled |
| `MainWindow_Merged` | `main-window-merged.png` | Timestamp-ordered events with source labels |
| `Preferences_Appearance` | `appearance.png` | Default, dark and light swatches and Windows following |
| `Preferences_ThemeEditor` | `theme-editor.png` | Colour wheel, role picker and application and log samples |

## Adding a screen

Build the real view over fake data, as the feature's own view test does, then call `Snapshot.Render`
(or `RenderWindow`) inside `Sta.Run`, with a `BindingErrors` scope that must stay empty. Add a row to the
table above.
