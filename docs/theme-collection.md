# Cinder — Theme Collection

> **Status: implemented.** This is the original design draft. All fifteen themes ship; their real
> values live in `src/Cinder.App/Theming/design-tokens.json`, which wins wherever it differs from
> this draft. How a palette is derived from them: [theme.md](theme.md#4-palettes). Part two:
> [theme-collection-accessible.md](theme-collection-accessible.md).

A collection of 15 new themes for Cinder, meant to complement the two existing themes (**Merlot** and **Linen**). The full collection has 17 themes.

Each theme has its own visual identity, but all share the same design structure and the same components. Themes change the design tokens; they do not implement 17 different interfaces.

## Existing themes

- **Merlot** — Dark brown, grey and black, with dusty pink and white.
- **Linen** — Light theme with warm white and pink.

## 1. Dark themes

### 01. Obsidian

Negro carbón, gris acero y azul eléctrico. Profesional, tecnológico y sobrio.

- Background: `#111318`
- Surface: `#191C23`
- Surface elevated: `#222630`
- Border: `#303642`
- Text primary: `#E8EAF0`
- Text muted: `#929BAA`
- Accent: `#78A9FF`

### 02. Nocturne

Azul noche, índigo y violeta suave. Elegante, sobrio y profundo.

- Background: `#111426`
- Surface: `#1A1E33`
- Surface elevated: `#242944`
- Border: `#353B5A`
- Text primary: `#ECEBFA`
- Text muted: `#A1A1BE`
- Accent: `#A99BFF`

### 03. Nord

Gris azulado, verde hielo y tonos árticos. Inspiración nórdica.

- Background: `#202A2C`
- Surface: `#293638`
- Surface elevated: `#334346`
- Border: `#43575A`
- Text primary: `#E6EFEC`
- Text muted: `#A3B5B1`
- Accent: `#8DC9BB`

### 04. Evergreen

Verde bosque, negro natural y verde esmeralda. Distinguido y relajante.

- Background: `#101C19`
- Surface: `#182820`
- Surface elevated: `#20352A`
- Border: `#30493A`
- Text primary: `#E5EEE7`
- Text muted: `#9DAFA2`
- Accent: `#91C99B`

### 05. Ember

Carbón, marrón oscuro, cobre y naranja quemado. Cálido y potente.

- Background: `#211C19`
- Surface: `#2B231F`
- Surface elevated: `#362B25`
- Border: `#4A3930`
- Text primary: `#F0E7DF`
- Text muted: `#B8A99D`
- Accent: `#D9A46F`

### 06. Amethyst

Negro violeta, ciruela y lavanda. Moderno y sofisticado.

- Background: `#191522`
- Surface: `#211B2C`
- Surface elevated: `#2C243A`
- Border: `#41344F`
- Text primary: `#F0EAF5`
- Text muted: `#B4A5C0`
- Accent: `#D0A1E8`

### 07. Abyss

Azul oceánico, azul petróleo y cian. Estética técnica y limpia.

- Background: `#101C29`
- Surface: `#172636`
- Surface elevated: `#1E3144`
- Border: `#30475C`
- Text primary: `#E4EEF5`
- Text muted: `#9BAFBE`
- Accent: `#62C6E8`

### 08. Graphite

Gris industrial, carbón y amarillo lima apagado. Minimalismo técnico.

- Background: `#191B20`
- Surface: `#202329`
- Surface elevated: `#292D34`
- Border: `#3A3F48`
- Text primary: `#ECEEF0`
- Text muted: `#A0A5AD`
- Accent: `#C3D477`

### 09. Sakura

Negro cereza, rosa pastel y granate. Delicado sin perder seriedad.

- Background: `#20151A`
- Surface: `#291C23`
- Surface elevated: `#36242D`
- Border: `#50333F`
- Text primary: `#F5E9ED`
- Text muted: `#BCA3AC`
- Accent: `#EE91A9`

### 10. Sovereign

Negro cálido, bronce y oro champán. Lujo discreto.

- Background: `#201B13`
- Surface: `#2B251A`
- Surface elevated: `#383020`
- Border: `#50452E`
- Text primary: `#F2EBDD`
- Text muted: `#B8AA8E`
- Accent: `#D6BD75`

## 2. Light themes

### 11. Sandstone

Arena, piedra, beige y terracota. Cálido y arquitectónico.

- Background: `#F4F1EB`
- Surface: `#EBE6DC`
- Surface elevated: `#E3DCCF`
- Border: `#D7CEBE`
- Text primary: `#332E27`
- Text muted: `#81796D`
- Accent: `#B17A50`

### 12. Porcelain

Blanco frío, gris perla y azul acero. Limpio y corporativo.

- Background: `#F3F5F8`
- Surface: `#E9EDF2`
- Surface elevated: `#DFE5ED`
- Border: `#CFD7E1`
- Text primary: `#242B36`
- Text muted: `#737F8F`
- Accent: `#6486B5`

### 13. Rosewater

Blanco rosado, gris cálido y rosa empolvado. Elegante y delicado.

- Background: `#F6F2F1`
- Surface: `#EEE6E5`
- Surface elevated: `#E6DAD9`
- Border: `#D9C9C8`
- Text primary: `#382B2E`
- Text muted: `#887579`
- Accent: `#BD8293`

### 14. Sage

Blanco natural, verde salvia y gris vegetal. Muy relajante.

- Background: `#F1F4EF`
- Surface: `#E7ECE4`
- Surface elevated: `#DDE5DA`
- Border: `#CBD7C9`
- Text primary: `#28352B`
- Text muted: `#718174`
- Accent: `#648B70`

### 15. Champagne

Marfil, champán y dorado suave. Premium y atemporal.

- Background: `#F7F4EC`
- Surface: `#EEE9DC`
- Surface elevated: `#E5DECE`
- Border: `#D7CCB7`
- Text primary: `#352F24`
- Text muted: `#827866`
- Accent: `#B39454`

## 3. Complete surface palette reference

| Theme | Background | Surface | Elevated | Border | Text | Muted | Accent |
|---|---|---|---|---|---|---|---|
| Obsidian | `#111318` | `#191C23` | `#222630` | `#303642` | `#E8EAF0` | `#929BAA` | `#78A9FF` |
| Nocturne | `#111426` | `#1A1E33` | `#242944` | `#353B5A` | `#ECEBFA` | `#A1A1BE` | `#A99BFF` |
| Nord | `#202A2C` | `#293638` | `#334346` | `#43575A` | `#E6EFEC` | `#A3B5B1` | `#8DC9BB` |
| Evergreen | `#101C19` | `#182820` | `#20352A` | `#30493A` | `#E5EEE7` | `#9DAFA2` | `#91C99B` |
| Ember | `#211C19` | `#2B231F` | `#362B25` | `#4A3930` | `#F0E7DF` | `#B8A99D` | `#D9A46F` |
| Amethyst | `#191522` | `#211B2C` | `#2C243A` | `#41344F` | `#F0EAF5` | `#B4A5C0` | `#D0A1E8` |
| Abyss | `#101C29` | `#172636` | `#1E3144` | `#30475C` | `#E4EEF5` | `#9BAFBE` | `#62C6E8` |
| Graphite | `#191B20` | `#202329` | `#292D34` | `#3A3F48` | `#ECEEF0` | `#A0A5AD` | `#C3D477` |
| Sakura | `#20151A` | `#291C23` | `#36242D` | `#50333F` | `#F5E9ED` | `#BCA3AC` | `#EE91A9` |
| Sovereign | `#201B13` | `#2B251A` | `#383020` | `#50452E` | `#F2EBDD` | `#B8AA8E` | `#D6BD75` |
| Sandstone | `#F4F1EB` | `#EBE6DC` | `#E3DCCF` | `#D7CEBE` | `#332E27` | `#81796D` | `#B17A50` |
| Porcelain | `#F3F5F8` | `#E9EDF2` | `#DFE5ED` | `#CFD7E1` | `#242B36` | `#737F8F` | `#6486B5` |
| Rosewater | `#F6F2F1` | `#EEE6E5` | `#E6DAD9` | `#D9C9C8` | `#382B2E` | `#887579` | `#BD8293` |
| Sage | `#F1F4EF` | `#E7ECE4` | `#DDE5DA` | `#CBD7C9` | `#28352B` | `#718174` | `#648B70` |
| Champagne | `#F7F4EC` | `#EEE9DC` | `#E5DECE` | `#D7CCB7` | `#352F24` | `#827866` | `#B39454` |

## 4. Recommended shared design tokens

All 17 themes (the 15 new ones plus Merlot and Linen) should use the same token structure. The actual values change per theme, but component implementations should remain shared.

| Token | Purpose |
|---|---|
| `Background` | Main application background |
| `Surface` | Panels and standard containers |
| `SurfaceElevated` | Popovers, menus and dialogs |
| `SurfaceHover` | Hover background for interactive elements |
| `Border` | Separators and component borders |
| `TextPrimary` | Main text |
| `TextSecondary` | Secondary text |
| `TextMuted` | Disabled or auxiliary text |
| `Accent` | Main theme accent |
| `AccentHover` | Accent hover state |
| `AccentSoft` | Selection and subtle highlighted surfaces |
| `FocusRing` | Keyboard focus indicator |
| `Success` | Successful operations |
| `Warning` | Warnings |
| `Error` | Errors |
| `Info` | Informational states |

Semantic colors (`Success`, `Warning`, `Error`, `Info`) should remain sufficiently consistent across themes so that status meaning is never ambiguous. Check text/background contrast for accessibility, especially in selected, disabled and hover states.

## 5. Recommended themes to highlight

- **Obsidian** — Best candidate for a professional everyday dark theme.
- **Evergreen** — Elegant alternative with a distinctive identity.
- **Nocturne** — Modern and visually distinctive.
- **Champagne** — Strong candidate for the premium light theme.

## 6. Implementation recommendation

Implement themes as interchangeable resource configurations using the application's existing WPF theme/resource infrastructure. Do not create 17 independent sets of component styles.

A theme should provide token values; shared controls, templates and layouts should consume those tokens. This ensures that improvements to a button, table, editor, dialog or notification automatically apply across every theme.

Before implementation, compare these proposed values with the existing [theme.md](theme.md) specification and current Merlot/Linen resources. Preserve the established design decisions and adapt token names or values to the real implementation where necessary.

The palette values are starting points, not proof of accessibility. Verify contrast and readability in the actual application, including SQL syntax highlighting, data grids, selection states, disabled controls and overlays.

Make sure the theme is saved so next time a user opens the app the theme is the last one they picked