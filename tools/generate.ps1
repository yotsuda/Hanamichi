<#
.SYNOPSIS
  Generates the real picture of some shots from Hanamichi's guides with a video model in ComfyUI (DESIGN.md 7.2 の 2, 7.5),
  and puts the grey V-conte and the generated shot side by side in one MP4.
.DESCRIPTION
  1. `hanamichi guides FILE --size WxH --fps F` (the guides for every shot; only the asked shots are generated).
  2. Starts ComfyUI if nothing answers at -Server (from -ComfyRoot, or $env:HANAMICHI_COMFY, or C:\Tools\ComfyUI).
  3. For each shot: uploads shotNN\<Control>.mp4, sends tools\comfy\<Workflow>.json with the shot's prompt.json text,
     waits, downloads the frames, writes OUT\shotNN.mp4 (trimmed to the shot's frames).
  4. OUT\compare.mp4: for each shot, the grey V-conte (left, from -Storyboard, by the shot's start and end) and the
     generated shot (right), shots one after another. Without a storyboard MP4 the left is the control video.
  Hanamichi itself never generates (DESIGN.md 1.8): this is a tool on the side, to see that the guides work.
.EXAMPLE
  tools\generate.ps1 samples\talk.hana -Shots 1,2,4
.EXAMPLE
  tools\generate.ps1 samples\talk.hana -Shots 2 -Control pose -Seed 7 -Steps 30
#>
param(
    [Parameter(Mandatory, Position = 0)][string]$File,
    [int[]]$Shots,                                   # default: every shot
    # auto: depth for wide and insert shots (the set and the props are the picture), pose for medium and close-up
    # (the people are: depth's rounded volumes come out as illustration, pose leaves them real). DESIGN.md 7.5.
    [ValidateSet('auto', 'depth', 'pose', 'lines', 'mask')][string]$Control = 'auto',
    [string]$Out,                                    # default: out\gen\<name>
    [string]$Workflow = 'wan22-fun-control-5b',
    [string]$Size = '1280x704',                      # Wan2.2 5B's own size
    [int]$Fps = 24,                                  # Wan2.2 5B's own speed
    [int]$Steps = 20,
    [double]$Cfg = 5.0,
    [long]$Seed = 1,
    [string]$Ref,                                    # a picture for the look of the people and the set (ref_image)
    [string]$Prompt,                                 # words in place of the shot's prompt.json (to try a wording; one shot)
    [string]$Storyboard,                             # the grey V-conte of the whole scene (tools\test-extension-host.ps1 -File X.hana)
    [string]$Server = 'http://127.0.0.1:8188',
    [string]$ComfyRoot = $(if ($env:HANAMICHI_COMFY) { $env:HANAMICHI_COMFY } else { 'C:\Tools\ComfyUI' }),
    [switch]$KeepGuides,                             # use the guides already in OUT\guides (another seed, steps or control)
    [switch]$NoGenerate                              # only remake compare.mp4 from shots already generated
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$name = [IO.Path]::GetFileNameWithoutExtension($File)
if (-not $Out) { $Out = Join-Path $root "out\gen\$name" }
$guides = Join-Path $Out 'guides'
$Out = [IO.Path]::GetFullPath($Out)     # ffmpeg's concat list reads paths against the list's own folder
New-Item -ItemType Directory -Force $Out | Out-Null
$w, $h = $Size -split 'x' | ForEach-Object { [int]$_ }

# ---- 1. guides
$hanamichi = Join-Path $root 'Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe'
if (-not (Test-Path $hanamichi)) { dotnet build (Join-Path $root 'Hanamichi.Cli') -v q | Out-Null }
if (-not $NoGenerate -and -not $KeepGuides) {
    # only the asked shots are drawn (guides.json still lists them all); every shot when -Shots is left out.
    # (Not `if ($Shots) { $Shots } else { @($null) }`: the if hands out $null, and the loop never ran — every shot
    # was generated from the guides of an earlier run.)
    function Invoke-Guides([string[]]$more) {
        $a = @('guides', $File, '-o', $guides, '--size', $Size, '--fps', $Fps) + $more
        & $hanamichi @a 2>&1 | Where-Object { "$_" -match '^out|^\S+\\shot|error' } | ForEach-Object { "  $_" }
        if ($LASTEXITCODE -ne 0) { throw "hanamichi guides failed ($LASTEXITCODE)" }
    }
    if ($Shots) { foreach ($n in $Shots) { Invoke-Guides @('--shot', $n) } } else { Invoke-Guides @() }
}
$index = Get-Content (Join-Path $guides 'guides.json') -Raw | ConvertFrom-Json
$allShots = @($index.shots | ForEach-Object { [int]$_.shot })
if (-not $Shots) { $Shots = $allShots }

function Get-Shot([int]$n) { Get-Content (Join-Path $guides ('shot{0:D2}\prompt.json' -f $n)) -Raw | ConvertFrom-Json }

# ---- 2. ComfyUI
function Test-Comfy { try { Invoke-RestMethod "$Server/system_stats" -TimeoutSec 3 | Out-Null; $true } catch { $false } }
if (-not $NoGenerate -and -not (Test-Comfy)) {
    $py = Join-Path $ComfyRoot '.venv\Scripts\python.exe'
    if (-not (Test-Path $py)) { throw "No ComfyUI at $Server and none at $ComfyRoot (set -ComfyRoot or HANAMICHI_COMFY)." }
    $port = ([uri]$Server).Port
    Write-Host "Starting ComfyUI ($ComfyRoot, port $port); its log is $ComfyRoot\comfy.log"
    Start-Process $py -ArgumentList @('main.py', '--port', $port, '--disable-auto-launch') -WorkingDirectory $ComfyRoot `
        -RedirectStandardOutput "$ComfyRoot\comfy.log" -RedirectStandardError "$ComfyRoot\comfy.err" -WindowStyle Hidden   # not -NoNewWindow: sharing this console, the caller's console never came back
    $t = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Comfy)) {
        if ($t.Elapsed.TotalSeconds -gt 180) { throw "ComfyUI did not answer in 180 s; see $ComfyRoot\comfy.err" }
        Start-Sleep 2
    }
}

function Send-Upload([string]$path, [string]$as) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) $as
    Copy-Item $path $tmp -Force
    try {
        $r = Invoke-RestMethod "$Server/upload/image" -Method Post -Form @{ image = Get-Item $tmp; type = 'input'; overwrite = 'true' }
    } finally { Remove-Item $tmp -ErrorAction SilentlyContinue }
    if ($r.subfolder) { "$($r.subfolder)/$($r.name)" } else { $r.name }
}

# ---- 3. generate
$template = Get-Content (Join-Path $PSScriptRoot "comfy\$Workflow.json") -Raw
$refName = if ($Ref -and -not $NoGenerate) { Send-Upload (Resolve-Path $Ref) ("hanamichi_{0}_ref{1}" -f $name, [IO.Path]::GetExtension($Ref)) }

foreach ($n in $Shots) {
    if ($NoGenerate) { break }
    $s = Get-Shot $n
    $tag = 'shot{0:D2}' -f $n
    $kind = if ($Control -ne 'auto') { $Control } elseif ($s.camera -match '^(medium shot|close-up)') { 'pose' } else { 'depth' }
    $frames = [int]$s.frames
    $length = [int]([math]::Ceiling(($frames - 1) / 4) * 4 + 1)    # the model takes 4k+1 frames
    # the control video must be as long as the model's frames: one frame short leaves the last latent frame (4 frames)
    # without control and the end of the shot melts into a blur. The last frame is held.
    $padded = Join-Path $Out "$tag.$kind.mp4"
    ffmpeg -v error -y -i (Join-Path $guides "$tag\$kind.mp4") -vf "tpad=stop_mode=clone:stop=$($length - $frames)" -c:v libx264 -crf 10 -pix_fmt yuv420p $padded
    $controlFile = Send-Upload $padded "hanamichi_${name}_${tag}_$kind.mp4"

    $wf = $template | ConvertFrom-Json -AsHashtable
    if ($Prompt) { $s.prompt = $Prompt }
    $wf['4'].inputs.text = $s.prompt
    if ($s.avoid) { $wf['5'].inputs.text += ', ' + ($s.avoid -join ', ') }   # what is not in the picture (a window behind a wall)
    $wf['6'].inputs.file = $controlFile
    $wf['8'].inputs.width = $w; $wf['8'].inputs.height = $h; $wf['8'].inputs.length = $length
    $wf['10'].inputs.seed = $Seed; $wf['10'].inputs.steps = $Steps; $wf['10'].inputs.cfg = $Cfg
    $wf['12'].inputs.filename_prefix = "hanamichi/${name}_$tag"
    if ($refName) {
        $wf['13'] = @{ class_type = 'LoadImage'; inputs = @{ image = $refName } }
        $wf['8'].inputs.ref_image = @('13', 0)
    }

    Write-Host ("{0}: {1} frames ({2} to the model), {3}, seed {4}, {5} steps" -f $tag, $frames, $length, $kind, $Seed, $Steps)
    $body = @{ prompt = $wf; client_id = 'hanamichi-generate' } | ConvertTo-Json -Depth 20
    $id = (Invoke-RestMethod "$Server/prompt" -Method Post -ContentType 'application/json; charset=utf-8' `
            -Body ([Text.Encoding]::UTF8.GetBytes($body))).prompt_id
    $t = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep 5
        $hist = Invoke-RestMethod "$Server/history/$id"
        $entry = $hist.$id
    } until ($entry -and $entry.status.completed -or $entry.status.status_str -eq 'error')
    if ($entry.status.status_str -eq 'error') {
        $msg = $entry.status.messages | Where-Object { $_[0] -eq 'execution_error' } | ForEach-Object { $_[1].exception_message }
        throw "$tag failed in ComfyUI: $msg"
    }
    Write-Host ("{0}: done in {1:N0} s" -f $tag, $t.Elapsed.TotalSeconds)

    $dir = Join-Path $Out "$tag.frames"
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $dir | Out-Null
    $i = 0
    foreach ($img in $entry.outputs.'12'.images) {
        $i++
        $q = "filename=$([uri]::EscapeDataString($img.filename))&subfolder=$([uri]::EscapeDataString($img.subfolder))&type=$($img.type)"
        Invoke-WebRequest "$Server/view?$q" -OutFile (Join-Path $dir ('{0:D4}.png' -f $i))
    }
    ffmpeg -v error -y -framerate $Fps -i (Join-Path $dir '%04d.png') -frames:v $frames -c:v libx264 -crf 16 -pix_fmt yuv420p (Join-Path $Out "$tag.mp4")
    @{ shot = $n; control = $kind; seed = $Seed; steps = $Steps; cfg = $Cfg; workflow = $Workflow; ref = $Ref; prompt = $s.prompt } |
        ConvertTo-Json | Set-Content (Join-Path $Out "$tag.json") -Encoding utf8
}

# ---- 4. compare.mp4: grey V-conte | generated
if (-not $Storyboard) {
    $guess = Join-Path $root "out\hosttest\$name.mp4"
    if (Test-Path $guess) { $Storyboard = $guess }
}
$font = 'C\:/Windows/Fonts/arial.ttf'
$label = "fontfile='$font':fontsize=28:fontcolor=white:box=1:boxcolor=black@0.5:boxborderw=8:x=16:y=16"
$parts = @()
foreach ($n in $allShots) {          # every shot generated so far, not only this run's
    $tag = 'shot{0:D2}' -f $n
    $gen = Join-Path $Out "$tag.mp4"
    if (-not (Test-Path $gen)) { continue }
    $s = Get-Shot $n
    $part = Join-Path $Out "$tag.compare.mp4"
    if ($Storyboard) {
        $left = @('-ss', $s.start, '-t', $s.seconds, '-i', $Storyboard)
        $leftName = 'Hanamichi V-conte'
    } else {
        $kind = (Get-Content (Join-Path $Out "$tag.json") -Raw | ConvertFrom-Json).control
        $left = @('-i', (Join-Path $guides "$tag\$kind.mp4"))
        $leftName = "Hanamichi guide ($kind)"
    }
    $f = "[0:v]fps=$Fps,scale=${w}:-2,crop=${w}:${h},drawtext=text='$tag  $leftName':$label[a];" +
         "[1:v]scale=${w}:${h},drawtext=text='generated (Wan2.2 Fun 5B Control, $((Get-Content (Join-Path $Out "$tag.json") -Raw | ConvertFrom-Json).control))':$label[b];" +
         "[a][b]hstack=inputs=2,format=yuv420p[v]"
    ffmpeg -v error -y @left -i $gen -filter_complex $f -map '[v]' -frames:v ([int]$s.frames) -r $Fps -c:v libx264 -crf 18 $part
    $parts += $part
}
if ($parts) {
    $list = Join-Path $Out 'compare.txt'
    $parts | ForEach-Object { "file '$($_ -replace '\\', '/')'" } | Set-Content $list -Encoding utf8NoBOM
    ffmpeg -v error -y -f concat -safe 0 -i $list -c copy (Join-Path $Out 'compare.mp4')
    Write-Host "$(Join-Path $Out 'compare.mp4')"
}
