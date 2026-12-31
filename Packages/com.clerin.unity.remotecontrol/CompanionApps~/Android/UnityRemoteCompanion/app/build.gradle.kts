import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.File
import java.security.MessageDigest
import org.gradle.api.GradleException

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

// Keep Gradle intermediates outside Packages/ so Unity does not create .meta files
// in Android resource outputs during in-editor builds.
layout.buildDirectory.set(layout.projectDirectory.dir("../../../../../../Library/RemoteControlAndroidBuild/app"))

val remoteControlDepsDirProperty = providers.gradleProperty("remoteControlDepsDir").orNull
val remoteControlDepsRoot = if (remoteControlDepsDirProperty.isNullOrBlank()) {
    layout.projectDirectory.dir("libs").asFile
} else {
    file(remoteControlDepsDirProperty)
}

val webRtcAarName = "webrtc-android-137.7151.05.aar"
val webRtcAarFile = File(remoteControlDepsRoot, webRtcAarName)
val webRtcAarHashFile = File(remoteControlDepsRoot, "$webRtcAarName.sha256")
val webRtcVendorCoordinate = "io.github.webrtc-sdk:android:137.7151.05"
val runtimeLibsDir = File(remoteControlDepsRoot, "runtime")
val androidResDir = layout.projectDirectory.dir("src/main/res").asFile
val runtimeVendorCoordinates = listOf(
    "androidx.core:core-ktx:1.15.0",
    "androidx.appcompat:appcompat:1.7.0",
    "com.google.android.material:material:1.12.0",
    "org.jetbrains.kotlinx:kotlinx-coroutines-android:1.8.1",
    "com.squareup.okhttp3:okhttp:4.12.0"
)
val requiredRuntimeLibPrefixes = listOf(
    "core-ktx",
    "appcompat",
    "material",
    "kotlinx-coroutines-android",
    "okhttp"
)
val runtimeVendor by configurations.creating {
    isCanBeResolved = true
    isCanBeConsumed = false
    isTransitive = true
}
val webRtcVendor by configurations.creating {
    isCanBeResolved = true
    isCanBeConsumed = false
    isTransitive = false
}
val minimumCompileSdk = 35
val companionMinSdk = 26
val companionTargetSdk = 35
val remoteControlCompileSdk = providers
    .gradleProperty("remoteControlCompileSdk")
    .orNull
    ?.toIntOrNull()
    ?: minimumCompileSdk
val remoteControlTargetSdk = providers
    .gradleProperty("remoteControlTargetSdk")
    .orNull
    ?.toIntOrNull()
    ?: companionTargetSdk

if (remoteControlTargetSdk < companionMinSdk) {
    throw GradleException(
        "remoteControlTargetSdk=$remoteControlTargetSdk is lower than minSdk=$companionMinSdk."
    )
}

if (remoteControlCompileSdk < remoteControlTargetSdk) {
    throw GradleException(
        "remoteControlCompileSdk=$remoteControlCompileSdk is lower than targetSdk=$remoteControlTargetSdk. " +
            "Install a newer Android platform in the selected Unity SDK."
    )
}

val downloadMarkerPrefix = "[RC-DL]"

fun sha256(file: File): String {
    val digest = MessageDigest.getInstance("SHA-256")
    file.inputStream().use { input ->
        val buffer = ByteArray(8192)
        while (true) {
            val read = input.read(buffer)
            if (read <= 0) break
            digest.update(buffer, 0, read)
        }
    }

    return digest.digest().joinToString("") { byte -> "%02x".format(byte) }
}

fun emitDownloadMarker(stage: String, downloadedBytes: Long, totalBytes: Long) {
    val safeTotal = totalBytes.coerceAtLeast(0L)
    val safeDownloaded = downloadedBytes.coerceAtLeast(0L).coerceAtMost(safeTotal)
    val remaining = (safeTotal - safeDownloaded).coerceAtLeast(0L)
    logger.lifecycle("$downloadMarkerPrefix stage=$stage downloaded=$safeDownloaded total=$safeTotal remaining=$remaining")
}

fun copyFileWithProgress(
    stage: String,
    sourceFile: File,
    targetFile: File,
    downloadedSoFar: Long,
    totalBytes: Long
): Long {
    val sourceLength = sourceFile.length().coerceAtLeast(0L)
    targetFile.parentFile?.mkdirs()

    var aggregate = downloadedSoFar.coerceAtLeast(0L)
    var lastReportedBytes = aggregate
    var lastReportedPercent = if (totalBytes > 0L) ((aggregate * 100L) / totalBytes).toInt() else -1

    BufferedInputStream(sourceFile.inputStream()).use { input ->
        BufferedOutputStream(targetFile.outputStream()).use { output ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) {
                    break
                }

                output.write(buffer, 0, read)
                aggregate += read.toLong()
                val cappedAggregate = if (totalBytes > 0L) aggregate.coerceAtMost(totalBytes) else aggregate
                val percent = if (totalBytes > 0L) ((cappedAggregate * 100L) / totalBytes).toInt() else 0
                val shouldReport = (cappedAggregate - lastReportedBytes) >= (512L * 1024L) || percent != lastReportedPercent
                if (shouldReport) {
                    emitDownloadMarker(stage, cappedAggregate, totalBytes)
                    lastReportedBytes = cappedAggregate
                    lastReportedPercent = percent
                }
            }

            output.flush()
        }
    }

    val finalized = if (totalBytes > 0L) {
        (downloadedSoFar + sourceLength).coerceAtMost(totalBytes)
    } else {
        downloadedSoFar + sourceLength
    }

    emitDownloadMarker(stage, finalized, totalBytes)
    return finalized
}

android {
    namespace = "com.clerin.unity.remote.companion"
    compileSdk = remoteControlCompileSdk

    defaultConfig {
        applicationId = "com.clerin.unity.remote.companion"
        minSdk = companionMinSdk
        targetSdk = remoteControlTargetSdk
        versionCode = 1
        versionName = "0.1.0"
    }

    buildTypes {
        getByName("debug") {
            isMinifyEnabled = false
        }
        getByName("release") {
            isMinifyEnabled = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }

    testOptions {
        unitTests.isIncludeAndroidResources = true
    }
}

configurations.configureEach {
    resolutionStrategy.eachDependency {
        // Force local fixed AAR usage to avoid regressing to removed google-webrtc maven coordinates.
        if (requested.group == "org.webrtc") {
            throw GradleException(
                "Remote org.webrtc dependency is not allowed: ${requested}. " +
                    "Use local file dependency from remoteControlDepsDir/$webRtcAarName."
            )
        }
    }
}

tasks.register("verifyWebRtcAar") {
    group = "verification"
    description = "Verifies local fixed WebRTC AAR and SHA-256 checksum."

    doLast {
        if (!webRtcAarFile.exists()) {
            throw GradleException("Missing WebRTC AAR: ${webRtcAarFile.path}")
        }

        if (!webRtcAarHashFile.exists()) {
            throw GradleException("Missing WebRTC checksum file: ${webRtcAarHashFile.path}")
        }

        val expectedHash = webRtcAarHashFile
            .readText()
            .trim()
            .split(Regex("\\s+"))
            .firstOrNull()
            ?.lowercase()

        if (expectedHash.isNullOrBlank()) {
            throw GradleException("Invalid checksum format in ${webRtcAarHashFile.path}")
        }

        val actualHash = sha256(webRtcAarFile)
        if (actualHash != expectedHash) {
            throw GradleException(
                "WebRTC AAR checksum mismatch. expected=$expectedHash actual=$actualHash file=${webRtcAarFile.path}"
            )
        }
    }
}

tasks.register("vendorRuntimeDeps") {
    group = "distribution"
    description = "Downloads pinned runtime dependencies into local runtime dependency root."

    doLast {
        val runtimeArtifacts = runtimeVendor
            .resolve()
            .filter { file -> file.isFile && (file.extension.equals("aar", true) || file.extension.equals("jar", true)) }
            .sortedBy { file -> file.name.lowercase() }

        if (runtimeArtifacts.isEmpty()) {
            throw GradleException("Unable to resolve runtime artifacts from configured runtime dependencies.")
        }

        runtimeLibsDir.mkdirs()
        val expectedNames = runtimeArtifacts.map { file -> file.name }.toSet()
        runtimeLibsDir
            .listFiles()
            ?.filter { file -> file.isFile && !expectedNames.contains(file.name) }
            ?.forEach { staleFile ->
                if (!staleFile.delete()) {
                    throw GradleException("Failed to delete stale runtime dependency artifact: ${staleFile.path}")
                }
            }

        val totalBytes = runtimeArtifacts.sumOf { file -> file.length().coerceAtLeast(0L) }
        var copiedBytes = 0L
        emitDownloadMarker("runtime", copiedBytes, totalBytes)

        runtimeArtifacts.forEach { sourceFile ->
            val destinationFile = File(runtimeLibsDir, sourceFile.name)
            copiedBytes = copyFileWithProgress("runtime", sourceFile, destinationFile, copiedBytes, totalBytes)
        }

        emitDownloadMarker("runtime", totalBytes, totalBytes)
    }
}

tasks.register("vendorWebRtcAar") {
    group = "distribution"
    description = "Downloads pinned WebRTC AAR into local dependency root and writes SHA-256."

    doLast {
        val resolvedAars = webRtcVendor
            .resolve()
            .filter { file -> file.isFile && file.extension.equals("aar", ignoreCase = true) }

        if (resolvedAars.isEmpty()) {
            throw GradleException("Unable to resolve WebRTC AAR from $webRtcVendorCoordinate")
        }

        webRtcAarFile.parentFile.mkdirs()
        val sourceAar = resolvedAars.first()
        val totalBytes = sourceAar.length().coerceAtLeast(0L)
        emitDownloadMarker("webrtc", 0L, totalBytes)
        copyFileWithProgress("webrtc", sourceAar, webRtcAarFile, 0L, totalBytes)
        emitDownloadMarker("webrtc", totalBytes, totalBytes)
        webRtcAarHashFile.writeText("${sha256(webRtcAarFile)}  $webRtcAarName\n")
    }
}

tasks.register("prepareLocalDependencies") {
    group = "distribution"
    description = "Downloads and verifies all local companion dependencies under local dependency root."
    dependsOn("vendorWebRtcAar")
    dependsOn("vendorRuntimeDeps")
    dependsOn("verifyWebRtcAar")
    dependsOn("verifyLocalRuntimeDeps")
}

tasks.register("verifyLocalRuntimeDeps") {
    group = "verification"
    description = "Verifies local runtime AAR/JAR dependencies exist in local runtime dependency root."

    doLast {
        if (!runtimeLibsDir.exists()) {
            throw GradleException(
                "Missing local runtime dependency folder: ${runtimeLibsDir.path}. " +
                    "Run :app:vendorRuntimeDeps once and keep the dependency root available."
            )
        }

        val runtimeArtifacts = runtimeLibsDir
            .listFiles()
            ?.filter { file -> file.isFile && (file.extension.equals("aar", true) || file.extension.equals("jar", true)) }
            ?.sortedBy { file -> file.name.lowercase() }
            ?: emptyList()

        if (runtimeArtifacts.isEmpty()) {
            throw GradleException(
                "No runtime artifacts found in ${runtimeLibsDir.path}. " +
                    "Run :app:vendorRuntimeDeps once and keep the dependency root available."
            )
        }

        val missing = requiredRuntimeLibPrefixes
            .filter { prefix -> runtimeArtifacts.none { file -> file.name.startsWith(prefix, ignoreCase = true) } }

        if (missing.isNotEmpty()) {
            throw GradleException(
                "Missing required local runtime artifacts (${missing.joinToString(", ")}). " +
                    "Run :app:vendorRuntimeDeps and keep the dependency root available."
            )
        }
    }
}

tasks.register("verifyLocalRuntimeWiring") {
    group = "verification"
    description = "Verifies local runtime artifacts are wired into debugCompileClasspath."

    doLast {
        val compileArtifacts = configurations
            .getByName("debugCompileClasspath")
            .resolve()
            .map { file -> file.name }
            .toSet()

        val missing = requiredRuntimeLibPrefixes
            .filter { prefix -> compileArtifacts.none { fileName -> fileName.startsWith(prefix, ignoreCase = true) } }

        if (missing.isNotEmpty()) {
            throw GradleException(
                "Local runtime artifacts are not wired into debugCompileClasspath. Missing: ${missing.joinToString(", ")}"
            )
        }
    }
}

tasks.register("sanitizeUnityMetaResources") {
    group = "build setup"
    description = "Removes Unity .meta files from Android res/ before resource merge."

    doLast {
        if (!androidResDir.exists()) {
            return@doLast
        }

        val metaFiles = androidResDir
            .walkTopDown()
            .filter { file -> file.isFile && file.extension.equals("meta", ignoreCase = true) }
            .toList()

        if (metaFiles.isEmpty()) {
            return@doLast
        }

        logger.lifecycle("Removing ${metaFiles.size} Unity .meta file(s) from ${androidResDir.path}")
        metaFiles.forEach { file ->
            if (!file.delete()) {
                throw GradleException("Failed to delete Unity metadata file from Android resources: ${file.path}")
            }
        }
    }
}

tasks.named("preBuild").configure {
    dependsOn("sanitizeUnityMetaResources")
    dependsOn("verifyWebRtcAar")
    dependsOn("verifyLocalRuntimeDeps")
    dependsOn("verifyLocalRuntimeWiring")
}

dependencies {
    // Runtime libs are resolved from a local dependency root.
    // Defaults to app/libs, but can be overridden with:
    // -PremoteControlDepsDir=<absolute-or-relative-path>
    implementation(fileTree(runtimeLibsDir) {
        include("*.aar", "*.jar")
        // Kotlin plugin already supplies stdlib/annotations; avoid duplicate classes from vendored jars.
        exclude("kotlin-stdlib*.jar", "annotations-*.jar")
    })
    implementation(files(webRtcAarFile))

    // Maintainer-only configuration used by :app:vendorRuntimeDeps to refresh vendored runtime dependencies.
    runtimeVendorCoordinates.forEach { coordinate ->
        add("runtimeVendor", coordinate)
    }
    add("webRtcVendor", webRtcVendorCoordinate)

    testImplementation("junit:junit:4.13.2")
    testImplementation("androidx.test:core:1.6.1")
    testImplementation("org.robolectric:robolectric:4.14.1")
    testImplementation("org.jetbrains.kotlinx:kotlinx-coroutines-test:1.8.1")
}
