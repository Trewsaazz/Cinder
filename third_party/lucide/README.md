# Lucide icons

A selection of [Lucide](https://lucide.dev) icons, version **1.86.0**
(https://github.com/lucide-icons/lucide/releases/tag/1.86.0, `lucide-icons-1.86.0.zip`), under the
ISC licence (`LICENSE`), which allows use in commercially licensed software.

These are the icons FireStudio uses, copied as a starting set; delete the ones Cinder doesn't need. They are in `icons/`. `eng/generate-icons.ps1` turns them into
`src/Cinder.App/Theming/Icons.xaml` (one `Geometry` per file, keyed `Icon.<PascalCaseName>`),
shown with the `Icon` control.

To add an icon: copy its SVG from the same release into `icons/` and run `./eng/generate-icons.ps1`.
