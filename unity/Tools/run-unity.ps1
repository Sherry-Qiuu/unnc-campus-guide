param(
    [string]$Method = 'Campus.Editor.CampusProjectBuilder.ConfigureAndCreate',
    [string]$LogName = 'configure',
    [switch]$Graphics,
    [string]$BuildTarget = ''
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$editorPath = 'D:/Unity/2022.3.62f3c1/Editor/Unity.exe'
$env:TEMP = Join-Path $projectRoot '_work/tmp'
$env:TMP = $env:TEMP
$env:UPM_CACHE_ROOT = Join-Path $projectRoot '_work/cache/upm'
$env:UPM_CACHE_PATH = $env:UPM_CACHE_ROOT
$env:UPM_NPM_CACHE_PATH = Join-Path $projectRoot '_work/cache/npm'
$env:GRADLE_USER_HOME = Join-Path $projectRoot '_work/cache/gradle'
$env:ANDROID_USER_HOME = Join-Path $projectRoot '_work/cache/android'
$env:UNITY_SHADER_CACHE_DIR = Join-Path $projectRoot '_work/cache/shaders'
$env:JAVA_HOME = 'D:/Unity/2022.3.62f3c1/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK'
foreach ($directory in @($env:TEMP, $env:UPM_CACHE_ROOT, $env:UPM_NPM_CACHE_PATH,
    $env:GRADLE_USER_HOME, $env:ANDROID_USER_HOME, $env:UNITY_SHADER_CACHE_DIR,
    (Join-Path $projectRoot '_work/cache/gi'),
    (Join-Path $projectRoot '_work/logs'))) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$arguments = @('-batchmode', '-projectPath', ('"' + $projectRoot + '"'), '-quit',
    '-giCustomCacheLocation', ('"' + (Join-Path $projectRoot '_work/cache/gi') + '"'),
    '-logFile', ('"' + (Join-Path $projectRoot "_work/logs/$LogName.log") + '"'))
if (-not $Graphics) { $arguments += '-nographics' }
if ($Method) { $arguments += @('-executeMethod', $Method) }
if ($BuildTarget) { $arguments += @('-buildTarget', $BuildTarget) }
$process = Start-Process -FilePath $editorPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
Write-Output "Unity exited with code $($process.ExitCode). Log: _work/logs/$LogName.log"
exit $process.ExitCode
