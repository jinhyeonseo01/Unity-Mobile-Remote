plugins {
    id("com.android.application")
}

// The app has the version of the package it is built for: one place to change it.
val packageFolder = rootDir.resolve("../../Packages/com.clerin.unity.remotecontrol")
val packageJson = providers.fileContents(layout.projectDirectory.file(packageFolder.resolve("package.json").path)).asText.get()
val (major, minor, patch) = checkNotNull(Regex("\"version\": \"(\\d+)\\.(\\d+)\\.(\\d+)\"").find(packageJson)) { "No version in package.json" }.destructured

android {
    namespace = "com.clerin.unity.remote"
    compileSdk = 36
    buildToolsVersion = "36.0.0"

    defaultConfig {
        applicationId = "com.clerin.unity.remote"
        minSdk = 26
        targetSdk = 36
        versionCode = major.toInt() * 10000 + minor.toInt() * 100 + patch.toInt()
        versionName = "$major.$minor.$patch"
    }

    buildFeatures {
        buildConfig = true
    }

    signingConfigs {
        // Set for published apps, in ~/.gradle/gradle.properties or as ORG_GRADLE_PROJECT_... variables.
        providers.gradleProperty("unityRemoteKeystore").orNull?.let { keystore ->
            create("published") {
                storeFile = file(keystore)
                storePassword = providers.gradleProperty("unityRemoteKeystorePassword").get()
                keyAlias = "unityremote"
                keyPassword = storePassword
            }
        }
    }

    buildTypes {
        release {
            // Android updates an app in place only when the key stays the same.
            signingConfig = signingConfigs.findByName("published") ?: signingConfigs.getByName("debug")
        }
    }
}

dependencies {
    testImplementation("junit:junit:4.13.2")
}

/** Builds the app into the package, where the editor prefers it to the published one. Git ignores the file. */
tasks.register<Copy>("packageApp") {
    dependsOn("assembleRelease")
    from(layout.buildDirectory.file("outputs/apk/release/app-release.apk"))
    into(packageFolder.resolve("Companion~"))
    rename { "UnityRemote.apk" }
}
