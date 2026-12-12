param(
    [string]$Out = "$PSScriptRoot\..\artifacts\extension",   # where the .vsix goes
    [switch]$SkipPublish                                     # reuse the hanamichi.exe of the last run (the extension's code changed, not the compiler)
)
# Hanamichi as a VS Code extension (editors\vscode): hanamichi-win32-x64-<version>.vsix in artifacts\extension.
# After Shosa's tools\pack-extension.ps1. One target, Windows x64.
#
# The package carries the compiler (`hanamichi`, Hanamichi.Cli) published with its own .NET runtime into a
# `server` folder, where the extension looks for it first (extension.ts, findHanamichi). So whoever
# installs it needs nothing but VS Code and, for the dance, the Shosa extension: dances are read by
# Shosa's `shosa clip` (HANAMICHI_SHOSA, the PATH, then the newest Shosa extension), songs by the lysc of
# the Lily# extension. Nothing of Shosa or Lily# is packed.
#
# The package is put together in a stage folder ($Out\stage) and packed from there, so nothing is
# written into editors\vscode but `dist`. Packages only; it installs nothing (deploy-extension.ps1)
# and publishes nothing (publish-marketplace.ps1).
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$ext = "$root\editors\vscode"
$rid = 'win-x64'
$target = 'win32-x64'

$version = (Get-Content "$ext\package.json" -Raw | ConvertFrom-Json).version
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$stage = "$Out\stage"
$server = "$stage\server"

Push-Location $ext
try {
    if (-not (Test-Path "$ext\node_modules")) {
        cmd /d /s /c "npm install < NUL"
        if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
    }
    cmd /d /s /c "npm run check < NUL"
    if ($LASTEXITCODE -ne 0) { throw 'the type check failed' }
    cmd /d /s /c "npm run build < NUL"
    if ($LASTEXITCODE -ne 0) { throw 'the build failed' }
} finally { Pop-Location }

# Everything of the stage but the compiler is made anew each time.
if (Test-Path $stage) { Get-ChildItem $stage -Force | Where-Object { $SkipPublish -eq $false -or $_.Name -ne 'server' } | Remove-Item -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
foreach ($item in 'package.json', 'README.md', 'CHANGELOG.md', 'icon.png', 'language-configuration.json', 'syntaxes') { Copy-Item "$ext\$item" $stage -Recurse }
Copy-Item "$root\LICENSE" $stage   # MIT
New-Item -ItemType Directory -Force "$stage\dist" | Out-Null
Copy-Item "$ext\dist\*" "$stage\dist" -Exclude *.map, *.packages.json
# Everything in the stage ships: an ignore file that leaves out only itself says so to vsce.
[IO.File]::WriteAllText("$stage\.vscodeignore", ".vscodeignore`n")

if (-not $SkipPublish) {
    cmd /d /s /c "dotnet publish `"$root\Hanamichi.Cli`" -c Release -r $rid --self-contained true -o `"$server`" -v q -nologo < NUL"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish Hanamichi.Cli ($rid) failed" }
    Get-ChildItem $server -Recurse -Filter *.pdb | Remove-Item
}
if (-not (Test-Path "$server\hanamichi.exe")) { throw "$server\hanamichi.exe is missing$(if ($SkipPublish) { ': run without -SkipPublish' })" }
# The third-party software in dist and server, each with its licence, and the icon's font.
& "$PSScriptRoot\third-party-notices.ps1" -Server $server -Out "$stage\THIRD-PARTY-NOTICES.txt" -Extension $ext
'{0}: server {1:F1} MB' -f $rid, ((Get-ChildItem $server -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)

# --no-dependencies: what the extension runs is already bundled into dist. package.json names the
# repository, so vsce links to it and resolves the README's links against it.
$vsix = "$Out\hanamichi-$target-$version.vsix"
Push-Location $stage
try {
    cmd /d /s /c "npx --yes @vscode/vsce@4.1.1 package --target $target --no-dependencies --out `"$vsix`" < NUL"
    if ($LASTEXITCODE -ne 0) { throw 'vsce package failed' }
} finally { Pop-Location }
Get-Item $vsix | ForEach-Object { '{0} {1:F1} MB' -f $_.Name, ($_.Length / 1MB) }
