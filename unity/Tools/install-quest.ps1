param([string]$Serial = '', [string]$ApkPath = '')

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$adb = 'D:/Unity/2022.3.62f3c1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$env:TEMP = Join-Path $projectRoot '_work/tmp'
$env:TMP = $env:TEMP
$env:ANDROID_USER_HOME = Join-Path $projectRoot '_work/cache/android'
$storyApk = Join-Path $projectRoot 'Builds/StoryPrototype/Android/UNNC-Guide-Quest2.apk'
$apk = if ($ApkPath) {Join-Path $projectRoot $ApkPath} elseif (Test-Path -LiteralPath $storyApk) {$storyApk} else {Join-Path $projectRoot 'Builds/Android/UNNC-Campus-Quest2.apk'}
Write-Output "Selected APK: $apk"
if (-not (Test-Path -LiteralPath $apk)) { throw 'Build the APK first.' }
$devices = & $adb devices
Write-Output $devices
if ($Serial) { $selector = @('-s', $Serial) }
else {
    $authorized = @($devices | Where-Object { $_ -match '^\S+\s+device$' })
    if ($authorized.Count -ne 1) { throw 'Connect exactly one authorized Quest, or supply -Serial.' }
    $selector = @('-s', ($authorized[0] -split '\s+')[0])
}
& $adb @selector install -r $apk
if ($LASTEXITCODE -ne 0) { throw 'APK installation failed.' }
& $adb @selector shell monkey -p edu.unnc.campusguide -c android.intent.category.LAUNCHER 1
if ($LASTEXITCODE -ne 0) { throw 'App launch failed.' }
Write-Output 'Disconnect USB and launch UNNC Campus Walk from Unknown Sources to verify standalone operation.'
