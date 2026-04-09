param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet_cli"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME | Out-Null

dotnet restore (Join-Path $root "src\Olmost.App\Olmost.App.csproj") -nologo -v:minimal
dotnet restore (Join-Path $root "tests\Olmost.Tests\Olmost.Tests.csproj") -nologo -v:minimal

dotnet build (Join-Path $root "src\Olmost.Core\Olmost.Core.csproj") -nologo --no-restore -c $Configuration
dotnet build (Join-Path $root "src\Olmost.App\Olmost.App.csproj") -nologo --no-restore -c $Configuration
dotnet build (Join-Path $root "tests\Olmost.Tests\Olmost.Tests.csproj") -nologo --no-restore -c $Configuration

Write-Host ("Build succeeded: " + (Join-Path $root ("src\Olmost.App\bin\" + $Configuration + "\net9.0-windows\Olmost.App.exe")))
