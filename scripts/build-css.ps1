param(
    [switch]$Watch
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$tailwindExe = Join-Path $repoRoot "tools\tailwindcss.exe"
$inputCss = Join-Path $repoRoot "src\App\Styles\input.css"
$outputCss = Join-Path $repoRoot "src\App\wwwroot\css\app.css"

if (-not (Test-Path $tailwindExe)) {
    throw "Tailwind CSS CLI not found at '$tailwindExe'. Download the official standalone v4 CLI binary into tools\tailwindcss.exe first."
}

$outputDir = Split-Path -Parent $outputCss
if (-not (Test-Path $outputDir)) {
    New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
}

if ($Watch) {
    & $tailwindExe -i $inputCss -o $outputCss --watch
}
else {
    & $tailwindExe -i $inputCss -o $outputCss --minify
}

if ($LASTEXITCODE -ne 0) {
    throw "Tailwind CSS build failed with exit code $LASTEXITCODE."
}
