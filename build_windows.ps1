param(
    [string]$OutDir = "."
)

$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    throw "Could not locate built-in .NET Framework csc.exe compiler."
}

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$appExe = Join-Path $OutDir "OpenProClickV2.exe"
$legacyExe = Join-Path $OutDir "RazerProClickV2Tray.exe"
$setupExe = Join-Path $OutDir "OpenProClickV2-Setup-win-x64.exe"

Write-Host "Building OpenProClickV2.exe..."
& $csc /nologo /target:winexe /optimize+ `
    /win32icon:assets\icons\app.ico `
    /resource:assets\icons\icon-256.png,OpenProClickV2.icon256.png `
    /out:$appExe `
    /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll `
    RazerProClickV2Tray.cs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile OpenProClickV2.exe" }

if ((Resolve-Path $OutDir).Path -eq $PWD.Path) {
    Copy-Item $appExe $legacyExe -Force
}

Write-Host "Building OpenProClickV2-Setup-win-x64.exe..."
& $csc /nologo /target:winexe /optimize+ `
    /win32icon:assets\icons\app.ico `
    /resource:assets\icons\icon-256.png,OpenProClickV2.icon256.png `
    /resource:$appExe,OpenProClickV2.payload.exe `
    /resource:README.md,OpenProClickV2.readme.md `
    /out:$setupExe `
    /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll `
    installer\WindowsSetup.cs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile OpenProClickV2-Setup-win-x64.exe" }

Write-Host ("Built: {0} ({1} KB)" -f $appExe, [int][Math]::Round((Get-Item $appExe).Length / 1KB))
Write-Host ("Built: {0} ({1} KB)" -f $setupExe, [int][Math]::Round((Get-Item $setupExe).Length / 1KB))
