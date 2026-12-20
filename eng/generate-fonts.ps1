<#
.SYNOPSIS
    Builds the five static Google Sans Flex faces that Cinder embeds.

.EXAMPLE
    ./eng/generate-fonts.ps1 -Python python
#>
param([string] $Python = 'python')

$ErrorActionPreference = 'Stop'
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) 'third_party/fonts/google-sans-flex'
@'
from pathlib import Path
import sys

from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

folder = Path(sys.argv[1])
source = folder / 'source' / 'GoogleSansFlex-Variable.ttf'
weights = {400: 'Regular', 500: 'Medium', 600: 'SemiBold'}
families = [('Google Sans Flex', 14, (400, 500, 600)), ('Google Sans Flex Display', 36, (500, 600))]

for family, optical_size, family_weights in families:
    for weight in family_weights:
        style = weights[weight]
        with TTFont(source, recalcTimestamp=False) as font:
            instantiateVariableFont(font, {'opsz': optical_size, 'wght': weight}, inplace=True, static=True)
            # DirectWrite appends the STAT optical-size label to the WPF family even after instancing.
            del font['STAT']

            postscript_name = family.replace(' ', '') + '-' + style
            names = font['name']
            # WPF groups faces by typographic family; legacy Windows family names distinguish heavier faces.
            for name_id, value in {
                1: family if weight == 400 else f'{family} {style}',
                2: 'Regular',
                3: f'{names.getDebugName(5)};GOOG;{postscript_name}',
                4: f'{family} {style}',
                6: postscript_name,
                16: family,
                17: style,
            }.items():
                names.setName(value, name_id, 3, 1, 0x409)

            font.save(folder / (postscript_name + '.ttf'))
            print(f'Wrote {postscript_name}.ttf')
'@ | & $Python - $folder
exit $LASTEXITCODE
