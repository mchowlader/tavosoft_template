param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern("^[A-Za-z][A-Za-z0-9_]*$")]
    [string]$ProjectName,

    [Parameter(Mandatory = $true)]
    [string]$DestinationPath
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$resolvedDest = [System.IO.Path]::GetFullPath($DestinationPath)
$slug = $ProjectName.ToLowerInvariant()

if ((Test-Path $resolvedDest) -and ((Get-ChildItem -Path $resolvedDest -Force | Measure-Object).Count -gt 0)) {
    throw "Destination path '$resolvedDest' already exists and is not empty."
}

New-Item -ItemType Directory -Force -Path $resolvedDest | Out-Null

$excludedDirs = @(".git", ".vs", "bin", "obj", "artifacts", "logs", "TestResults")
$excludedRelPaths = @("src\App\wwwroot\uploads")

Get-ChildItem -Path $repoRoot -Recurse -Force | ForEach-Object {
    $relPath = $_.FullName.Substring($repoRoot.Length).TrimStart('\')
    $parts = $relPath.Split('\')

    foreach ($dir in $excludedDirs) {
        if ($parts -contains $dir) {
            return
        }
    }

    foreach ($relEx in $excludedRelPaths) {
        if ($relPath.StartsWith($relEx, [System.StringComparison]::OrdinalIgnoreCase)) {
            return
        }
    }

    if ($relPath -ieq ".env") {
        return
    }

    $targetRelPath = $relPath.Replace("TavoSoft", $ProjectName)
    $targetPath = Join-Path $resolvedDest $targetRelPath

    if ($_.PSIsContainer) {
        New-Item -ItemType Directory -Force -Path $targetPath | Out-Null
    }
    else {
        $parentDir = Split-Path -Parent $targetPath
        if (-not (Test-Path $parentDir)) {
            New-Item -ItemType Directory -Force -Path $parentDir | Out-Null
        }
        Copy-Item -Path $_.FullName -Destination $targetPath -Force
    }
}

$textExtensions = @(
    ".cs", ".csproj", ".slnx", ".cshtml", ".json", ".yml", ".yaml",
    ".md", ".ps1", ".css", ".js", ".props", ".example", ".editorconfig", ".resx"
)
$newSecretsGuid = [Guid]::NewGuid().ToString()

Get-ChildItem -Path $resolvedDest -Recurse -File -Force | ForEach-Object {
    $ext = $_.Extension.ToLowerInvariant()
    $name = $_.Name
    if (($textExtensions -contains $ext) -or ($name -in @("Dockerfile", ".dockerignore", ".gitignore"))) {
        $content = [System.IO.File]::ReadAllText($_.FullName)
        $updated = $content.Replace("TavoSoft", $ProjectName).Replace("tavosoft", $slug).Replace("7b0f6c1e-3a52-4d8e-9a14-5e2f8c6d1b90", $newSecretsGuid)
        if ($updated -ne $content) {
            [System.IO.File]::WriteAllText($_.FullName, $updated, [System.Text.UTF8Encoding]::new($false))
        }
    }
}

Write-Host "Initialized client project '$ProjectName' at: $resolvedDest"
Write-Host "Next steps:"
Write-Host "  1. cd `"$resolvedDest`""
Write-Host "  2. git init"
Write-Host "  3. dotnet restore $ProjectName.slnx"
Write-Host "  4. dotnet build $ProjectName.slnx -c Release"
