$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$env:TEMP = Join-Path $projectRoot '_work/tmp'
$env:TMP = $env:TEMP
$env:UNITY_SHADER_CACHE_DIR = Join-Path $projectRoot '_work/cache/shaders'
$arguments = @('-batchmode', '-screen-fullscreen', '0', '-screen-width', '1440', '-screen-height', '900',
    '-campusSmoke', '-evidence', ('"' + (Join-Path $projectRoot 'Evidence') + '"'),
    '-logFile', ('"' + (Join-Path $projectRoot '_work/logs/desktop-runtime.log') + '"'))
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Desktop/UNNC-Campus-Preview.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
Write-Output "Preview runtime exit: $($process.ExitCode)"
exit $process.ExitCode
