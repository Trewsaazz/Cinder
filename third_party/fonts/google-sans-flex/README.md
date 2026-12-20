# Google Sans Flex

Google Fonts distributes this family under the [SIL Open Font License 1.1](OFL.txt). FireStudio
embeds three static interface faces at optical size 14 and two display faces at optical size 36.
Width, roundness and slant use the source defaults. WPF loads the faces as `Google Sans Flex` and
`Google Sans Flex Display`.

The vendored [variable font and licence](https://github.com/google/fonts/tree/fa826bb2a3e26df8c1bee99351fc0d039aeed7d2/ofl/googlesansflex)
are from Google Fonts, version `5.000;[cedf1e9]`. The source font's SHA-256 is
`A9AC770798857D5E8AC593CED42B22E40A7C08CEC98319F92B0ECCC2783A77BA`.

Regenerate the static TTFs with `./eng/generate-fonts.ps1`. The script expects Python on `PATH`
with fontTools 4.61.1. Use `-Python` to point to a virtual environment. The variable source under
`source/` is kept for regeneration and the build embeds only the static faces.
