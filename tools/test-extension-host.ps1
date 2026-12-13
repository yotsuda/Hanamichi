# Runs editors\vscode\hosttest inside a real VS Code: an unsaved edit is read and its diagnostic shown,
# the preview opens and films the shots of samples\dance.hana as an MP4. Build first: tools\build.ps1,
# then `npm install` and `npm run build` in editors\vscode.
#
#   tools\test-extension-host.ps1          the extension in editors\vscode and Shosa's: the MP4 is silent (no Lily#)
#   tools\test-extension-host.ps1 -Lily    with the Lily# extensions installed on this PC: the MP4 has the song (its voices
#                                          sung by Cantoria, with your cantoria.* settings)
#   tools\test-extension-host.ps1 -File camera-moving.hana    another file of samples\ (its name names the MP4)
#   tools\test-extension-host.ps1 -Lily -File stage\stage.hana -Minutes 20    the stage (M5): a whole song takes long to film
#   tools\test-extension-host.ps1 ... -Plan    the MP4 with the plan in its corner (to review the camera by; a film has none otherwise)
#   tools\test-extension-host.ps1 -Lily -Folder C:\MyProj\LilySharpStudio\videos\002-zunda-to-metan-dance -File stage.hana -Minutes 20
#                                          a file of another folder (copied, as samples\ is)
#
# A window of VS Code opens for a minute or so, with its own empty profile (a temp folder), so the VS Code
# you have open is not touched. The MP4 is left in out\hosttest\dance.mp4, and with ffmpeg on the PATH a
# frame of each shot beside it (shot1.png …; a moving shot also shot1a.png and shot1b.png, near its start and end).
param([switch]$Lily, [string]$File = 'dance.hana', [double]$Minutes = 4, [switch]$Plan,
    [string]$Folder = (Join-Path (Split-Path $PSScriptRoot -Parent) 'samples'))

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$extension = Join-Path $root 'editors\vscode'
$code = (Get-Command code.cmd -ErrorAction Stop).Source
$exe = Join-Path (Split-Path (Split-Path $code -Parent) -Parent) 'Code.exe'
$temp = Join-Path ([IO.Path]::GetTempPath()) "hanamichi-hosttest-$PID"
$work = Join-Path $temp 'work'
Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue   # left by a run that stopped early
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item (Join-Path $Folder '*') $work -Recurse   # a copy: the test edits the file (and undoes it)
$keep = Join-Path $root 'out\hosttest'
New-Item -ItemType Directory -Force $keep | Out-Null
$mp4 = Join-Path $keep ([IO.Path]::ChangeExtension((Split-Path $File -Leaf), '.mp4'))
Remove-Item $mp4, (Join-Path $keep 'shot*.png') -ErrorAction SilentlyContinue
if (Test-Path $mp4) { throw "$mp4 could not be replaced: is it open in a player? Close it and run again." }

$arguments = @(
    "--extensionDevelopmentPath=$extension",
    "--extensionTestsPath=$(Join-Path $extension 'hosttest\index.cjs')",
    "--user-data-dir=$(Join-Path $temp 'profile')",
    '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes')
# An extensions folder of its own, with the newest Shosa copied in (Hanamichi depends on it: package.json's
# extensionDependencies), and with -Lily the newest Lily#, its sound font, Cantoria and Suonatore (a part's sound "…" through the VST).
$extensions = Join-Path $temp 'extensions'
New-Item -ItemType Directory -Force $extensions | Out-Null
$names = @('^yotsuda\.shosa-\d')
if ($Lily) { $names += '^yotsuda\.lilysharp-\d', '^yotsuda\.lilysharp-soundfont-', '^yotsuda\.cantoria-\d', '^yotsuda\.suonatore-\d' }
foreach ($name in $names) {
    $found = Get-ChildItem (Join-Path $env:USERPROFILE '.vscode\extensions') -Directory | Where-Object Name -match $name |
        Sort-Object LastWriteTime | Select-Object -Last 1
    if ($found) { Copy-Item $found.FullName $extensions -Recurse } else { "no $name installed" }
}
$arguments += "--extensions-dir=$extensions"
# With -Lily the song's voices sing: Lily# hands them to Cantoria, which finds its singing engines by your settings.
# Only the cantoria.* settings are copied into the empty profile.
if ($Lily) {
    $mine = Join-Path $env:APPDATA 'Code\User\settings.json'
    $settings = [ordered]@{}
    if (Test-Path $mine) {
        foreach ($m in [regex]::Matches((Get-Content $mine -Raw), '"(cantoria\.[^"]+)"\s*:\s*("(?:[^"\\]|\\.)*"|true|false|-?[\d.]+)')) {
            $settings[$m.Groups[1].Value] = $m.Groups[2].Value | ConvertFrom-Json
        }
    }
    $user = Join-Path $temp 'profile\User'
    New-Item -ItemType Directory -Force $user | Out-Null
    $json = $settings | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $user 'settings.json'), $json, [Text.UTF8Encoding]::new($false))
}
$arguments += $work

$env:HANAMICHI_HOSTTEST_OUT = Join-Path $temp 'report.json'
$env:HANAMICHI_HOSTTEST_MP4 = $mp4
$env:HANAMICHI_HOSTTEST_FILE = $File
$env:HANAMICHI_HOSTTEST_SECONDS = [string][int]($Minutes * 60)
$env:HANAMICHI_HOSTTEST_PLAN = if ($Plan) { 'yes' } else { '' }
try {
    $process = Start-Process $exe -ArgumentList ($arguments | ForEach-Object { '"' + $_ + '"' }) -PassThru -Wait
    if (Test-Path $env:HANAMICHI_HOSTTEST_OUT) {
        $report = Get-Content $env:HANAMICHI_HOSTTEST_OUT -Raw | ConvertFrom-Json
        "VS Code $($report.vscode), Lily#: $($report.lily)"
        foreach ($check in $report.checks) {
            $sign = if ($check.ok) { 'ok  ' } else { 'FAIL' }
            "$sign $($check.name)"
            if (-not $check.ok) { "       " + ($check.detail | ConvertTo-Json -Depth 5 -Compress) }
        }
        foreach ($failure in $report.failures | Where-Object { $_ -like 'threw:*' }) { $failure }
        if ($report.mp4) { "MP4: $($report.mp4.size) bytes, boxes $($report.mp4.boxes -join ' '), filmed in $($report.filmSeconds) s" }
        if ($report.sound) { "sound: $($report.sound)" }
    } else {
        'FAIL no report was written (the test did not run)'
    }
    "exit code $($process.ExitCode)"

    # A frame from the middle of each shot, to look at.
    if ((Test-Path $mp4) -and (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
        $cameras = & (Join-Path $root 'Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe') cameras (Join-Path $Folder $File) | ConvertFrom-Json
        foreach ($shot in $cameras.shots) {
            $times = [ordered]@{ '' = ($shot.start + $shot.end) / 2 }
            if ($shot.frames) {
                $times['a'] = $shot.start + 0.1
                $times['b'] = $shot.end - 0.1
            }
            foreach ($suffix in $times.Keys) {
                $png = Join-Path $keep "shot$($shot.shot)$suffix.png"
                $at = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.###}', $times[$suffix])
                cmd /d /s /c "ffmpeg -v error -y -ss $at -i `"$mp4`" -frames:v 1 -vf scale=640:-2 `"$png`" < NUL"
                if (Test-Path $png) { $png }
            }
        }
        cmd /d /s /c "ffprobe -v error -show_entries stream=codec_type,codec_name,width,height,duration -of compact `"$mp4`" < NUL"
    }
} finally {
    Remove-Item Env:\HANAMICHI_HOSTTEST_OUT, Env:\HANAMICHI_HOSTTEST_MP4, Env:\HANAMICHI_HOSTTEST_FILE, Env:\HANAMICHI_HOSTTEST_SECONDS, Env:\HANAMICHI_HOSTTEST_PLAN -ErrorAction SilentlyContinue
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
