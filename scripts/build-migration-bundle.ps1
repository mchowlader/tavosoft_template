param(
    [string]$TargetRuntime = "",
    [switch]$SelfContained,
    [string]$OutputPath = "artifacts/efbundle"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $repoRoot "src\App\App.csproj"
$resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputPath)) { $OutputPath } else { Join-Path $repoRoot $OutputPath }

$outputDir = Split-Path -Parent $resolvedOutput
if (-not (Test-Path $outputDir)) {
    New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
}

$efArgs = @(
    "ef", "migrations", "bundle",
    "--project", $appProj,
    "--startup-project", $appProj,
    "--configuration", "Release",
    "--force",
    "--output", $resolvedOutput
)

if (-not [string]::IsNullOrWhiteSpace($TargetRuntime)) {
    $efArgs += @("--target-runtime", $TargetRuntime)
}

if ($SelfContained) {
    $efArgs += "--self-contained"
}

Write-Host "Building EF Core migration bundle -> $resolvedOutput"
& dotnet @efArgs

if ($LASTEXITCODE -ne 0) {
    throw "EF Core migration bundle build failed with exit code $LASTEXITCODE. Ensure dotnet-ef is installed (dotnet tool install -g dotnet-ef)."
}

Write-Host "Done. Apply in production before starting the app:"
Write-Host "  $resolvedOutput --connection `"Host=...;Port=5432;Database=...;Username=...;Password=...`""
