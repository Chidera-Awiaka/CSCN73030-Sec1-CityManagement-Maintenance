param(
    [string]$OutputDirectory = "artifacts/appservice"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$packageDirectory = [System.IO.Path]::GetFullPath((Join-Path $projectRoot $OutputDirectory))
$frontend = Join-Path $projectRoot "frontend"
$api = Join-Path $projectRoot "backend/Maintenance.Api/Maintenance.Api.csproj"

Push-Location $frontend
try {
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "Frontend build failed." }
} finally { Pop-Location }

dotnet publish $api --configuration Release --output $packageDirectory -p:UseAppHost=false
if ($LASTEXITCODE -ne 0) { throw "API publish failed." }

$staticRoot = Join-Path $packageDirectory "wwwroot"
New-Item -ItemType Directory -Path $staticRoot -Force | Out-Null
Copy-Item -Path (Join-Path $frontend "dist/*") -Destination $staticRoot -Recurse -Force

Write-Host "Prepared website and API in $packageDirectory"
Write-Host "This is a build package only; it has not been deployed."
