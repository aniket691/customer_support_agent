$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

dotnet test tests/SupportAgent.Domain.Tests/SupportAgent.Domain.Tests.csproj --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet test tests/SupportAgent.API.Tests/SupportAgent.API.Tests.csproj --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Push-Location client
npx ng test --watch=false
$code = $LASTEXITCODE
Pop-Location
exit $code
