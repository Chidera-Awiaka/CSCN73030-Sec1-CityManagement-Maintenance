param(
    [string]$OutputDirectory = "artifacts/appservice"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$packageDirectory = [System.IO.Path]::GetFullPath((Join-Path $projectRoot $OutputDirectory))
$frontend = Join-Path $projectRoot "frontend"
$api = Join-Path $projectRoot "backend/Maintenance.Api/Maintenance.Api.csproj"

if ((Test-Path (Join-Path $packageDirectory "Data")) -or
    (Test-Path (Join-Path $packageDirectory "appsettings.Development.json"))) {
    throw "The output directory contains local data or development settings from an earlier build. Choose a new, empty output directory."
}

Push-Location $frontend
try {
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "Frontend build failed." }
} finally { Pop-Location }

dotnet publish $api --configuration Release --output $packageDirectory -p:UseAppHost=false
if ($LASTEXITCODE -ne 0) { throw "API publish failed." }
if ((Test-Path (Join-Path $packageDirectory "Data")) -or
    (Test-Path (Join-Path $packageDirectory "appsettings.Development.json"))) {
    throw "The publish output contains local data or development settings; do not deploy this package."
}

$staticRoot = Join-Path $packageDirectory "wwwroot"
New-Item -ItemType Directory -Path $staticRoot -Force | Out-Null
Copy-Item -Path (Join-Path $frontend "dist/*") -Destination $staticRoot -Recurse -Force

Write-Host "Prepared website and API in $packageDirectory"
Write-Host "This is a build package only; it has not been deployed."
