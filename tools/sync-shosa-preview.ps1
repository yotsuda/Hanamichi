# Makes Hanamichi's own copy of Shosa's characters (editors\vscode\src\preview\shosa\) from Shosa's sources: what dresses VRM
# characters in a clip of `shosa clip` and poses them (Shosa's DESIGN.md 152, Hanamichi's DESIGN.md 3.3.2). The preview uses
# the part the Shosa extension gives (its dist/characters.js) when Shosa is installed; this copy is for when it is not,
# or is of another version. Run it when Shosa's preview has changed; never edit the copy by hand.
#   .\tools\sync-shosa-preview.ps1 [-Shosa C:\MyProj\Shosa]
param([string]$Shosa = (Join-Path $PSScriptRoot '..\..\Shosa'))
$ErrorActionPreference = 'Stop'
$from = Join-Path $Shosa 'editors\vscode\src\preview'
$to = Join-Path $PSScriptRoot '..\editors\vscode\src\preview\shosa'
if (-not (Test-Path (Join-Path $from 'library.js'))) { throw "No Shosa preview with library.js at $from" }
# The files library.js brings in, and what they bring in.
$files = 'library.js', 'characters.js', 'arms.js', 'clearance.js', 'face.js', 'hands.js', 'join.js', 'juggle.js', 'mic.js', 'touch.js'
New-Item -ItemType Directory -Force $to | Out-Null
Get-ChildItem $to -Filter *.js | Where-Object Name -notin $files | Remove-Item
$commit = (& git -C $Shosa log -1 --format='%h %ad' --date=short 2>$null)
foreach ($name in $files) {
    $text = [IO.File]::ReadAllText((Join-Path $from $name))
    $head = "// Copied from Shosa (editors/vscode/src/preview/$name, $commit) by tools\sync-shosa-preview.ps1: do not edit.`n"
    [IO.File]::WriteAllText((Join-Path $to $name), $head + $text)
}
"copied $($files.Count) files from Shosa $commit to $to"
