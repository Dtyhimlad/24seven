// R8 pinned (gradle/libs.versions.toml): the one AGP 9.5.2 bundles (9.5.29) made path-dependent
// optimization choices, so the same source built in another directory gave a different
// classes.dex and F-Droid's rebuild didn't match our signed APK. Drop the pin only once AGP
// bundles 9.5.34 or later.
buildscript {
    repositories { google() }
    dependencies { classpath(libs.r8) }
}

// The app's plugins, declared once here and applied in app/. AGP 9 compiles Kotlin itself; the
// Compose and serialization compiler plugins pin the Kotlin version it uses.
plugins {
    alias(libs.plugins.android.application) apply false
    alias(libs.plugins.kotlin.compose) apply false
    alias(libs.plugins.kotlin.serialization) apply false
    alias(libs.plugins.ksp) apply false
    alias(libs.plugins.hilt) apply false
    alias(libs.plugins.room) apply false
}
