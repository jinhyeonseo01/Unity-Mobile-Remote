# Builds the app with the JDK, SDK and Gradle that come with Unity, and puts it into the package.
param(
    [string]$Editor = "D:\Files\Unity\Unity Editor\6000.7.1f1\Editor",
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$android = Join-Path $Editor 'Data\PlaybackEngines\AndroidPlayer'
$env:JAVA_HOME = Join-Path $android 'OpenJDK'
$env:ANDROID_HOME = Join-Path $android 'SDK'
$launcher = (Get-ChildItem (Join-Path $android 'Tools\gradle\lib') -Filter 'gradle-launcher-*.jar' -Recurse | Select-Object -First 1).FullName
$tasks = @(':app:assembleRelease')
if (-not $SkipTests) { $tasks += ':app:testDebugUnitTest' }
& (Join-Path $env:JAVA_HOME 'bin\java.exe') -cp $launcher org.gradle.launcher.GradleMain -p $PSScriptRoot --console=plain @tasks
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$target = Join-Path $PSScriptRoot '..\..\Packages\com.clerin.unity.remotecontrol\Companion~'
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'app\build\outputs\apk\release\app-release.apk') (Join-Path $target 'UnityRemote.apk') -Force
