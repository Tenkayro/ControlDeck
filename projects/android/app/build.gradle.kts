plugins {
    id("com.android.application") version "9.1.1"
    id("org.jetbrains.kotlin.plugin.compose") version "2.2.10"
}

val deckIcons = tasks.register<Exec>("generateDeckIcons") {
    workingDir(rootProject.file("../.."))
    commandLine("bun", "scripts/icons.mjs", "android")
    inputs.files("../../../scripts/icons.mjs", "../../../shared/icons.json", "../../../bun.lock")
    outputs.dir(layout.buildDirectory.dir("generated/deckIcons"))
}
tasks.named("preBuild") { dependsOn(deckIcons) }

android {
    namespace = "com.controldeck.mobile"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.controldeck.mobile"
        minSdk = 24
        targetSdk = 36
        val version = providers.gradleProperty("controlDeckVersion").orElse("1.0.0").get()
        versionCode = version.substringBefore('.').toInt()
        versionName = version
    }

    buildFeatures { compose = true; buildConfig = true }
    buildTypes.getByName("release") {
        isMinifyEnabled = true
        isShrinkResources = true
        proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
    }
    sourceSets.named("main") {
        res.srcDir(layout.buildDirectory.dir("generated/deckIcons").get().asFile)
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
    } else {
        buildTypes.getByName("release") { signingConfig = signingConfigs.getByName("debug") }
    }
}

dependencies {
    implementation("androidx.activity:activity-compose:1.12.2")
    implementation("androidx.compose.material3:material3:1.4.0")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.9.4")
    implementation("com.squareup.okhttp3:okhttp:4.12.0")
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")
}
