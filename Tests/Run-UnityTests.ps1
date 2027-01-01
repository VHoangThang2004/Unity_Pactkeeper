param(
    [string]$UnityExe = $(if ($env:UNITY_EXE) { $env:UNITY_EXE } else { "C:\Program Files\Unity\Hub\Editor\6000.4.5f1\Editor\Unity.exe" }),
    [string]$ProjectPath = "",
    [string]$OutDir = "",
    [switch]$EditModeOnly,
    [switch]$PlayModeOnly
)

$ErrorActionPreference = "Stop"
$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = $scriptDir }
if ([string]::IsNullOrWhiteSpace($ProjectPath)) { $ProjectPath = Split-Path -Parent $scriptDir }
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

function Run-Suite {
    param([string]$Platform, [bool]$NoGraphics)
    $xmlPath = Join-Path $OutDir "TestResults_$Platform.xml"
    $logPath = Join-Path $OutDir "unity_$($Platform.ToLower()).log"
    if (Test-Path $xmlPath) { Remove-Item $xmlPath -Force }
    if (Test-Path $logPath) { Remove-Item $logPath -Force }

    $argsList = @("-batchmode")
    if ($NoGraphics) { $argsList += "-nographics" }
    $argsList += @(
        "-projectPath", $ProjectPath,
        "-runTests",
        "-testPlatform", $Platform,
        "-testResults", $xmlPath,
        "-logFile", $logPath
    )

    Write-Host "=== Running Unity $Platform Tests ===" -ForegroundColor Cyan
    $proc = Start-Process -FilePath $UnityExe -ArgumentList $argsList -PassThru -WindowStyle Hidden
    $proc.WaitForExit()
    $exitCode = $proc.ExitCode
    Write-Host "$Platform Unity exit code: $exitCode"

    if (Test-Path $xmlPath) {
        [xml]$xml = Get-Content $xmlPath -Raw
        $run = $xml.'test-run'
        Write-Host ("{0} Result: total={1}, passed={2}, failed={3}, skipped={4}, duration={5}s" -f `
            $Platform, $run.total, $run.passed, $run.failed, $run.skipped, $run.duration) -ForegroundColor Green
    } else {
        Write-Warning "No XML result generated at $xmlPath. Check log: $logPath"
    }
    return $exitCode
}

$overallExit = 0
if (-not $PlayModeOnly) {
    $ec = Run-Suite -Platform "EditMode" -NoGraphics $true
    if ($ec -ne 0) { $overallExit = $ec }
}
if (-not $EditModeOnly) {
    $ec = Run-Suite -Platform "PlayMode" -NoGraphics $false
    if ($ec -ne 0) { $overallExit = $ec }
}

exit $overallExit
