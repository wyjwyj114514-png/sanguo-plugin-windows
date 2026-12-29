param(
    [string]$Version = "1.10.1"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$Csc = Join-Path $Fx "csc.exe"
if (-not (Test-Path $Csc)) {
    throw "csc.exe not found at $Csc"
}

$OutDir = Join-Path $Root "output"
if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
}

$ExeMain = Join-Path $OutDir "SanguoPlugin.exe"
$ExeRelease = Join-Path $OutDir "sanguo-plugin-windows-v$Version.exe"
$Icon = Join-Path $Root "assets\sanguo.ico"
$Manifest = Join-Path $Root "src\app.manifest"
$Sources = Get-ChildItem -Path (Join-Path $Root "src") -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }

$Refs = @(
    "System.dll",
    "System.Core.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Net.Http.dll",
    "System.Web.Extensions.dll",
    (Join-Path $Fx "WPF\UIAutomationClient.dll"),
    (Join-Path $Fx "WPF\UIAutomationTypes.dll"),
    (Join-Path $Fx "WPF\WindowsBase.dll")
)

$ArgsList = @(
    "/nologo",
    "/codepage:65001",
    "/utf8output",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/warn:4",
    "/out:$ExeRelease",
    "/win32icon:$Icon",
    "/win32manifest:$Manifest"
)
foreach ($r in $Refs) {
    $ArgsList += "/r:$r"
}
$ArgsList += $Sources

Write-Host "Compiling $($Sources.Count) C# source files with .NET Framework 4.x csc.exe..."
& $Csc @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

$CopiedMain = $false
try {
    Copy-Item -Path $ExeRelease -Destination $ExeMain -Force
    $CopiedMain = $true
} catch {
    Write-Warning "Could not overwrite $ExeMain (locked by another process): $($_.Exception.Message)"
}
$Info = Get-Item $ExeRelease
$Hash = (Get-FileHash -Path $ExeRelease -Algorithm SHA256).Hash.ToLower()

Write-Host "Build succeeded:"
if ($CopiedMain) {
    Write-Host "  Main:    $ExeMain ($($Info.Length) bytes)"
} else {
    Write-Host "  Main:    (skipped - file locked) $ExeMain"
}
Write-Host "  Release: $ExeRelease ($($Info.Length) bytes)"
Write-Host "  SHA-256: $Hash"
