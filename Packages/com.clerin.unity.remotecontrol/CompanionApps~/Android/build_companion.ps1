param(
    [ValidateSet("build-debug", "install-debug", "run-app")]
    [string]$Action = "build-debug"
)

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$androidProject = Join-Path $projectRoot "UnityRemoteCompanion"
$legacyApkPath = Join-Path $androidProject "app/build/outputs/apk/debug/app-debug.apk"

function Escape-LocalPropertiesPath {
    param([string]$PathValue)
    return (Resolve-Path $PathValue).Path.Replace("\", "\\")
}

function Get-UnityProjectRoot {
    $candidate = Resolve-Path (Join-Path $projectRoot "..\..\..\..")
    if ($null -eq $candidate) {
        return $null
    }

    $projectVersionPath = Join-Path $candidate.Path "ProjectSettings\ProjectVersion.txt"
    if (Test-Path $projectVersionPath) {
        return $candidate.Path
    }

    return $null
}

function Resolve-ForcedGradleUserHome {
    $unityProjectRoot = Get-UnityProjectRoot
    if (-not [string]::IsNullOrWhiteSpace($unityProjectRoot)) {
        return [System.IO.Path]::GetFullPath((Join-Path $unityProjectRoot "Library/RemoteControlGradleCache/unity-remotecontrol-android"))
    }

    # Fallback for standalone companion usage outside a Unity project checkout.
    $localAppData = $env:LOCALAPPDATA
    if (-not [string]::IsNullOrWhiteSpace($localAppData)) {
        return [System.IO.Path]::GetFullPath((Join-Path $localAppData "UnityRemoteCompanion/gradle-user-home"))
    }

    return [System.IO.Path]::GetFullPath((Join-Path $env:TEMP "UnityRemoteCompanion/gradle-user-home"))
}

function Initialize-GradleUserHome {
    $forcedGradleUserHome = Resolve-ForcedGradleUserHome
    try {
        New-Item -ItemType Directory -Path $forcedGradleUserHome -Force | Out-Null
    }
    catch {
        throw "Failed to create forced GRADLE_USER_HOME directory: $forcedGradleUserHome. $($_.Exception.Message)"
    }

    # Always force local Gradle cache location to block accidental global-cache usage.
    $env:GRADLE_USER_HOME = $forcedGradleUserHome
    Write-Host "[UnityRemoteCompanion] GRADLE_USER_HOME forced to: $forcedGradleUserHome"
}

function Resolve-DebugApkPath {
    $unityProjectRoot = Get-UnityProjectRoot
    $candidatePaths = @()

    if (-not [string]::IsNullOrWhiteSpace($unityProjectRoot)) {
        $candidatePaths += (Join-Path $unityProjectRoot "Build/AndroidCompanion/UnityRemoteCompanion-debug.apk")
    }

    # Prefer APK produced by this Gradle project path.
    $candidatePaths += $legacyApkPath

    if (-not [string]::IsNullOrWhiteSpace($unityProjectRoot)) {
        $candidatePaths += (Join-Path $unityProjectRoot "Library/RemoteControlAndroidBuild/app/outputs/apk/debug/app-debug.apk")
    }

    $existingApks = @()
    foreach ($candidatePath in $candidatePaths) {
        if (-not [string]::IsNullOrWhiteSpace($candidatePath) -and (Test-Path $candidatePath)) {
            $existingApks += (Get-Item $candidatePath)
        }
    }

    if ($existingApks.Count -gt 0) {
        # Pick the most recently updated APK to avoid repeatedly installing stale artifacts.
        return ($existingApks | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
    }

    return $legacyApkPath
}

function Get-LatestCompanionSourceInfo {
    $projectPath = $androidProject
    if (-not (Test-Path $projectPath)) {
        return $null
    }

    $candidates = @()
    $sourceRoot = Join-Path $projectPath "app/src"
    if (Test-Path $sourceRoot) {
        $patterns = @("*.kt", "*.java", "*.xml", "*.kts", "*.gradle", "*.properties", "*.pro")
        foreach ($pattern in $patterns) {
            $candidates += Get-ChildItem -Path $sourceRoot -Filter $pattern -File -Recurse -ErrorAction SilentlyContinue
        }
    }

    foreach ($filePath in @(
        (Join-Path $projectPath "build.gradle.kts"),
        (Join-Path $projectPath "app/build.gradle.kts"),
        (Join-Path $projectPath "settings.gradle.kts"),
        (Join-Path $projectPath "gradle.properties")
    )) {
        if (Test-Path $filePath) {
            $candidates += (Get-Item $filePath)
        }
    }

    if ($null -eq $candidates -or $candidates.Count -eq 0) {
        return $null
    }

    return $candidates | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
}

function Test-ApkFreshness {
    param([string]$ApkPath)

    if ([string]::IsNullOrWhiteSpace($ApkPath) -or -not (Test-Path $ApkPath)) {
        return $false
    }

    $apkInfo = Get-Item $ApkPath
    $latestSource = Get-LatestCompanionSourceInfo
    if ($null -eq $latestSource) {
        return $true
    }

    # Allow tiny filesystem timestamp drift.
    $tolerance = [TimeSpan]::FromSeconds(2)
    if ($apkInfo.LastWriteTimeUtc.Add($tolerance) -lt $latestSource.LastWriteTimeUtc) {
        throw "APK is stale. APK=$($apkInfo.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')), Source=$($latestSource.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')) @ $($latestSource.FullName). Run build-debug first."
    }

    return $true
}

function Get-UnityEditorVersion {
    $unityProjectRoot = Get-UnityProjectRoot
    if ([string]::IsNullOrWhiteSpace($unityProjectRoot)) {
        return $null
    }

    $versionFile = Join-Path $unityProjectRoot "ProjectSettings\ProjectVersion.txt"
    if (-not (Test-Path $versionFile)) {
        return $null
    }

    $versionLine = Get-Content $versionFile | Where-Object { $_ -like "m_EditorVersion:*" } | Select-Object -First 1
    if ([string]::IsNullOrWhiteSpace($versionLine)) {
        return $null
    }

    return $versionLine.Split(":")[1].Trim()
}

function Resolve-UnityAndroidPlayerRoot {
    $editorVersion = Get-UnityEditorVersion
    if ([string]::IsNullOrWhiteSpace($editorVersion)) {
        return $null
    }

    $editorRoots = @()
    if (-not [string]::IsNullOrWhiteSpace($env:UNITYHUB_EDITORS_PATH)) {
        $editorRoots += $env:UNITYHUB_EDITORS_PATH
    }
    if (-not [string]::IsNullOrWhiteSpace($env:ProgramFiles)) {
        $editorRoots += (Join-Path $env:ProgramFiles "Unity\Hub\Editor")
    }
    if (-not [string]::IsNullOrWhiteSpace($env:ProgramW6432)) {
        $editorRoots += (Join-Path $env:ProgramW6432 "Unity\Hub\Editor")
    }

    $editorRoots = $editorRoots | Select-Object -Unique
    foreach ($editorRoot in $editorRoots) {
        if (-not (Test-Path $editorRoot)) {
            continue
        }

        $androidPlayerRoot = Join-Path $editorRoot "$editorVersion\Editor\Data\PlaybackEngines\AndroidPlayer"
        if (Test-Path $androidPlayerRoot) {
            return $androidPlayerRoot
        }
    }

    return $null
}

function Resolve-AndroidNdkRoot {
    param([string]$SdkRoot, [string]$AndroidPlayerRoot)

    if (-not [string]::IsNullOrWhiteSpace($AndroidPlayerRoot)) {
        $ndkFromUnity = Join-Path $AndroidPlayerRoot "NDK"
        if (Test-Path $ndkFromUnity) {
            return $ndkFromUnity
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($SdkRoot)) {
        $ndkBundle = Join-Path $SdkRoot "ndk-bundle"
        if (Test-Path $ndkBundle) {
            return $ndkBundle
        }

        $ndkVersionsRoot = Join-Path $SdkRoot "ndk"
        if (Test-Path $ndkVersionsRoot) {
            $latest = Get-ChildItem $ndkVersionsRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1
            if ($null -ne $latest -and (Test-Path $latest.FullName)) {
                return $latest.FullName
            }
        }
    }

    return $null
}

function Ensure-AndroidLocalProperties {
    param([string]$AndroidProjectPath)

    $androidPlayerRoot = Resolve-UnityAndroidPlayerRoot
    $sdkRoot = if (-not [string]::IsNullOrWhiteSpace($env:ANDROID_SDK_ROOT)) { $env:ANDROID_SDK_ROOT } else { $env:ANDROID_HOME }
    if ([string]::IsNullOrWhiteSpace($sdkRoot) -and -not [string]::IsNullOrWhiteSpace($androidPlayerRoot)) {
        $sdkFromUnity = Join-Path $androidPlayerRoot "SDK"
        if (Test-Path $sdkFromUnity) {
            $sdkRoot = $sdkFromUnity
        }
    }

    $jdkRoot = $null
    if (-not [string]::IsNullOrWhiteSpace($androidPlayerRoot)) {
        $jdkFromUnity = Join-Path $androidPlayerRoot "OpenJDK"
        if (Test-Path $jdkFromUnity) {
            $jdkRoot = $jdkFromUnity
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($sdkRoot) -and -not (Test-Path $sdkRoot)) {
        throw "Detected Android SDK path does not exist: $sdkRoot"
    }

    if ([string]::IsNullOrWhiteSpace($sdkRoot)) {
        throw "Android SDK path could not be resolved. Set ANDROID_SDK_ROOT (or ANDROID_HOME), or use Unity editor Build button once to generate local.properties."
    }

    $ndkRoot = Resolve-AndroidNdkRoot -SdkRoot $sdkRoot -AndroidPlayerRoot $androidPlayerRoot
    $localPropertiesPath = Join-Path $AndroidProjectPath "local.properties"

    $lines = @("sdk.dir=$(Escape-LocalPropertiesPath -PathValue $sdkRoot)")
    if (-not [string]::IsNullOrWhiteSpace($ndkRoot) -and (Test-Path $ndkRoot)) {
        $lines += "ndk.dir=$(Escape-LocalPropertiesPath -PathValue $ndkRoot)"
    }

    try {
        Set-Content -Path $localPropertiesPath -Value $lines -Encoding ascii
        Write-Host "[UnityRemoteCompanion] local.properties updated (sdk/ndk)."
    }
    catch [System.UnauthorizedAccessException] {
        Write-Warning "[UnityRemoteCompanion] local.properties write skipped (read-only package path). Continuing with environment variables."
    }

    if ([string]::IsNullOrWhiteSpace($env:ANDROID_SDK_ROOT)) {
        $env:ANDROID_SDK_ROOT = $sdkRoot
    }
    if ([string]::IsNullOrWhiteSpace($env:ANDROID_HOME)) {
        $env:ANDROID_HOME = $sdkRoot
    }
    if (-not [string]::IsNullOrWhiteSpace($jdkRoot) -and [string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
        $env:JAVA_HOME = $jdkRoot
    }

}

function Invoke-Checked {
    param(
        [string]$FilePath,
        [string]$Arguments,
        [string]$WorkingDirectory
    )
    Write-Host "[UnityRemoteCompanion] $FilePath $Arguments"
    $proc = Start-Process -FilePath $FilePath -ArgumentList $Arguments -WorkingDirectory $WorkingDirectory -NoNewWindow -PassThru -Wait
    if ($proc.ExitCode -ne 0) {
        throw "Command failed with exit code $($proc.ExitCode): $FilePath $Arguments"
    }
}

Initialize-GradleUserHome

switch ($Action) {
    "build-debug" {
        Ensure-AndroidLocalProperties -AndroidProjectPath $androidProject
        $dependencyArgument = ""
        $gradleUserHomeArgument = " -g `"$env:GRADLE_USER_HOME`""
        $unityProjectRoot = Get-UnityProjectRoot
        if (-not [string]::IsNullOrWhiteSpace($unityProjectRoot)) {
            $depsRoot = Join-Path $unityProjectRoot "Library/RemoteControlAndroidDeps"
            $dependencyArgument = " -PremoteControlDepsDir=`"$depsRoot`""
        }

        $gradleBat = Join-Path $androidProject "gradlew.bat"
        if (Test-Path $gradleBat) {
            Invoke-Checked -FilePath $gradleBat -Arguments ":app:verifyWebRtcAar :app:assembleDebug --no-daemon$gradleUserHomeArgument$dependencyArgument" -WorkingDirectory $androidProject
        } else {
            Invoke-Checked -FilePath "gradle" -Arguments ":app:verifyWebRtcAar :app:assembleDebug --no-daemon$gradleUserHomeArgument$dependencyArgument" -WorkingDirectory $androidProject
        }

        $resolvedApkPath = Resolve-DebugApkPath
        if (-not (Test-Path $resolvedApkPath)) {
            throw "Build finished but APK not found: $resolvedApkPath"
        }
        Test-ApkFreshness -ApkPath $resolvedApkPath | Out-Null
        $apkInfo = Get-Item $resolvedApkPath
        Write-Host "[UnityRemoteCompanion] Build output APK: $($apkInfo.FullName) (updated $($apkInfo.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')))"
    }
    "install-debug" {
        $resolvedApkPath = Resolve-DebugApkPath
        if (-not (Test-Path $resolvedApkPath)) {
            throw "APK not found. Build first: $resolvedApkPath"
        }
        Test-ApkFreshness -ApkPath $resolvedApkPath | Out-Null
        $apkInfo = Get-Item $resolvedApkPath
        Write-Host "[UnityRemoteCompanion] Installing APK: $($apkInfo.FullName) (updated $($apkInfo.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')))"
        Invoke-Checked -FilePath "adb" -Arguments "install -r `"$resolvedApkPath`"" -WorkingDirectory $androidProject
    }
    "run-app" {
        Invoke-Checked -FilePath "adb" -Arguments "shell monkey -p com.clerin.unity.remote.companion 1" -WorkingDirectory $androidProject
    }
}
