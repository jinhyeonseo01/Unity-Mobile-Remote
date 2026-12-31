# Builds the encoder, tests it on this computer's graphics card, and puts it into the package.
# Needs Visual Studio's C++ tools and CMake.
param(
    [string]$Editor,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$Editor = & (Join-Path $PSScriptRoot '..\..\Tools\FindUnity.ps1') $Editor
$build = Join-Path $PSScriptRoot 'build'
function Invoke-Checked([string]$Program) {
    & $Program @args
    if ($LASTEXITCODE -ne 0) { throw "$Program failed ($LASTEXITCODE)" }
}
Invoke-Checked cmake -S $PSScriptRoot -B $build "-DUNITY_PLUGIN_API=$Editor\Data\PluginAPI"
Invoke-Checked cmake --build $build --config Release
if (-not $SkipTests) {
    $test = Join-Path $build 'Release\encoder_test.exe'
    foreach ($api in 'd3d12', 'd3d11') {
        Invoke-Checked $test $api 1080 2340 60 3 24000000
        Invoke-Checked $test restart $api 1080 2340 10
    }
}
$library = Join-Path $build 'Release\UnityRemoteEncoder.dll'
$target = Join-Path $PSScriptRoot '..\..\Packages\com.clerin.unity.remotecontrol\Core\Plugins\x86_64\UnityRemoteEncoder.dll'
# A running editor keeps its library open: it cannot be overwritten, but it can be moved out of the way.
if (Test-Path $target) {
    Get-ChildItem $build -Filter 'replaced-*.dll' | Remove-Item -Force -ErrorAction SilentlyContinue
    Move-Item $target (Join-Path $build "replaced-$(Get-Date -Format yyyyMMddHHmmss).dll")
}
Copy-Item $library $target
Write-Host 'Done. An editor that is open uses the new encoder after a restart.'
