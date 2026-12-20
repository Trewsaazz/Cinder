# Cinder — 10 Additional Accessible Themes

> **Status: implemented** (`feature/themes-accessible`, roadmap "Theme collection", step 6). Part one:
> [theme-collection.md](theme-collection.md). Each theme is an entry in
> `src/Cinder.App/Theming/design-tokens.json`, derived by `Cinder.DesignTokens` and verified
> against WCAG AA, tone-separation, and OKLab distinctness rules (`ContrastRules`).

10 additional themes designed to expand the collection with genuinely distinct directions that do
not overlap with Merlot, Linen, or the 15 existing collection themes (**5 dark themes and 5 light
themes**). All 27 themes share the same token keys, control templates, typography, spacing, and
motion tokens.

## Design & accessibility rules

Every theme is checked by `PaletteContrastTests` (`Cinder.DesignTokens.ContrastRules`):

- **Text & accent contrast (≥ 4.5:1):** `Brush.Text.Primary`, `Brush.Text.Secondary`,
  `Brush.Text.Muted`, `Brush.Accent.Text`, `Brush.Link`, and `Brush.Link.Hover` against all five
  surfaces (`Window`, `Panel`, `Sunken`, `Overlay`, `Hover`); `Brush.Text.OnAccent` against
  `Accent`, `Accent.Hover`, and `Accent.Pressed`; and all status and syntax roles on `Panel` /
  `Editor.CurrentLine`.
- **Marks & outlines (≥ 3.0:1):** `Brush.Border.Control`, `Brush.Border.Focus`,
  `Brush.Accent.Indicator`, and all `Brush.Object.*` tints.
- **Island & surface separation (OKLab lightness):** `Panel` is at least `0.030` lighter than
  `Window` (`canvas < panel` for both dark and light themes), `Hover` ≥ `0.040`, `Border.Subtle` ≥
  `0.050`, and `Sunken` / `Overlay` ≥ `0.015` from `Panel`.
- **Distinctness (OKLab distance):** syntax roles ≥ `0.040` apart; `Brush.Accent` ≥ `0.080` from
  every status colour.

---

# Dark themes

| # | Name | Direction | `canvas` | `panel` | `elevated` | `border` | `text` | `muted` | `accent` | Overrides |
|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| 01 | **Carbon** | Neutral charcoal, cool slate and crisp silver: restrained monochrome | `#101214` | `#181B1F` | `#23272D` | `#3A404A` | `#F2F4F7` | `#9CA5B0` | `#DCE3EB` | — |
| 02 | **Onyx** | Near-OLED pitch black with an electric orchid-magenta accent: ultra-high contrast | `#06070A` | `#111319` | `#1C1F29` | `#323747` | `#F5F6FA` | `#9BA2B4` | `#E67CE8` | — |
| 03 | **Crimson** | Volcanic charcoal with a bold crimson-red accent: sharp and decisive | `#141011` | `#1F181A` | `#2C2225` | `#48353B` | `#F6ECEE` | `#B29EA3` | `#DC3248` | — |
| 04 | **Espresso** | Warm dark roast brown paired with a cool sea-glass teal accent: warm-cool contrast | `#19130F` | `#251C16` | `#33271F` | `#4E3D32` | `#F4ECE4` | `#B6A495` | `#66D9CB` | `Brush.Syntax.Parameter`: `#DFCF82` |
| 05 | **Solstice** | Cool midnight blue-slate paired with a warm sunset tangerine accent: duotone focus | `#111722` | `#1A2232` | `#242F44` | `#394863` | `#EDF2FA` | `#9AA8BE` | `#F0904B` | `Brush.Status.Warning`: `#F0DC59` |

---

# Light themes

| # | Name | Direction | `canvas` | `panel` | `elevated` | `border` | `text` | `muted` | `accent` | Overrides |
|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| 06 | **Paper** | Crisp neutral paper and deep charcoal ink: distraction-free monochrome | `#E3E6EA` | `#F8F9FA` | `#D9DEE4` | `#C4CBD4` | `#1B2026` | `#555F6B` | `#1E2630` | — |
| 07 | **Lilac** | Soft lavender-white with a deep royal violet accent: poised and distinctive | `#E9E0F0` | `#FAF7FC` | `#DFD3E9` | `#CAB8D9` | `#2A1B36` | `#614D70` | `#6B3D99` | — |
| 08 | **Aqua** | Pale mineral sea-glass with a deep ocean-teal accent: crisp and refreshing | `#DCECEB` | `#F5FBFA` | `#CFE3E1` | `#B4D1CE` | `#153030` | `#466362` | `#0B697A` | `Brush.Syntax.Parameter`: `#824596` |
| 09 | **Glacier** | Frost-white and ice-grey with a deep sapphire-cobalt accent: sharp technical light | `#DEE8F2` | `#F6FAFD` | `#D1DFEC` | `#B8CAE0` | `#15283B` | `#475E73` | `#1B5E8A` | — |
| 10 | **Olive** | Warm cream-stone with a deep botanical olive accent: grounded and organic | `#E8E8DA` | `#F9F9F3` | `#DDDDC9` | `#C7C7AD` | `#292D18` | `#595E42` | `#5A6B1C` | `Brush.Status.Success`: `#0B785A` |
