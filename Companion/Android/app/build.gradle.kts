plugins {
    id("com.android.application")
}

android {
    namespace = "com.clerin.unity.remote"
    compileSdk = 36
    buildToolsVersion = "36.0.0"

    defaultConfig {
        applicationId = "com.clerin.unity.remote"
        minSdk = 26
        targetSdk = 36
        versionCode = 200
        versionName = "0.2.0"
    }

    buildFeatures {
        buildConfig = true
    }

    buildTypes {
        release {
            // One stable key, so the installed app is always updated in place.
            signingConfig = signingConfigs.getByName("debug")
        }
    }
}

dependencies {
    testImplementation("junit:junit:4.13.2")
}
