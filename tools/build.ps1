param(
    [string]$Configuration = 'Debug',   # Debug or Release
    [switch]$NoTest,                    # build only: skip the tests and the check of the sample
    [switch]$Publish,                   # also publish bamen.exe self-contained for win-x64 into -Out
    [string]$Out = "$PSScriptRoot\..\out\cli"
)
# Builds the solution (Bamen.slnx), runs the tests, then `bamen check` on samples\dance.bamen,
# samples\camera-moving.bamen, samples\line.bamen, samples\talk.bamen, samples\sit.bamen and samples\stage\stage.bamen (and their cameras, sheets and plans into out\sample): the samples
# is read through `shosa clip` (BAMEN_SHOSA, the PATH, then the Shosa extension for VS Code), so this also
# says whether a shosa is found. With -Publish, bamen.exe goes to out\cli. Publishes nothing anywhere else.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$Out = [IO.Path]::GetFullPath($Out)

"building ($Configuration)"
cmd /d /s /c "dotnet build `"$root\Bamen.slnx`" -c $Configuration -v q -nologo < NUL"
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

if (-not $NoTest) {
    "testing"
    cmd /d /s /c "dotnet test `"$root\Bamen.slnx`" -c $Configuration --no-build -v q -nologo < NUL"
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }
    # The preview's own numbers (the backdrop's direction), when the extension's packages are there.
    if (Test-Path "$root\editors\vscode\node_modules\three") {
        Push-Location "$root\editors\vscode"
        try { cmd /d /s /c "npm test --silent < NUL" } finally { Pop-Location }
        if ($LASTEXITCODE -ne 0) { throw "npm test (editors\vscode) failed" }
    }

    # The whole way through, with the real shosa: the samples have no errors.
    $bamen = "$root\Bamen.Cli\bin\$Configuration\net10.0\bamen.exe"
    $sample = "$root\out\sample"
    New-Item -ItemType Directory -Force $sample | Out-Null
    foreach ($name in 'dance', 'camera-moving', 'line', 'talk', 'sit', 'stage\stage') {
        "checking samples\$name.bamen"
        & $bamen check "$root\samples\$name.bamen"
        if ($LASTEXITCODE -ne 0) { throw "bamen check samples\$name.bamen failed (exit $LASTEXITCODE)" }
        # Its cameras and its sheet, into out\sample, to look at.
        & $bamen cameras "$root\samples\$name.bamen" -o "$sample\$(Split-Path $name -Leaf).cameras.json"
        if ($LASTEXITCODE -ne 0) { throw "bamen cameras samples\$name.bamen failed (exit $LASTEXITCODE)" }
        & $bamen sheet "$root\samples\$name.bamen" -o "$sample\$(Split-Path $name -Leaf).png"
        if ($LASTEXITCODE -ne 0) { throw "bamen sheet samples\$name.bamen failed (exit $LASTEXITCODE)" }
        & $bamen plan "$root\samples\$name.bamen" -o "$sample\$(Split-Path $name -Leaf).plan.png"
        if ($LASTEXITCODE -ne 0) { throw "bamen plan samples\$name.bamen failed (exit $LASTEXITCODE)" }
    }
    # The guides for a video model (M4), one shot small, to look at: out\sample\talk.guides.
    & $bamen guides "$root\samples\talk.bamen" -o "$sample\talk.guides" --size 416x240 --shot 4
    if ($LASTEXITCODE -ne 0) { throw "bamen guides samples\talk.bamen failed (exit $LASTEXITCODE)" }
}

if ($Publish) {
    if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
    "publishing bamen.exe into $Out"
    cmd /d /s /c "dotnet publish `"$root\Bamen.Cli`" -c Release -r win-x64 --self-contained -o `"$Out`" -v q -nologo < NUL"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
    Get-ChildItem $Out -Filter *.pdb | Remove-Item
    $size = (Get-ChildItem $Out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    "  {0:F1} MB" -f $size
}
"done"
