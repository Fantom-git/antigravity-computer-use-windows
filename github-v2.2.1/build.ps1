$ErrorActionPreference = "Stop"

$netDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $netDir "csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$root = $PSScriptRoot
$srcDir = Join-Path $root "src"
$binDir = Join-Path $root "bin"
if (-not (Test-Path $binDir)) {
    New-Item -ItemType Directory -Path $binDir | Out-Null
}

$outExe = Join-Path $binDir "computer-use.exe"
$wpfDir = Join-Path $netDir "WPF"
$winMdDir = "C:\Windows\System32\WinMetadata"

$refs = @(
    "System.dll",
    "System.Core.dll",
    (Join-Path $netDir "System.Runtime.dll"),
    (Join-Path $netDir "System.Runtime.WindowsRuntime.dll"),
    (Join-Path $netDir "System.Runtime.InteropServices.WindowsRuntime.dll"),
    (Join-Path $netDir "System.Drawing.dll"),
    (Join-Path $netDir "System.Windows.Forms.dll"),
    (Join-Path $netDir "System.Web.Extensions.dll"),
    (Join-Path $wpfDir "UIAutomationClient.dll"),
    (Join-Path $wpfDir "UIAutomationTypes.dll"),
    (Join-Path $wpfDir "WindowsBase.dll"),
    (Join-Path $winMdDir "Windows.Foundation.winmd"),
    (Join-Path $winMdDir "Windows.Globalization.winmd"),
    (Join-Path $winMdDir "Windows.Graphics.winmd"),
    (Join-Path $winMdDir "Windows.Media.winmd"),
    (Join-Path $winMdDir "Windows.Storage.winmd")
)

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | ForEach-Object { $_.FullName }
if (-not $csFiles -or $csFiles.Count -eq 0) {
    throw "No .cs files found in $srcDir"
}

$stageExe = Join-Path $binDir "computer-use.new.exe"
$cscArgs = @(
    "/nologo",
    "/optimize+",
    "/platform:x64",
    "/target:exe",
    "/out:$stageExe"
)
foreach ($r in $refs) {
    $cscArgs += "/reference:$r"
}
$cscArgs += $csFiles

Write-Host "Compiling computer-use.exe with $($csFiles.Count) source files..."
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

# Safe atomic swap even if an older computer-use.exe MCP process is still running
if (Test-Path $outExe) {
    $oldExe = Join-Path $binDir "computer-use.old.exe"
    if (Test-Path $oldExe) {
        try { Remove-Item $oldExe -Force -ErrorAction SilentlyContinue } catch {}
    }
    try {
        Move-Item -Path $stageExe -Destination $outExe -Force -ErrorAction Stop
    } catch {
        Move-Item -Path $outExe -Destination $oldExe -Force
        Move-Item -Path $stageExe -Destination $outExe -Force
        Write-Host "Replaced running binary cleanly (old binary moved to $oldExe)."
    }
} else {
    Move-Item -Path $stageExe -Destination $outExe -Force
}

Write-Host "Built: $outExe"
