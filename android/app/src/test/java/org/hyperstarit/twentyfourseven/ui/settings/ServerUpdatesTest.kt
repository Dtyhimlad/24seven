package org.hyperstarit.twentyfourseven.ui.settings

import org.junit.Assert.*
import org.junit.Test

class ServerUpdatesTest {
    private val commit = "a".repeat(40)
    private val page = "https://calendar.example.test/?settings=downloads"
    private val pkg = """{"platform":"android","signed":true,"filename":"24seven-android-aaaaaaaaaaaa.apk","sha256":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","bytes":123,"version":"0.5.7-preview.100031"}"""
    private fun manifest(apps: String) = """{"schema":1,"commit":"$commit","apps":[$apps]}"""

    @Test fun acceptsSignedPackage() {
        val release = ServerUpdates.parse(manifest(pkg), page)!!
        assertEquals(100031, release.versionCode)
        assertEquals(page, release.page)
    }

    @Test fun missingPackage() { assertNull(ServerUpdates.parse(manifest(""), page)) }

    @Test fun rejectsUnsafeMetadata() {
        for (bad in listOf(pkg.replace("signed\":true", "signed\":false"),
            pkg.replace("24seven-android-", "../24seven-android-"), "$pkg,$pkg")) {
            assertTrue(runCatching { ServerUpdates.parse(manifest(bad), page) }.isFailure)
        }
    }
}
