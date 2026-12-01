$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "publish"
$ui = Join-Path $root "publish-ui"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $ui) { Remove-Item $ui -Recurse -Force }

dotnet publish (Join-Path $root "frontend\RLCoach.Frontend.csproj") -c Release -o $ui
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet publish (Join-Path $root "backend\backend.csproj") -c Release -r win-x64 --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $ui "wwwroot") (Join-Path $out "wwwroot") -Recurse
Remove-Item $ui -Recurse -Force

Write-Host "Packaged to $out"
Write-Host "Send that folder. Recipients run BailScale.exe."
Write-Host "It includes the coaching model and does not include your replay library."
