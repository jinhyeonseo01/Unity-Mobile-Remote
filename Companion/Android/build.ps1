# Builds the app with the JDK, SDK and Gradle that come with Unity, and puts it into the package.
param(
    [string]$Editor,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$Editor = & (Join-Path $PSScriptRoot '..\..\Tools\FindUnity.ps1') $Editor
$android = Join-Path $Editor 'Data\PlaybackEngines\AndroidPlayer'
$env:JAVA_HOME = Join-Path $android 'OpenJDK'
$env:ANDROID_HOME = Join-Path $android 'SDK'
$launcher = (Get-ChildItem (Join-Path $android 'Tools\gradle\lib') -Filter 'gradle-launcher-*.jar' -Recurse | Select-Object -First 1).FullName
$tasks = @(':app:packageApp')
if (-not $SkipTests) { $tasks += ':app:testDebugUnitTest' }
& (Join-Path $env:JAVA_HOME 'bin\java.exe') -cp $launcher org.gradle.launcher.GradleMain -p $PSScriptRoot --console=plain @tasks
exit $LASTEXITCODE
