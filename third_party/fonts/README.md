# Bundled fonts

Intended to be embedded into the app as WPF resources and used through `Font.UI`, `Font.Display` and
`Font.Code` in `src/Cinder.App/Theming/Typography.xaml` (not written yet). Both are under the SIL Open
Font License 1.1 (`OFL.txt` in each folder), which allows bundling them with software, including
commercially licensed software.

| Font | Files | Source |
| ---- | ----- | ------ |
| Google Sans Flex | `GoogleSansFlex-Regular`, `-Medium`, `-SemiBold`, `GoogleSansFlexDisplay-Medium`, `-SemiBold` | https://github.com/google/fonts/tree/main/ofl/googlesansflex |
| JetBrains Mono 2.304 | `JetBrainsMono-Regular` (`fonts/ttf` in the release) | https://github.com/JetBrains/JetBrainsMono/releases/tag/v2.304 |

The Google Sans Flex statics are built from the variable font in `google-sans-flex/source` by
`./eng/generate-fonts.ps1` (needs Python with `fonttools`). Static files are used because WPF does not
handle variable-font axes well.

FireStudio also bundles Inter, Geist and about twenty other families for its font preference; they were
left out here. Copy one from `FireStudio/third_party/fonts` when Cinder adds the same preference.
