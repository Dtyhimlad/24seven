package org.hyperstarit.twentyfourseven.ui.settings

import java.io.IOException
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.OkHttpClient
import okhttp3.Request
import org.hyperstarit.twentyfourseven.BuildConfig

/** A public, same-origin manifest check. No tokens, redirects, or automatic package execution. */
object ServerUpdates {
    data class Release(val versionCode: Int, val versionName: String, val page: String)

    private val http = OkHttpClient.Builder().followRedirects(false).followSslRedirects(false)
        .callTimeout(15, TimeUnit.SECONDS).build()

    suspend fun check(address: String): Release? = withContext(Dispatchers.IO) {
        val server = address.toHttpUrlOrNull()?.takeIf {
            it.isHttps && it.username.isEmpty() && it.password.isEmpty() &&
                it.encodedPath == "/" && it.query == null && it.fragment == null
        } ?: throw IOException("É necessário um endereço HTTPS base válido.")
        val url = server.resolve("downloads/manifest.json")!!
        http.newCall(Request.Builder().url(url).header("Accept", "application/json").build()).execute().use { response ->
            if (response.code == 404) return@withContext null
            if (!response.isSuccessful) throw IOException("Não foi possível consultar o manifesto.")
            val source = response.body.source()
            source.request(65537)
            if (source.buffer.size > 65536) throw IOException("Manifesto demasiado grande.")
            parse(source.readUtf8(), server.resolve("/?settings=downloads")!!.toString())
        }
    }

    internal fun parse(text: String, page: String): Release? {
        val root = Json.parseToJsonElement(text).jsonObject
        require(root["schema"]?.jsonPrimitive?.content == "1")
        val commit = root["commit"]?.jsonPrimitive?.content.orEmpty()
        require(commit.matches(Regex("[a-f0-9]{40}")))
        val packages = root.getValue("apps").jsonArray.map { it.jsonObject }
            .filter { it["platform"]?.jsonPrimitive?.content == "android" }
        if (packages.isEmpty()) return null
        require(packages.size == 1)
        val app = packages.single()
        require(app["signed"]?.jsonPrimitive?.content == "true")
        require(app["filename"]?.jsonPrimitive?.content == "24seven-android-" + commit.take(12) + ".apk")
        require(app["sha256"]?.jsonPrimitive?.content.orEmpty().matches(Regex("[a-f0-9]{64}")))
        require((app["bytes"]?.jsonPrimitive?.content?.toLongOrNull() ?: 0) > 0)
        val version = app.getValue("version").jsonPrimitive.content
        val code = Regex("""0\.5\.7-preview\.(\d+)""").matchEntire(version)?.groupValues?.get(1)?.toIntOrNull()
            ?: throw IOException("Versão Android inválida.")
        require(code >= 100000)
        return Release(code, version, page)
    }

    fun isNewer(release: Release): Boolean = release.versionCode > BuildConfig.VERSION_CODE
}
