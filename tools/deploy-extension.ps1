param(
    [string]$Code,          # the VS Code CLI (code.cmd); found on the PATH or in the user install when not given
    [switch]$NoPack,        # install the .vsix already in artifacts\extension instead of packing it again
    [switch]$SkipPublish,   # pack, but reuse the hanamichi.exe of the last run (the extension's code changed, not the compiler)
    [string]$Out = "$PSScriptRoot\..\artifacts\extension"
)
# Deploys Hanamichi to THIS PC's VS Code, Windows x64, without closing VS Code: packs it
# (pack-extension.ps1) and installs the .vsix over the earlier one. Then one "Developer: Reload
# Window" in each window loads the new extension. Never publishes. After Shosa's deploy-extension.ps1.
#
# The .vsix is chosen by name, hanamichi-win32-x64-<version>.vsix with the version from
# editors\vscode\package.json, never "the newest file".
#
# Hanamichi has no language server: the extension runs hanamichi.exe for each reading of a file. A preview
# reading at the moment of the install holds the program, so when the install is refused the
# installed hanamichi.exe is stopped and the install tried again.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."

if (-not $NoPack) {
    & "$PSScriptRoot\pack-extension.ps1" -Out $Out -SkipPublish:$SkipPublish
}
$version = (Get-Content "$root\editors\vscode\package.json" -Raw | ConvertFrom-Json).version
$vsix = Get-Item (Join-Path $Out "hanamichi-win32-x64-$version.vsix") -ErrorAction SilentlyContinue
if (-not $vsix) { throw "no hanamichi-win32-x64-$version.vsix in ${Out}: run without -NoPack" }

if (-not $Code) {
    $Code = (Get-Command code.cmd -ErrorAction SilentlyContinue).Source
    if (-not $Code) { $Code = "$env:LOCALAPPDATA\Programs\Microsoft VS Code\bin\code.cmd" }
}
if (-not (Test-Path $Code)) { throw "no VS Code CLI at ${Code}: pass -Code <path to code.cmd>" }

$extensions = "$env:USERPROFILE\.vscode\extensions"
function Stop-InstalledHanamichi {
    $running = @(Get-Process hanamichi -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith("$extensions\yotsuda.hanamichi", [StringComparison]::OrdinalIgnoreCase) })
    foreach ($process in $running) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
    return $running | ForEach-Object { "$($_.ProcessName)($($_.Id))" }
}

# The CLI writes a Node DeprecationWarning to stderr on every run: it runs through cmd with stderr
# merged, and its exit code is the verdict.
function Install-Vsix {
    $said = cmd /d /s /c "`"$Code`" --install-extension `"$($vsix.FullName)`" --force < NUL 2>&1" | Where-Object { $_ -notmatch 'DeprecationWarning|--trace-deprecation' }
    return [pscustomobject]@{ Ok = $LASTEXITCODE -eq 0 -and ($said -match 'successfully installed'); Said = $said }
}

"installing {0} with {1}" -f $vsix.Name, $Code
$result = Install-Vsix
for ($round = 0; -not $result.Ok -and $round -lt 3; $round++) {
    $stopped = Stop-InstalledHanamichi
    if ($stopped) { "stopped the running hanamichi: $($stopped -join ', ')" } elseif ($round -gt 0) { break }
    Start-Sleep -Milliseconds 700
    $result = Install-Vsix
}
$result.Said | ForEach-Object { "  $_" }
if (-not $result.Ok) { throw 'code --install-extension failed' }

# What landed: the folder, its platform, its program.
$dir = Get-ChildItem $extensions -Directory -Filter "yotsuda.hanamichi-$version*" | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $dir) { throw "no yotsuda.hanamichi-$version folder under $extensions after the install" }
$manifest = Get-Content (Join-Path $dir.FullName '.vsixmanifest') -Raw
$platform = if ($manifest -match 'TargetPlatform="([^"]+)"') { $Matches[1] } else { '(none)' }
$program = Join-Path $dir.FullName 'server\hanamichi.exe'
if ($platform -ne 'win32-x64' -or -not (Test-Path $program)) { throw "the installed extension is $($dir.Name) for ${platform}: not the Windows package, or without its hanamichi.exe" }
$packed = "$Out\stage\server\hanamichi.dll"
$installed = Join-Path $dir.FullName 'server\hanamichi.dll'
if ((Test-Path $packed) -and (Get-FileHash $packed).Hash -ne (Get-FileHash $installed).Hash) { throw "$installed is not the one that was just packed: the install did not replace it" }
"installed {0} ({1}), hanamichi {2:yyyy-MM-dd HH:mm}" -f $dir.Name, $platform, (Get-Item $installed).LastWriteTime

# The name under the extension's title: VS Code shows the publisher's display name from the Marketplace,
# and an extension not published there gets only "yotsuda". As Shosa's script does, the display name is
# written into the record of what is installed (extensions.json), anew after each install.
$record = Join-Path $extensions 'extensions.json'
if (Test-Path $record) {
    $entries = Get-Content $record -Raw | ConvertFrom-Json
    $entry = $entries | Where-Object { $_.identifier.id -eq 'yotsuda.hanamichi' } | Select-Object -Last 1
    if ($entry -and $entry.metadata) {
        $entry.metadata | Add-Member -NotePropertyName publisherDisplayName -NotePropertyValue 'Yoshifumi Tsuda' -Force
        [IO.File]::WriteAllText($record, (ConvertTo-Json -InputObject @($entries) -Depth 20 -Compress), [Text.UTF8Encoding]::new($false))
        '  yotsuda.hanamichi shown as by Yoshifumi Tsuda'
    } else { "  (no entry for yotsuda.hanamichi in ${record}: its publisher is shown as yotsuda)" }
}
cmd /d /s /c "`"$Code`" --list-extensions --show-versions < NUL 2>&1" | Select-String '^yotsuda\.hana' | ForEach-Object { "  $_" }
'done: in each VS Code window, Developer: Reload Window loads the new extension (VS Code itself need not be closed)'
