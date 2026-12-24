$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$env:TEMP = Join-Path $projectRoot '_work/tmp'
$env:TMP = $env:TEMP
$env:UNITY_SHADER_CACHE_DIR = Join-Path $projectRoot '_work/cache/shaders'
$saveDirectory = Join-Path $projectRoot ('_work/tmp/guide-smoke-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $saveDirectory -Force | Out-Null
$arguments = @('-batchmode', '-screen-fullscreen', '0', '-screen-width', '1440', '-screen-height', '900',
    '-campusStorySmoke', '-campusSaveDir', ('"' + $saveDirectory + '"'),
    '-evidence', ('"' + (Join-Path $projectRoot 'Evidence/first-loop') + '"'),
    '-logFile', ('"' + (Join-Path $projectRoot '_work/logs/guide-runtime.log') + '"'))
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/StoryPrototype/Desktop/UNNC-Guide-Preview.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(180000)) {
    Stop-Process -Id $process.Id
    throw 'Guide smoke check timed out. Its log and isolated save directory were retained.'
}
Write-Output "Guide acceptance exit: $($process.ExitCode)"
exit $process.ExitCode
