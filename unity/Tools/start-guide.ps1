$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$env:TEMP = Join-Path $projectRoot '_work/tmp'
$env:TMP = $env:TEMP
$env:UNITY_SHADER_CACHE_DIR = Join-Path $projectRoot '_work/cache/shaders'
New-Item -ItemType Directory -Path $env:TEMP, (Join-Path $projectRoot '_work/logs') -Force | Out-Null
$exe = Join-Path $projectRoot 'Builds/StoryPrototype/Desktop/UNNC-Guide-Preview.exe'
if (-not (Test-Path -LiteralPath $exe)) {throw 'Build the guide desktop prototype first.'}
$arguments = @('-logFile', ('"' + (Join-Path $projectRoot '_work/logs/guide-play.log') + '"'))
# This launcher is for the user's interactive game window; acceptance tests stay hidden.
Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory (Split-Path -Parent $exe) -WindowStyle Normal
