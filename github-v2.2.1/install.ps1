param(
    [string]$TargetDir = (Join-Path $env:USERPROFILE ".gemini\config\plugins\computer-use"),
    [switch]$Uninstall,
    [switch]$SkipVerify
)

$ErrorActionPreference = "Stop"

$targetFull = [System.IO.Path]::GetFullPath($TargetDir).TrimEnd('\')
$sourceFull = [System.IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$targetExe  = Join-Path $targetFull "bin\computer-use.exe"

function Test-ExeLocked {
    param([string]$ExePath)
    if (-not (Test-Path $ExePath)) { return $false }
    $procs = Get-Process -Name "computer-use" -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and ([System.IO.Path]::GetFullPath($_.Path) -ieq $ExePath)
    }
    return ($null -ne $procs -and @($procs).Count -gt 0)
}

if ($Uninstall) {
    if (-not (Test-Path $targetFull)) {
        Write-Host "Nothing to uninstall: '$targetFull' does not exist."
        exit 0
    }
    if (Test-ExeLocked -ExePath $targetExe) {
        Write-Error "Cannot uninstall while '$targetExe' is running. Disable the 'computer-use' plugin in Antigravity Customizations first, then re-run."
        exit 1
    }
    Remove-Item -Path $targetFull -Recurse -Force
    Write-Host "Uninstalled computer-use plugin from: $targetFull"
    exit 0
}

# 1. Platform & .NET 4.8 compiler check
if (-not [Environment]::Is64BitOperatingSystem) {
    Write-Error "64-bit Windows is required."
    exit 1
}

$cscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $cscPath)) {
    Write-Error ".NET Framework 4.8 C# compiler not found at '$cscPath'. Ensure .NET Framework 4.8 is enabled on Windows."
    exit 1
}

# 2. Check if target binary is currently locked by a running Antigravity MCP server
if (Test-ExeLocked -ExePath $targetExe) {
    Write-Error "Target executable '$targetExe' is currently in use by a running process. Disable 'computer-use' in Antigravity Customizations, then re-run this installer."
    exit 1
}

# 3. Copy portable files if source != target (exclude bin\ and any pre-existing mcp_config.json)
if ($sourceFull -ine $targetFull) {
    Write-Host "Installing files to: $targetFull"
    if (-not (Test-Path $targetFull)) {
        New-Item -ItemType Directory -Path $targetFull -Force | Out-Null
    }

    $rootFiles = @("plugin.json", "README.md", "build.ps1", "install.ps1", "INSTALL.bat")
    foreach ($f in $rootFiles) {
        $srcFile = Join-Path $sourceFull $f
        if (Test-Path $srcFile) {
            Copy-Item -Path $srcFile -Destination (Join-Path $targetFull $f) -Force
        }
    }

    $dirs = @("assets", "rules", "skills", "src")
    foreach ($d in $dirs) {
        $srcSub = Join-Path $sourceFull $d
        if (Test-Path $srcSub) {
            $dstSub = Join-Path $targetFull $d
            if (Test-Path $dstSub) {
                Remove-Item -Path $dstSub -Recurse -Force
            }
            Copy-Item -Path $srcSub -Destination $dstSub -Recurse -Force
        }
    }
} else {
    Write-Host "Running in-place inside target directory: $targetFull"
}

# 4. Compile bin\computer-use.exe natively
$buildScript = Join-Path $targetFull "build.ps1"
if (-not (Test-Path $buildScript)) {
    Write-Error "Missing build script at '$buildScript'."
    exit 1
}
& $buildScript

if (-not (Test-Path $targetExe)) {
    Write-Error "Build completed but '$targetExe' was not produced."
    exit 1
}

# 5. Generate mcp_config.json (UTF-8 without BOM) pointing to exact installed binary
$mcpObj = [ordered]@{
    mcpServers = [ordered]@{
        "computer-use-desktop" = [ordered]@{
            command = $targetExe
            args    = @("--mcp")
        }
    }
}
$mcpJson = ($mcpObj | ConvertTo-Json -Depth 5) + "`r`n"
$mcpConfigPath = Join-Path $targetFull "mcp_config.json"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($mcpConfigPath, $mcpJson, $utf8NoBom)
Write-Host "Wrote MCP config: $mcpConfigPath"

# 6. Verify compiled binary
if (-not $SkipVerify) {
    $infoRaw = & $targetExe info
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Verification command '$targetExe info' failed with exit code $LASTEXITCODE."
        exit 1
    }
    $info = $infoRaw | ConvertFrom-Json
    if (-not $info.ok -or -not $info.dpiAware -or ($info.inputStructSize -ne 40)) {
        Write-Error "Unexpected info verification output: $infoRaw"
        exit 1
    }
    Write-Host "Verified OK: DPI=$($info.dpiAwarenessMethod), Screen=$($info.virtualScreen.width)x$($info.virtualScreen.height), StructSize=$($info.inputStructSize)"
}

Write-Host ""
Write-Host "Done! Antigravity will auto-discover the plugin at:"
Write-Host "  $targetFull"
Write-Host "Open Antigravity (or start a new conversation) to use the 'computer-use' skill and desktop_* MCP tools."
