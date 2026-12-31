# Returns the Editor folder of the Unity version this project uses. Build scripts share it.
# Looks at: the argument, the UNITY_EDITOR variable, and the places where Unity Hub installs editors.
param([string]$Editor)
$ErrorActionPreference = 'Stop'
$version = (Get-Content (Join-Path $PSScriptRoot '..\ProjectSettings\ProjectVersion.txt') -TotalCount 1) -replace '^m_EditorVersion:\s*', ''
$candidates = @($Editor, $env:UNITY_EDITOR)
if (-not $Editor) {
    $candidates += Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor"
    $custom = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
    if (Test-Path $custom) {
        $root = Get-Content $custom -Raw | ConvertFrom-Json
        if ($root) { $candidates += Join-Path $root "$version\Editor" }
    }
}
foreach ($candidate in $candidates) {
    if ($candidate -and (Test-Path (Join-Path $candidate 'Unity.exe'))) { return $candidate }
}
throw "Unity $version was not found. Pass -Editor '<Unity folder>\Editor' or set UNITY_EDITOR."
