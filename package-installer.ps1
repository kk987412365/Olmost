param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [ValidateSet("win-x64")]
    [string]$RuntimeIdentifier = "win-x64",

    [ValidateSet("None", "Base", "Small", "Medium")]
    [string]$ModelVariant = "Base",

    [string]$Version = "0.1.0",

    [string]$VcRedistPath = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet_cli"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME | Out-Null

$artifactsRoot = Join-Path $root "artifacts"
$publishRoot = Join-Path $artifactsRoot ("publish\" + $RuntimeIdentifier)
$installerRoot = Join-Path $artifactsRoot "installer"
$supportRoot = Join-Path $publishRoot "support"
$licenseMarkdownPath = Join-Path $root "license.md"
$licenseTextPath = Join-Path $installerRoot "license.txt"
$innoScriptPath = Join-Path $installerRoot "Olmost.iss"
$installerBaseName = "Olmost_Setup_" + $RuntimeIdentifier + "_" + $ModelVariant.ToLowerInvariant()
$innoCompiler = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"

function Invoke-DotNet {
    param([string[]]$Arguments)

    & dotnet @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed: dotnet $($Arguments -join ' ')"
    }
}

function Reset-Directory {
    param([string]$PathToReset)

    if ([string]::IsNullOrWhiteSpace($PathToReset)) {
        throw "PathToReset is required."
    }

    $resolved = [System.IO.Path]::GetFullPath($PathToReset)
    $workspaceRoot = [System.IO.Path]::GetFullPath($root)

    if (-not $resolved.StartsWith($workspaceRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to reset a directory outside the workspace: $resolved"
    }

    if (Test-Path $resolved) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $resolved | Out-Null
}

Reset-Directory -PathToReset $publishRoot
Reset-Directory -PathToReset $installerRoot

Invoke-DotNet -Arguments @(
    "restore",
    (Join-Path $root "src\Olmost.App\Olmost.App.csproj"),
    "-r", $RuntimeIdentifier,
    "-nologo",
    "-v:minimal"
)

Invoke-DotNet -Arguments @(
    "publish",
    (Join-Path $root "src\Olmost.App\Olmost.App.csproj"),
    "-c", $Configuration,
    "-r", $RuntimeIdentifier,
    "--self-contained", "true",
    "--no-restore",
    "-p:PublishSingleFile=false",
    "-p:PublishReadyToRun=false",
    "-o", $publishRoot
)

$modelMap = @{
    Base = "ggml-base.bin"
    Small = "ggml-small.bin"
    Medium = "ggml-medium.bin"
}

if ($ModelVariant -ne "None") {
    $modelName = $modelMap[$ModelVariant]
    $modelSource = Join-Path $root ("models\" + $modelName)

    if (-not (Test-Path $modelSource)) {
        throw "Model file not found: $modelSource"
    }

    $publishModelDirectory = Join-Path $publishRoot "models"
    New-Item -ItemType Directory -Force -Path $publishModelDirectory | Out-Null
    Copy-Item -LiteralPath $modelSource -Destination (Join-Path $publishModelDirectory $modelName) -Force
}

if (Test-Path $licenseMarkdownPath) {
    Copy-Item -LiteralPath $licenseMarkdownPath -Destination (Join-Path $publishRoot "license.md") -Force
    Set-Content -LiteralPath $licenseTextPath -Value (Get-Content -LiteralPath $licenseMarkdownPath -Raw) -Encoding UTF8
}
else {
    Set-Content -LiteralPath $licenseTextPath -Value "Olmost license.md was not found." -Encoding UTF8
}

$vcRedistRunLine = ""
if (-not [string]::IsNullOrWhiteSpace($VcRedistPath)) {
    $resolvedVcRedistPath = [System.IO.Path]::GetFullPath($VcRedistPath)
    if (-not (Test-Path $resolvedVcRedistPath)) {
        throw "VC++ redistributable not found: $resolvedVcRedistPath"
    }

    New-Item -ItemType Directory -Force -Path $supportRoot | Out-Null
    Copy-Item -LiteralPath $resolvedVcRedistPath -Destination (Join-Path $supportRoot "VC_redist.x64.exe") -Force
    $vcRedistRunLine = 'Filename: "{app}\support\VC_redist.x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installing Microsoft Visual C++ Runtime..."; Flags: waituntilterminated skipifdoesntexist'
}

$publishRootForInno = $publishRoot.Replace('\', '\\')
$installerRootForInno = $installerRoot.Replace('\', '\\')
$licenseTextPathForInno = $licenseTextPath.Replace('\', '\\')
$appExeForInno = (Join-Path $publishRoot "Olmost.App.exe").Replace('\', '\\')

$innoScript = @"
[Setup]
AppId={{8A4D1E0E-5AF8-4C6D-B5CC-CB98170C6F9E}}
AppName=Olmost
AppVersion=$Version
AppPublisher=Olmost
DefaultDirName={autopf}\Olmost
DefaultGroupName=Olmost
UninstallDisplayIcon=$appExeForInno
OutputDir=$installerRootForInno
OutputBaseFilename=$installerBaseName
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
LicenseFile=$licenseTextPathForInno

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "$publishRootForInno\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Olmost"; Filename: "{app}\Olmost.App.exe"
Name: "{autodesktop}\Olmost"; Filename: "{app}\Olmost.App.exe"; Tasks: desktopicon

[Run]
$vcRedistRunLine
Filename: "{app}\Olmost.App.exe"; Description: "Launch Olmost"; Flags: nowait postinstall skipifsilent
"@

Set-Content -LiteralPath $innoScriptPath -Value $innoScript -Encoding UTF8

if (Test-Path $innoCompiler) {
    & $innoCompiler $innoScriptPath
    Write-Host ("Installer created: " + (Join-Path $installerRoot ($installerBaseName + ".exe")))
}
else {
    Write-Warning "Inno Setup 6 was not found on this machine, so only the self-contained publish folder and .iss script were generated."
    Write-Host ("Publish folder: " + $publishRoot)
    Write-Host ("Inno script: " + $innoScriptPath)
}
