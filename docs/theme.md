# Cinder design specification

The agreed look and feel of Cinder (app and website). It is the source of truth for the
redesign: tokens in `src/Cinder.App/Theming/`, control templates, icons, motion and the website
all follow it. How the theme is wired in code is in [architecture.md](architecture.md#theming).

Decided on 2026-12-02 for FireStudio. Change it here first, then in code.

> **Inherited from FireStudio.** Cinder, the log viewer, starts from FireStudio's design system: the same
> tokens, palettes, type, shape, icons and motion. Sections 1, 3 to 9, 12, 13 and 16 apply as written.
> Wherever a section names SQL, connections, the explorer or the data grid, read it as the FireStudio
> pattern that Cinder's equivalent will follow, until Cinder's own screens are specified here. Sections
> 10, 11, 14 and 15 are placeholders for that. The generated palettes (`Theming/Palettes/`) are the
> same 29 themes as FireStudio's, and `design-tokens.json` is the real source of truth.

## 1. Direction

Weightless uses tonal surfaces, generous corners and restrained motion. The window canvas separates
tool and document islands. Google Sans Flex carries the interface, and JetBrains Mono carries SQL and
fixed-width values. Forge is the default palette. All supported themes follow the same component rules.

- Reserve the accent for selection, focus and links. Primary buttons use a neutral inverted fill.
- Use tonal surfaces and reserve hairlines for adjacent areas that need a boundary. Keep shadows on
  floating surfaces. Avoid glass, blur, glows around controls and neon.
- Reserve gradients for the flame line, logo and launcher. The ambient welcome glow lasts until
  the welcome page is redesigned.
- Take colours, font sizes, radii and spacing from tokens. Use sentence case. Keep labels lighter or
  smaller than their values, and show lists and tables directly on their surface.
- Keep data, colours, scroll position and window resizing instant. Use brief opacity or transform
  transitions for chrome. Reduced motion snaps those transitions.
- Draw application title bars in their own palette, including development windows.
- Show a flame line and accessible progress text for work in progress.

## 2. Brand

- **Name: Cinder** everywhere, visible and internal (solution, projects, namespaces, executable,
  data folders). Chosen on 2026-12-20, after Kindling, Hearth and Tailwood were considered. It has
  not been checked for trademarks or for an existing product with the same name.
- **Brand colour:** open. Until Cinder has its own, it inherits FireStudio's burgundy `#8A1D48`, so
  the two products read as one family. Rules that carry over: an error is never colour alone (always
  icon + text); the accent is never used for destructive actions.
- **Logo:** not made yet. Add the mark under `logos/` and describe it in `docs/branding.md`.
- **Wordmark:** "Cinder" in Google Sans Flex Display Medium.

## 3. Themes

- **Forge** (default dark) uses graphite panels and orange accents.
- **Ignition** (default light) uses a cool canvas, white panels and red accents.
- **Merlot** (dark): near-black canvas tinted with wine, panels one
  step lighter, lit burgundy accent.
- **Linen** (light): warm off-white. Never pure white as a background; white only for inputs
  and menus.
- **Obsidian** (dark): charcoal and steel with an electric blue accent. Professional, everyday.
- **Nocturne** (dark): night blue and indigo with a soft violet accent.
- **Evergreen** (dark): forest green and natural black with an emerald accent.
- **Champagne** (light): ivory and champagne with a soft gold accent. Premium.
- **Graphite** (dark): industrial grey and charcoal with a muted lime accent. Technical minimalism.
- **Abyss** (dark): ocean blue and petrol with a cyan accent.
- **Nord** (dark): blue-grey with an ice-green accent. Nordic.
- **Ember** (dark): charcoal and dark brown with a copper accent. Warm and powerful.
- **Amethyst** (dark): violet black and plum with a lavender accent.
- **Sovereign** (dark): warm black and bronze with a champagne-gold accent. Discreet luxury.
- **Sakura** (dark): cherry black with a pastel pink accent.
- **Porcelain** (light): cool white and pearl grey with a steel-blue accent.
- **Sandstone** (light): sand and stone with a terracotta accent.
- **Sage** (light): natural white and botanical green with a sage accent.
- **Rosewater** (light): blush white and warm grey with a dusty-rose accent.
- The accessible collection adds Carbon, Onyx, Crimson, Espresso, Solstice, Paper, Lilac, Aqua,
  Glacier and Olive.
- **File > Preferences** (`Ctrl+,`) opens Appearance. The swatches show Forge and Ignition first,
  then the other dark and light themes. Choosing one applies it immediately and saves the choice.
  **Follow Windows theme** switches between Forge (dark) and Ignition
  (light) as Windows' app mode changes while preserving the saved manual or custom theme.
- Neutrals are tinted with the accent hue at very low saturation (4–8 %).
- Solid window background (no Mica). The app ignores the Windows accent colour.
- **Accessibility:** WCAG AA is mandatory: 4.5:1 for normal text, 3:1 for control boundaries,
  icons and focus indicators (WCAG 1.4.11). High contrast later (detect
  `SystemParameters.HighContrast`, load a palette made of system colours).
- More themes use the same keys, so each one is just an entry in `design-tokens.json` (section 4): the
  collection of fifteen in [theme-collection.md](theme-collection.md) came in steps (roadmap, "Theme
  collection"); its second part, [theme-collection-accessible.md](theme-collection-accessible.md), adds ten more accessible themes. **High Contrast** (Windows system colours) stays a later item.
- **The accent is never changed to pass a rule.** A theme's accent is used as the theme gives it, as
  `Brush.Accent`, whether it is a pastel on a dark theme or a gold on a light one. What adapts is
  what sits on and beside it: `Brush.Text.OnAccent` is the foreground on an accent fill (checkmarks,
  toggles, selected controls, docking), chosen per theme as white or the theme's darkest
  tone, whichever contrasts more (at least 4.5:1 on the accent and on its hover and pressed
  states); `Brush.Text.OnError` does the same on the error colour. Accent as text or as a thin
  mark keeps the pastel where it is legible on the surfaces, and otherwise uses its nearest shade
  of the same hue (`Accent.Text`, `Link`, `Accent.Indicator`).

## 4. Palettes

### How a palette is made

`Theming/design-tokens.json` defines the built-in themes. A theme there is a name, a kind (`dark` or
`light`), a tagline, **seven seed colours** (`canvas`, `panel`, `elevated`, `border`, `text`,
`muted`, `accent`) and optional `overrides`. `eng/generate-tokens.ps1` (the tool in
`src/Cinder.DesignTokens`) derives every key of the palette from the seeds and writes
`Theming/Palettes/<Name>.xaml`; the same file's `metrics` write `Theming/Metrics.xaml`. The XAML is
committed and carries a "GENERATED" header; a test fails if it differs from what the JSON generates.
`Typography.xaml` stays hand-written, because its font families are pack URIs.

**Open theme editor** under **Make your own theme** opens a resizable editor. Start from any
built-in palette or reopen the saved custom theme. Edit the seven seeds, activity gradient, four
log status colours and nine syntax colours with the wheel, HSV sliders, HEX or RGB fields.
Click a role in either sample to edit it. Compare the draft with the original, undo changes,
reset a role or reset the whole palette. **Preview on Cinder** temporarily applies valid colours
to open windows. Cancel or close to restore the previous theme. Apply saves one custom palette
after the shared contrast checks pass. **Use built-in theme** restores the last built-in and keeps
the custom colours available for editing.

| Seed | Dark theme | Light theme |
| --- | --- | --- |
| `canvas` | `Surface.Window` (darkest) | `Surface.Window` (the canvas, a step darker than the islands) |
| `panel` | `Surface.Panel` (islands) | `Surface.Panel` (the lightest tone; the islands) |
| `elevated` | `Surface.Overlay` | `Surface.Hover` (`Overlay` and `Sunken` stay `#FFFFFF`) |
| `border` | `Border.Default` | `Border.Default` |
| `text`, `muted` | `Text.Primary`, `Text.Muted` | same |
| `accent` | `Accent` | `Accent` |

The rest is derived in OKLab/OKLCH: `Sunken`, `Hover`, `Pressed`, `Selection` (the panel toward the
accent), `Border.Subtle`, `Border.Control` (the muted tone shifted until it reaches 3:1), `Accent.Hover`
and `Accent.Pressed` (lightness steps that keep the foreground at 4.5:1; where there is no room to get
darker, as with a gold under dark text, pressed is lit instead), the foregrounds, `Accent.Text`, `Link`, `Accent.Indicator`,
the grid, row, editor, tooltip, scrollbar, shadow, close-button, docking and glow keys, and
`Theme.IsDark` (which picks AvalonDock's base theme and the picker's group). Status, object and syntax
colours come from a fixed set per kind (Merlot's for dark, Linen's for light), with
`Syntax.Keyword` = `Accent.Text`. An `overrides` entry wins over every rule. `Surface.Input` shares
the `Sunken` tone by default. `Color.Flame.Start`, `.Mid` and `.End` derive from the accent. Forge and
Ignition include hand-tuned overrides. Merlot and Linen
retain the original values in the tables below. `generate-tokens.ps1 -Report` compares overrides
with the seed-derived values.

### Contrast rules

`PaletteContrastTests` holds every palette to the same rules (WCAG 2.x AA), read from the
committed XAML; a failure names the theme, the two colours and the ratio:

- **4.5:1** for text: `Text.Primary`, `Secondary` and `Muted`, `Accent.Text`, `Link` and `Link.Hover` on every surface
  (Window, Panel, Sunken, Input, Overlay, Hover); `Text.Primary` on `Selection` and the row tints; `OnAccent` on `Accent`,
  `Accent.Hover` and `Accent.Pressed`; `OnError` on `Status.Error`; `Window.CloseText` on the close
  button; the tooltip text; `Status.*` on Panel and Overlay; every `Syntax.*` on Panel and on the current line.
- **3:1** for marks: `Border.Control` on Panel, Sunken and Input, `Border.Focus` and `Accent.Indicator` on the
  surfaces, `Object.*` on Panel.
- **Disabled** text (`Text.Primary` at the templates' 0.45 opacity) keeps at least **2.5:1** on a
  panel: WCAG exempts disabled controls, so this is a legibility floor, calibrated on Merlot (4.1:1)
  and Linen (2.9:1).
- **Distinct**: any two `Syntax.*` roles at least 0.04 apart in OKLab, and the accent at least
  0.08 from each `Status.*` colour, so an error, a warning and the brand are never confused.
- The accent in the palette is the one in the JSON, unchanged.

**Tone separation** (OKLab lightness, FireStudio known-bugs #11). Contrast rules say nothing about whether a surface
can be told from the one it sits on, so a palette could pass them all and still draw its islands, hover rows,
separators, inputs and menus invisibly. Each of these is measured against `Surface.Panel` and calibrated on
the palettes that look right (the lowest value among them is in brackets):

- **Islands apart:** `Surface.Panel` is at least **0.03** lighter than `Surface.Window` (Amethyst 0.030; Merlot 0.033).
  Signed: the islands are the lighter step in every theme, dark or light.
- **Hover visible:** `Surface.Hover` at least **0.04** from the panel (Nord 0.043).
- **Separators visible:** `Border.Subtle` at least **0.05** from the panel (Ember 0.054).
- **Inputs and menus visible:** `Surface.Sunken` and `Surface.Overlay` each at least **0.015** from the panel
  (Amethyst and Ember 0.019). In a light theme both are white, so the panel must stay a step under white.

Deliberate changes to Merlot and Linen when the tokens landed (a test lists them; everything else
is value-identical to before): `Syntax.Comment` is a little lighter (`#8C8189` → `#8E838B`,
`#74686F` → `#72666D`) because the comment colour was just under 4.5:1 on the editor's current line
(4.45:1 and 4.48:1); and the new keys `Text.OnError` (Merlot: dark text on the coral error fill,
because white on it was 2.8:1), `Accent.Indicator`, `Window.CloseText` and `Theme.IsDark`.

### The collection themes

Seeds are the collection's values ([theme-collection.md](theme-collection.md)). A dark theme's Background is its
`canvas` and its Surface its `panel`. A **light** theme is the other way round: the collection's Surface
(the darker tone) is the `canvas` and the islands are the lightest tone, as in Linen. The four light
themes first had these two swapped, which drew their islands as dark as the canvas or darker (FireStudio known-bugs
#11); the tone separation rules below now keep them apart. **Accents are exactly the collection's.**
Anything else that failed a rule was corrected in `design-tokens.json`, and is listed here.

| Theme | canvas | panel | elevated | border | text | muted | accent |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Obsidian | `#111318` | `#191C23` | `#222630` | `#303642` | `#E8EAF0` | `#929BAA` | `#78A9FF` |
| Nocturne | `#111426` | `#1A1E33` | `#242944` | `#353B5A` | `#ECEBFA` | `#A1A1BE` | `#A99BFF` |
| Evergreen | `#101C19` | `#182820` | `#20352A` | `#30493A` | `#E5EEE7` | `#9DAFA2` | `#91C99B` |
| Champagne | `#EEE9DC` | `#F7F4EC` | `#E5DECE` | `#D7CCB7` | `#352F24` | `#6A604F` (draft `#827866`) | `#B39454` |
| Graphite | `#191B20` | `#202329` | `#292D34` | `#3A3F48` | `#ECEEF0` | `#A0A5AD` | `#C3D477` |
| Abyss | `#101C29` | `#172636` | `#1E3144` | `#30475C` | `#E4EEF5` | `#9BAFBE` | `#62C6E8` |
| Nord | `#202A2C` | `#293638` | `#334346` | `#43575A` | `#E6EFEC` | `#A3B5B1` | `#8DC9BB` |
| Ember | `#211C19` | `#2B231F` | `#362B25` | `#4A3930` | `#F0E7DF` | `#B8A99D` | `#D9A46F` |
| Amethyst | `#191522` | `#211B2C` | `#2C243A` | `#41344F` | `#F0EAF5` | `#B4A5C0` | `#D0A1E8` |
| Sovereign | `#201B13` | `#2B251A` | `#383020` | `#50452E` | `#F2EBDD` | `#B8AA8E` | `#D6BD75` |
| Sakura | `#20151A` | `#291C23` | `#36242D` | `#50333F` | `#F5E9ED` | `#BCA3AC` | `#EE91A9` |
| Porcelain | `#E9EDF2` | `#F7F9FB` | `#DFE5ED` | `#C3CDD9` | `#242B36` | `#737F8F` | `#6486B5` |
| Sandstone | `#EBE6DC` | `#F8F5EF` | `#E3DCCF` | `#D7CEBE` | `#332E27` | `#81796D` | `#B17A50` |
| Sage | `#E7ECE4` | `#F8FAF6` | `#DDE5DA` | `#CBD7C9` | `#28352B` | `#718174` | `#648B70` |
| Rosewater | `#EEE6E5` | `#F9F6F5` | `#E6DAD9` | `#D9C9C8` | `#382B2E` | `#887579` | `#BD8293` |

Corrections, each because of the rule that failed:

- **Obsidian:** `Status.Info` `#58D1E5` (cyan). The standard blue info colour was 0.01 from the accent.
- **Nocturne:** `Status.Info` `#5CD0EA` (cyan, the standard blue was 0.07 from the violet accent) and
  `Syntax.Type` `#EAA4D2` (orchid, the standard violet was 0.04 from `Keyword`, which is the accent's text shade).
- **Evergreen:** `Status.Success` `#2FBF71` (a deeper green, 0.07 from the accent before) and `Syntax.String`
  `#E1CA74` (sand yellow, the standard green was 0.03 from `Keyword`).
- **Champagne:** the draft's muted `#827866` was 3.3:1 on the hover surface and 4.0:1 on the panel; `#6A604F` is the same
  hue and chroma, darker, and reaches 4.6:1 on every surface. The gold accent takes dark text
  (`OnAccent`), and `Accent.Text` and `Accent.Indicator` are a deeper gold where the accent itself is too
  pale on ivory.

- **Graphite and Abyss:** no corrections. Their closest pairs pass (Graphite's lime accent is 0.10 from
  Warning; Abyss's cyan accent is 0.09 from Info and 0.05 from `Keyword` against `Function`).
- **Nord:** `Status.Error` and `Syntax.Error` `#FF8E78` (the standard coral was 3.7:1 on the elevated surface),
  `Status.Info` `#81AEFD` (4.3:1 there), and `Syntax.Parameter` `#D9D88C` (the standard teal was 0.03 from
  `Keyword`, the accent's ice green).

- **Ember:** `Status.Warning` `#F0D54A` (lemon yellow; the standard amber was 0.06 from the copper accent).
- **Sovereign:** `Status.Warning` `#F28C28` (a stronger orange; the standard amber was 0.05 from the gold accent).
- **Amethyst and Sakura:** no corrections. Amethyst's closest syntax pair is `Keyword` / `Type` at 0.041
  (the minimum is 0.04) and Sakura's accent is 0.11 from the error colour.
- **Porcelain, Sandstone, Sage and Rosewater** (the collection's light themes): the `canvas` is the
  collection's darker Surface and the `panel` a near-white of the same hue (a touch lighter than the
  collection's Background, so the step reads: 0.037 to 0.045 in OKLab lightness), with `Surface.Hover` and
  `Surface.Overlay` as the elevated tone and white. Porcelain's `border` is `#C3CDD9` (the collection's
  `#CFD7E1` left the separators 0.043 from the panel). The `Surface.Panel` and `Surface.Hover` overrides are
  gone, because the seeds give those values now. Sage's panel is no longer pure white, which is what inputs
  and menus use (it was identical to them).
- **Porcelain:** darker muted text and syntax comments, and a darker foreground on the blue accent.
- **Sandstone:** darker muted/comment/row text, a darker accent foreground and a more distinct number syntax
  colour.
- **Sage:** darker muted text and syntax comments, and darker accent foreground and deleted-row text.
- **Rosewater:** darker muted/comment/row text and a darker accent foreground.

### Merlot and Linen

Keys already in `Theming/Palettes/*.xaml` keep their names; *new* keys must be added to the tool's
layout (`PaletteLayout.cs`).
Contrast was checked with the WCAG 2.x formula: every text colour is at least 4.5:1 on the
surfaces it is used on, and the accent, `Border.Control`, icons and focus are at least 3:1.

| Key | Merlot | Linen | Use |
| --- | --- | --- | --- |
| `Brush.Surface.Window` | `#121013` | `#ECE8E5` | Canvas behind the islands |
| `Brush.Surface.Panel` *new* | `#1A171A` | `#F7F5F3` | Islands |
| `Brush.Surface.Sunken` | `#151216` | `#FFFFFF` | Inputs, editor background |
| `Brush.Surface.Overlay` *new* | `#241F24` | `#FFFFFF` | Menus, dialogs, toasts |
| `Brush.Surface.Hover` *new* | `#2A242A` | `#E8E2DF` | |
| `Brush.Surface.Pressed` *new* | `#322B32` | `#DED6D2` | |
| `Brush.Surface.Selection` *new* | `#3D1C2B` | `#F0DAE3` | Selected row or item |
| `Brush.Overlay.Scrim` *new* | `#000000` at 50 % | `#1E181B` at 30 % | Behind dialogs |
| `Brush.Border.Subtle` *new* | `#2B252B` | `#E0D9D5` | Separators inside an island |
| `Brush.Border.Default` *new* | `#3B343B` | `#CFC6C1` | Menu and dialog edges (decorative) |
| `Brush.Border.Control` *new* | `#756A72` | `#8E8289` | Input, checkbox and radio outlines (3.4:1 on panels) |
| `Brush.Border.Focus` *new* | `#F08CB2` | `#8A1D48` | Focus ring |
| `Brush.Text.Primary` | `#F2EDF0` | `#1E181B` | |
| `Brush.Text.Secondary` | `#C4BAC0` | `#4B4046` | |
| `Brush.Text.Muted` | `#968B92` | `#6B5F66` | |
| `Brush.Text.OnAccent` | `#FFFFFF` | `#FFFFFF` | |
| `Brush.Link` | `#F08CB2` | `#8A1D48` | |
| `Brush.Link.Hover` | `#F6AFC9` | `#A0275A` | |
| `Brush.Accent` | `#BE3B6F` | `#8A1D48` | 3.1:1 or more on every surface; white text 5.2:1 |
| `Brush.Accent.Hover` | `#C64579` | `#A0275A` | |
| `Brush.Accent.Pressed` *new* | `#A6325F` | `#74173C` | |
| `Brush.Accent.Text` *new* | `#F08CB2` | `#8A1D48` | Accent as text or icon |
| `Brush.Status.Success` | `#4CC38A` | `#1A6E45` | |
| `Brush.Status.Warning` | `#E3AE3B` | `#855800` | |
| `Brush.Status.Error` | `#FF6B57` | `#B5341E` | |
| `Brush.Status.Info` *new* | `#7AA7F5` | `#2A57B8` | |
| `Brush.Status.Neutral` | `#968B92` | `#6B5F66` | |
| `Brush.Grid.Line` | `#2B252B` | `#E6E0DC` | |
| `Brush.Grid.RowAlternate` | `#1E1A1E` | `#F2EFEC` | Only when zebra rows are on |
| `Brush.Row.Modified` | `#2E2716` | `#FAF0D9` | Side mark: Warning |
| `Brush.Row.Added` | `#14291F` | `#E3F2E9` | Side mark: Success |
| `Brush.Row.Deleted` | `#33191A` | `#FBE5E1` | Side mark: Error |
| `Brush.Row.DeletedText` | `#B9A9AF` | `#6B5F66` | Struck through |
| `Brush.Tooltip.Background` *new* | `#E9E3E6` | `#2A2328` | Inverted against the theme |
| `Brush.Tooltip.Text` *new* | `#1E181B` | `#F2EDF0` | |

**Docking** (`DockTheme`): `Dock.Background` = `Surface.Window`, `Dock.Border` = transparent
(islands have no border), `Dock.Text` = `Text.Primary`, `Dock.TextSecondary` = `Text.Secondary`,
`Dock.TextMuted` = `Text.Muted`, `Dock.TabSelected` = `Surface.Panel`, `Dock.TabSelectedText` =
`Text.Primary` (plus the accent line), `Dock.TabInactive` = transparent.

**Object icons in the explorer** (muted; no type uses red or burgundy):

| Object | Merlot | Linen |
| --- | --- | --- |
| Table | `#8DAED8` | `#3E6596` |
| View | `#8CC7A4` | `#2F7650` |
| Procedure, function, package | `#B7A2E8` | `#6A4FB8` |
| Trigger | `#E3B862` | `#8A5D00` |
| Generator | `#9FB3BF` | `#506570` |
| Domain, exception, role, index | `Text.Secondary` | `Text.Secondary` |

**SQL syntax** (on `Surface.Panel`; theme "Merlot", structure of Darcula / Islands Dark and
Tokyo Night, keywords in the accent pink so the editor is recognisably Cinder):

| Token | Merlot | Linen |
| --- | --- | --- |
| Keyword | `#F08CB2` | `#8A1D48` |
| String | `#9FD3A8` | `#2D7044` |
| Number | `#F2B482` | `#9A4A12` |
| Comment (italic allowed) | `#8C8189` | `#74686F` |
| Type, built-in function | `#B5A3F0` | `#5B3FB0` |
| Function call | `#8CC2F5` | `#1F5AA8` |
| Variable, parameter (`:param`) | `#7DD3C8` | `#0F6E68` |
| Operator, punctuation | `#C4BAC0` | `#4B4046` |
| Identifier | `Text.Primary` | `Text.Primary` |
| Syntax error | wavy underline `#FF6B57` | `#B5341E` |

**Connection colours:** each saved connection can have one of 8 muted tones from the same
family as the object colours (no red, no burgundy).

## 5. Typography

Use static Google Sans Flex text faces at optical size 14 (400, 500, 600) and display faces at
optical size 36 (500, 600). Windows resolves `Font.UI` and `Font.Display` through these embedded
families with Segoe UI fallback. `Font.Code` defaults to JetBrains Mono.
Font selection is planned for a later Preferences update.

| Token | Size | Weight | Use |
| --- | --- | --- | --- |
| `FontSize.Caption` | 11 | 400 | Hints, status bar and counts |
| `FontSize.Grid` | 12 | 400; 500 for grid headers | Grid, labels and chips |
| `FontSize.Body` | 13 | 400 | Body, controls and menus |
| `FontSize.Code` | 13 | 400 | SQL editor |
| `FontSize.Lead` | 14 | 500 | Section titles inside documents |
| `FontSize.Large` | 16 | 500 | Pane and dialog section titles |
| `FontSize.Title` | 22 | 500 | Page and dialog titles |
| `FontSize.Display` | 40 | 500 | Launcher title |

Code font ligatures are off by default and a Preferences toggle is planned. The shared editor uses
the font's standard and contextual ligatures, including contextual alternates for multi-character
operators.

Use Primary text for values and section titles, Secondary text for labels and grid headers, and
Muted text for captions. Multi-line paragraphs use `Text.Paragraph`, which sets `LineHeight.Body`
to 18.2 px (1.4 times the 13 px body font) with block line stacking.
Single-line controls use the face's normal height. Numbers, dates, counts and durations use
`Typography.NumeralAlignment="Tabular"`. Numeric columns align right.

## 6. Shape and space

| Token | Value | Use |
| --- | --- | --- |
| `Radius.Small` | 4 | Checkbox, active cell, grid chips |
| `Radius.Control` | 8 | Inputs (top corners), dropdowns, list and menu items, and tabs |
| `Radius.Menu` | 12 | Menus, popovers, tooltips and toasts |
| `Radius.Panel` | 16 | Islands and dialog cards |
| `Radius.Pill` | Half the control height | Buttons, chips and segmented controls |
| `Space.1`, `.2`, `.3`, `.4`, `.6`, `.8` | 4, 8, 12, 16, 24, 32 | Shared spacing scale in 4 px steps |
| `Inset.Island` | 16,12 | Horizontal and vertical insets for island content |
| `Inset.Dialog` | 24 | All four sides of a dialog's content |
| `Gap.Right.2`, `Gap.Bottom.2`, `Gap.Bottom.4` | 8 right, 8 bottom, 16 bottom | One-sided gaps, named by edge and number of 4 px steps |
| `Space.2` and `Inset.All.2` | 8 | Canvas between islands and at the window edge |
| `Height.Control` | 28 | Buttons, inputs (32 in dialogs: `Height.ControlLarge`) |
| `Height.TitleBar` | 40 | |
| `Height.Tab` | 32 | |
| `Height.StatusBar` | 24 | |
| `Height.TreeItem` | 24 (22 compact) | |
| `Height.GridRow` | 28 (24 compact) | |
| Menu item | 28 | |

- **View spacing:** use the generated `Thickness` resources from `Metrics.xaml` for `Margin`
  and `Padding` in `Features/`, `Shell/` and `MainWindow.xaml`. Literal zero is allowed. Snap each
  edge to the nearest 4 px, with ties away from zero. Keep 2 px optical nudges inside templates.
  Use `Gap` for one edge, `Inset` for multiple edges and named `Offset` resources for overlaps.
- **Surfaces:** Window is the canvas. Panel is an island, Input and Hover sit above it, and
  Overlay holds floating UI. Islands are borderless. Hairlines can mark the boundary between a grid
  header and its rows or between a toolbar and its content.
- **Nested radius:** subtract the inset from the container radius. A list inset 8 px in a 16 px
  island uses 8 px corners, and an item inset 4 px in a 12 px menu uses 8 px corners.
- **Shadows:** use one soft 0/8/24 shadow on floating elements, at 40% opacity in dark themes
  and 12% in light themes.

## 7. Icons

- **Lucide** (ISC). SVGs are converted to `Geometry` in one `Theming/Icons.xaml` and drawn by an
  `Icon` control. The licence goes in `third_party/`.
- Stroke icons, effective stroke 1.5 px, round caps. 16 px in tree, menus, tabs and buttons;
  20 px in the activity bar; 32 px in empty states.
- Monochrome (text colour); accent only when active. The explorer adds the muted per-type tint
  (section 4).
- Icons in toolbars, the tree and main actions; in menus only where they help.

## 8. Window and layout

- **Title bar:** custom (`WindowChrome`), 40 px, on the canvas. Left: logo + integrated menu.
  Centre: a search box (6 px corners) that opens the command palette ("Search or run a command  Ctrl K") and a
  chip with the active connection (its colour dot + alias; `Border.Chip`, a pill). Right: window buttons with the
  standard Windows hover (close `#C42B1C` is the system convention and allowed). **Must support
  Windows 11 Snap Layouts** on maximise (answer `HTMAXBUTTON` in `WM_NCHITTEST`).
- **Dialog title bar:** every other window draws its own too (`Window.Dialog`), because Windows'
  standard bar stays light in a dark theme. 36 px (`Height.DialogTitleBar`) on `Surface.Window`:
  the title in `Text.Primary` at the left (`Text.Muted` while the dialog is inactive) and only a
  close button at the right, with the same red hover as the main window's. A 1 px `Border.Default`
  frame (`Border.Subtle` while inactive) surrounds the dialog, which can be dragged by its bar and
  resized by its edges when it is resizable. It follows a palette swap while open.
- **Menu:** integrated in the title bar, plus the command palette. The FireStudio reference folds it
  into a single menu button (like IntelliJ's new UI).
- **Command palette:** Ctrl+K (main), Ctrl+Shift+P (alias), double Shift optional. Centred at the
  top, 640 px wide, over the content. Groups: Commands, Objects, Connections, Recent. Fuzzy
  search, shortcuts right-aligned. Built on the existing `CommandRegistry`.
- **Layout:** a thin activity bar (44 px) on the left, on the canvas, then the side panel, the
  documents and the output at the bottom, each in its own island. Docking stays. The panel toggles
  stack from the top; the **Preferences gear** (`Icon.Settings`, `Button.Activity`: 36 px, muted icon that
  uses a hover state layer, no indicator bar) is pinned at the bottom, like VS Code's, with
  the tooltip "Preferences (Ctrl+,)" in FireStudio. Cinder exposes Preferences in the File menu.
- **Docking:** docked panels are drawn as islands. Own docking indicators (drop zone with the
  accent at 16 % and an accent border, rounded cards with Lucide-style glyphs and a rounded centre plate;
  `Docking.xaml` replaces AvalonDock's overlay window template), shown only while dragging.
- **Document tabs:** editor style inside the documents island. Inactive: no background,
  `Text.Secondary`. Active: `Text.Primary` + 2 px accent line at the bottom. Hover:
  a state layer with `Radius.Control`. Document-type icon on the left. Close button on hover and on the
  active tab; documents with unsaved changes show a dot instead. A thin line in the connection's
  colour marks the tabs of that connection.
- **Status bar:** 24 px on the canvas, 11 px `Text.Muted`. Left: status dot + connection
  (alias, server), transaction state. Right: rows, query time, character set, ODS. Colour only in
  occasional chips (open transaction = amber chip, lost connection = error chip). Never the whole
  bar coloured.
- **Startup:** the launcher introduces Cinder and offers New connection, Open .fdb file and
  recent connections. The empty workspace keeps the connection prompt, recent choices and trial
  status together. Launcher and shell layout.

## 9. Components

- **State layer:** a rounded overlay in the control's content colour. Its opacity is 0 at rest,
  0.08 on hover, 0.10 on press or focus, and 0.16 during a drag. Apply opacity transitions through
  the motion state manager. Keyboard focus also has a visible `Border.Focus` ring.
- **Buttons:** 32 px high (28 Compact), with 16 px horizontal padding (12 Compact). Primary uses
  `Text.Primary` as its fill and `Surface.Window` as its text. Secondary uses `Surface.Hover`.
  Ghost and danger have no fill, and the final dangerous confirmation uses `Status.Error`.
  Text buttons are pills. Icon-only buttons are 28 px circles with a tooltip and automation name.
- **Inputs and dropdowns:** rounded top corners and square bottom corners on `Surface.Input`.
  Draw a 1 px `Border.Control` underline, growing from the centre to a 2 px accent line on focus.
  Placeholders use Muted text and errors use an error line, text and icon. The 16 px dropdown
  chevron turns 180° while open.
- **Checkboxes and toggles:** checkboxes are 16 px with 4 px corners. Toggles are 32 × 18 px
  with a rounded knob. Checked marks use the accent.
- **Disclosure:** a 16 px chevron precedes the 12 px Medium header in `Text.Secondary`.
  The rounded header uses an opacity layer for hover and press. The chevron turns from right to
  down in 150 ms, and snaps with reduced motion. The contents open and close immediately.
- **Menus and popovers:** use `Surface.Overlay`, `Radius.Menu`, 4 px inner padding and the
  floating shadow. Use a Subtle hairline in light themes. Menu items are 28 px high with
  `Radius.Control` and 8 px horizontal padding. Shortcuts are right aligned in Muted text.
- **Tooltips:** dark themes use `Surface.Overlay` and `Text.Primary`. Light themes use a dark
  fill and light text. Use `Radius.Menu`, 12 px type, 6 px by 8 px padding and a 500 ms delay.
- **Chips:** 24 px pills with 12 px text on `Surface.Hover`. Selected filter chips use
  `Surface.Selection` and Primary text.
- **Empty states:** show one centred line of Muted guidance, or collapse the result area.
- **Forms:** short setups group fields and 12 px labels inline, using a placeholder when appropriate.
  Long settings and object forms keep the label column. Use the code font for SQL and code values.
- **Progress:** the island's activity line signals background work. Determinate progress also
  shows its progress bar and a text status.
- **Scrollbars:** 6 px, 10 px on hover. The thumb uses Muted text at 40% opacity (70% on hover).
- **Panes and splitters:** tonal inset panes clip content to their rounded inner edge. Splitters
  keep an accessible drag area with an always visible handle.

## 10. Log view

The virtual log rows use `Font.Code` and `FontSize.Code`. Line numbers, TRACE and DEBUG use
`Brush.Text.Muted`. INFO and WARN use `Brush.Status.Info` and `Brush.Status.Warning`. ERROR and
FATAL share `Brush.Status.Error`. Highlight rules also offer `Brush.Status.Success`. Level labels
remain visible independently of colour. Syntax roles appear in the theme editor's structured
sample. Cinder displays the original log text without syntax parsing. The document strip uses the
standard themed tab headers with a close button and horizontal scrolling. Split view shows
two independent documents with the active pane outlined using the accent indicator. The
splitter supports mouse and keyboard resizing. In narrow panes, toolbar controls wrap and
the Find, timeline and annotation panels move below the log. The recent-file sidebar can be
toggled from the File menu. ZIP files with more than one regular member use a themed selection
dialog. Opening and merging display cancellable progress above the document strip. Snapshot
tabs identify their source and indicate that following is unavailable. The merged viewer
shows compact source labels and exposes the full source paths in the tab and path tooltips.

## 11. Search and filters

The Find panel opens with Ctrl+F or Find in a tonal island beside or below the log viewport.
It has the search input, match case, whole word and regular expression controls, previous/next,
progress and cancellation, and paged results with the original line number and byte position.
Highlight matching text with `Brush.Editor.SearchMatch`; underline the selected match and show a
caret for zero-length regex matches. Navigate the selected occurrence into the viewport. The filters
and highlighting-rule UI are available per document.

## 12. Motion

Use `MotionVisualStateManager` for template transitions and `MotionSettings` for reduced motion.
The names below are the shared motion tokens.

| Token | Value | Use |
| --- | --- | --- |
| `Motion.Micro` | 90 ms | Hover entrance and keyboard focus |
| `Motion.Short` | 150 ms | Disclosure, toggles and popup entrances |
| `Motion.Medium` | 200 ms | Tab indicator and result entrances |
| `Motion.Long` | 250 ms | Upper end of interaction transitions |
| `Motion.Dialog` | 220 ms | Dialog and launcher entrance |
| `Motion.ActivityPass` | 1400 ms | Moving segment on the activity line |
| `Easing.Standard` | cubic-bezier(0.2, 0, 0, 1) | Standard state changes |
| `Easing.EmphasizedDecelerate` | cubic-bezier(0.05, 0.7, 0.1, 1) | Entrances and activity completion |
| `Easing.EmphasizedAccelerate` | cubic-bezier(0.3, 0, 0.8, 0.15) | Exits, also available as `Easing.Exit` |

### Motion levels

FireStudio exposes an **Animations** slider. Cinder currently respects the Windows animation
setting and has no slider in Preferences. `MotionSettings.Current` exposes `Level` (the
choice), `EffectiveLevel` (what plays), `Plays(MotionTier)` and `Scaled(duration)`. Every animation belongs
to one tier and plays at that level or above:

| Tier | Plays at | Examples |
| --- | --- | --- |
| Feedback | Low, Medium, High | Hover and press state layers, button press scale, toggle knob (with overshoot), tab indicator |
| Entrance | Medium, High | Dialogs, menus and tooltips, toasts, tabs popping in, Preferences page fade, status text changes, result blocks, route nodes and diagnostics in the connection manager |
| Expressive | High | Staggered list reveal, tree node reveal, card hover lift, tab content rise, smooth wheel scrolling in the Explorer, the welcome page's ambient glow |

Durations that come from code are scaled by the level (Low 0.7, Medium 0.85, High 1). Template
transitions use the unscaled tokens and simply drop at None. At None everything snaps to its end state.

The attached behaviours are in `Motion.Effects.cs`: `PressScale`, `HoverLift`, `Appear` (with
`AppearDelay`), `ItemReveal` (the first 12 rows of a list that fills or refills after a pause, 24 ms
apart, never on scrolling), `ExpandReveal`, `ChangeFade` and `SmoothScroll`. They only animate `Opacity` and
`RenderTransform`, release the property when they finish, and never touch data, text input or colour.
`Easing.Overshoot` (a frozen back-ease) is the one new curve.

Animate visual layers and transforms on chrome. Brush, data and layout changes stay instant.
The activity line is 2 px high at the working island's top edge. A flame-coloured segment travels
for 1400 ms and pauses for 200 ms between passes. On completion the line widens over 200 ms and
fades over 300 ms. Its progress text announces work independently. Reduced motion shows a static
full-width bar while work runs and snaps other transitions to their end states.

## 13. Text and tone

- English first; Spanish once the UI settles (strings are already in `Strings.resx`).
- Friendly and clear ("Couldn't connect. Check the server name."), sentence case. Errors say what
  happened and what to do; the technical message goes in "Details",
  copyable. No exclamation marks, no "Oops".

## 14. Features that come with the design

Theme selection, Windows following and the custom editor are available in Preferences. Density,
font selection and ligature preferences remain planned.

## 15. Website

Not specified yet. FireStudio's website rules (self-hosted fonts, editorial layout, tokens generated
from `design-tokens.json`) are the starting point. Cinder's listing goes in the EASystems software
catalog.

## 16. Single source of truth

`Theming/design-tokens.json` generates the XAML palettes and `Metrics.xaml` in `Theming/` (done,
section 4) and later the website's CSS, so the app and the site never drift apart.
