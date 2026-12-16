plugins {
    id("com.android.application") version "9.1.1"
    id("org.jetbrains.kotlin.plugin.compose") version "2.2.10"
}

android {
    namespace = "com.controldeck.mobile"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.controldeck.mobile"
        minSdk = 24
        targetSdk = 36
        versionCode = 1
        versionName = "1.0"
    }

    buildFeatures { compose = true }
    sourceSets.named("main") {
        assets.srcDirs(rootProject.file("../../shared/localization"), rootProject.file("../../shared/licenses"))
    }

    val keystore = providers.environmentVariable("CONTROLDECK_KEYSTORE").orNull
    if (keystore != null) {
        signingConfigs.create("distribution") {
            storeFile = file(keystore)
            storePassword = providers.environmentVariable("CONTROLDECK_STORE_PASSWORD").get()
            keyAlias = providers.environmentVariable("CONTROLDECK_KEY_ALIAS").get()
            keyPassword = providers.environmentVariable("CONTROLDECK_KEY_PASSWORD").get()
        }
        buildTypes.getByName("release") { signingConfig = signingConfigs.getByName("distribution") }
    }
}

dependencies {
    implementation("androidx.activity:activity-compose:1.12.2")
    implementation("androidx.compose.material3:material3:1.4.0")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.9.4")
    implementation("com.squareup.okhttp3:okhttp:4.12.0")
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")
}
