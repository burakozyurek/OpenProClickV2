param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptDir

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "Could not locate built-in .NET Framework csc.exe compiler." }

if ([string]::IsNullOrEmpty($OutDir)) {
    $OutDir = Join-Path $repoRoot "dist"
} elseif (-not [System.IO.Path]::IsPathRooted($OutDir)) {
    $OutDir = Join-Path $PWD.Path $OutDir
}
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

$ico = Join-Path $repoRoot "assets\icons\app.ico"
$png256 = Join-Path $repoRoot "assets\icons\icon-256.png"
$readme = Join-Path $repoRoot "README.md"
$appCs = Join-Path $scriptDir "OpenProClickV2.cs"
$setupCs = Join-Path $scriptDir "WindowsSetup.cs"
$appExe = Join-Path $OutDir "OpenProClickV2.exe"
$setupExe = Join-Path $OutDir "OpenProClickV2-Setup-win-x64.exe"

& $csc /nologo /target:winexe /optimize+ `
    /win32icon:$ico `
    /resource:"$png256,OpenProClickV2.icon256.png" `
    /out:$appExe `
    /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll `
    $appCs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile OpenProClickV2.exe" }

& $csc /nologo /target:winexe /optimize+ `
    /win32icon:$ico `
    /resource:"$png256,OpenProClickV2.icon256.png" `
    /resource:"$appExe,OpenProClickV2.payload.exe" `
    /resource:"$readme,OpenProClickV2.readme.md" `
    /out:$setupExe `
    /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll `
    $setupCs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile OpenProClickV2-Setup-win-x64.exe" }

Write-Host ("Built: {0} ({1} KB)" -f $appExe, [int][Math]::Round((Get-Item $appExe).Length / 1KB))
Write-Host ("Built: {0} ({1} KB)" -f $setupExe, [int][Math]::Round((Get-Item $setupExe).Length / 1KB))
