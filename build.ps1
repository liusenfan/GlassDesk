$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $root "GlassDesk.exe"
$manifest = Join-Path $root "app.manifest"
$srcDir = Join-Path $root "src"

if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.x compiler at $csc"
}

$sources = Get-ChildItem -Path $srcDir -Filter "*.cs" | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) {
    throw "No C# source files found in $srcDir"
}

$argsList = @(
    "/nologo"
    "/target:winexe"
    "/platform:x64"
    "/optimize+"
    "/utf8output"
    "/out:$outExe"
    "/win32manifest:$manifest"
    "/r:System.dll"
    "/r:System.Core.dll"
    "/r:System.Drawing.dll"
    "/r:System.Windows.Forms.dll"
    "/r:System.Xaml.dll"
    "/r:System.Web.Extensions.dll"
    "/r:$wpf\WindowsBase.dll"
    "/r:$wpf\PresentationCore.dll"
    "/r:$wpf\PresentationFramework.dll"
) + $sources

$oldExe = Join-Path $root "GlassDesk.old.exe"
if (Test-Path $oldExe) {
    Remove-Item $oldExe -Force -ErrorAction SilentlyContinue
}
if (Test-Path $outExe) {
    try {
        $fs = [System.IO.File]::Open($outExe, 'Open', 'ReadWrite', 'None')
        $fs.Close()
    } catch {
        Move-Item -Path $outExe -Destination $oldExe -Force
    }
}

Write-Host "Building GlassDesk.exe from $($sources.Count) source files..." -ForegroundColor Cyan
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
$sizeKb = [Math]::Round($info.Length / 1KB, 1)
Write-Host "Build succeeded: $outExe ($sizeKb KB)" -ForegroundColor Green
