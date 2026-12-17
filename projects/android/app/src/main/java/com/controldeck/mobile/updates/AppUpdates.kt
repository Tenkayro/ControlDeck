package com.controldeck.mobile.updates

import android.app.Application
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.content.FileProvider
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.controldeck.mobile.BuildConfig
import com.controldeck.mobile.localization.tr
import java.io.File
import java.security.MessageDigest
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject

internal data class UpdateStatus(val message: String, val version: String? = null, val busy: Boolean = false,
    val progress: Float? = null, val details: String = "")

internal class AppUpdates(private val app: Application) : AndroidViewModel(app) {
    private val http = OkHttpClient.Builder().followSslRedirects(false)
        .callTimeout(5, java.util.concurrent.TimeUnit.MINUTES).build()
    private val state = MutableStateFlow(UpdateStatus(tr("update.idle")))
    val status = state.asStateFlow()
    private val notices = app.getSharedPreferences("updates", Context.MODE_PRIVATE)
    private var available: Asset? = null

    fun acknowledgeNotice(version: String): Boolean {
        val major = version.substringBefore('.').toInt()
        if (major <= notices.getInt("lastNotifiedMajor", 0)) return false
        notices.edit().putInt("lastNotifiedMajor", major).apply()
        return true
    }

    fun check() {
        if (state.value.busy) return
        available = null
        state.value = UpdateStatus(tr("update.checking"), busy = true)
        viewModelScope.launch {
            try {
                val asset = withContext(Dispatchers.IO) { latest() }
                available = asset
                state.value = if (asset == null) UpdateStatus(tr("update.current"))
                else UpdateStatus(tr("update.available", asset.version), asset.version)
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (error: Exception) {
                android.util.Log.w("ControlDeck", "Release check failed", error)
                state.value = UpdateStatus(tr("update.checkFailed"))
            }
        }
    }

    private fun latest(): Asset? {
        val request = Request.Builder().url("https://api.github.com/repos/Tenkayro/ControlDeck/releases/latest")
            .header("User-Agent", "ControlDeck").build()
        return http.newCall(request).execute().use { response ->
            if (response.code == 404) return null
            check(response.isSuccessful)
            val release = JSONObject(checkNotNull(response.body).string())
            val tag = release.getString("tag_name")
            val match = Regex("""v([1-9][0-9]*)\.0\.0""").matchEntire(tag) ?: return null
            val major = match.groupValues[1].toIntOrNull() ?: return null
            if (major <= BuildConfig.VERSION_CODE) return null
            val assets = release.getJSONArray("assets")
            for (index in 0 until assets.length()) {
                val item = assets.getJSONObject(index)
                if (item.getString("name") != "ControlDeck.apk") continue
                val url = item.getString("browser_download_url")
                val size = item.getLong("size")
                val digest = item.optString("digest")
                check(url == "https://github.com/Tenkayro/ControlDeck/releases/download/$tag/ControlDeck.apk")
                check(size in 1..100L * 1024 * 1024 && Regex("sha256:[0-9a-fA-F]{64}").matches(digest))
                return Asset(tag.removePrefix("v"), url, size, digest.substring(7))
            }
            error("APK missing from release")
        }
    }

    fun install(open: (Intent) -> Unit) {
        val asset = available ?: return
        if (state.value.busy) return
        state.value = UpdateStatus(tr("update.downloading"), asset.version, busy = true)
        viewModelScope.launch {
            val file = try {
                withContext(Dispatchers.IO) { downloadFile(asset) }
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (error: Exception) {
                android.util.Log.w("ControlDeck", "Release download failed", error)
                state.value = UpdateStatus(tr("update.downloadFailed"), asset.version)
                return@launch
            }
            try {
                val uri = FileProvider.getUriForFile(app, "${app.packageName}.updates", file)
                open(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
                state.value = UpdateStatus(tr("update.installing"), asset.version)
            } catch (error: Exception) {
                android.util.Log.w("ControlDeck", "Could not open package installer", error)
                state.value = UpdateStatus(tr("update.installFailed"), asset.version)
            }
        }
    }

    private fun downloadFile(target: Asset): File {
        val directory = File(app.cacheDir, "updates").apply { mkdirs() }
        val file = File(directory, "ControlDeck.apk")
        val partial = File(directory, "ControlDeck.partial")
        val hash = MessageDigest.getInstance("SHA-256")
        if (file.length() == target.size) {
            state.value = UpdateStatus(tr("update.verifying"), target.version, busy = true)
            val cached = file.inputStream().use { input ->
                val digest = MessageDigest.getInstance("SHA-256")
                val buffer = ByteArray(64 * 1024)
                while (true) {
                    val count = input.read(buffer)
                    if (count < 0) break
                    digest.update(buffer, 0, count)
                }
                digest.digest().joinToString("") { "%02x".format(it) }
            }
            if (cached.equals(target.sha256, ignoreCase = true)) return validatePackage(file, target)
        }
        try {
            state.value = UpdateStatus(tr("update.downloading"), target.version, busy = true, progress = 0f)
            http.newCall(Request.Builder().url(target.url).build()).execute().use { response ->
                check(response.isSuccessful)
                checkNotNull(response.body).byteStream().use { input ->
                    partial.outputStream().use { output ->
                        val buffer = ByteArray(64 * 1024)
                        val start = android.os.SystemClock.elapsedRealtime()
                        var last = 0L
                        var total = 0L
                        while (true) {
                            val count = input.read(buffer)
                            if (count < 0) break
                            total += count
                            check(total <= target.size)
                            hash.update(buffer, 0, count)
                            output.write(buffer, 0, count)
                            val elapsed = (android.os.SystemClock.elapsedRealtime() - start).coerceAtLeast(1)
                            if (elapsed - last >= 150 || total == target.size) {
                                last = elapsed
                                val details = tr("update.transfer", total * 100 / target.size, total / 1e6,
                                    target.size / 1e6, total / 1000.0 / elapsed)
                                state.value = UpdateStatus(tr("update.downloading"), target.version, true,
                                    total.toFloat() / target.size, details)
                            }
                        }
                        check(total == target.size)
                    }
                }
            }
            state.value = UpdateStatus(tr("update.verifying"), target.version, busy = true)
            check(hash.digest().joinToString("") { "%02x".format(it) }.equals(target.sha256, ignoreCase = true))
            check(partial.renameTo(file))
            return validatePackage(file, target)
        } finally {
            partial.delete()
        }
    }

    @Suppress("DEPRECATION")
    private fun validatePackage(file: File, target: Asset): File {
        val info = checkNotNull(app.packageManager.getPackageArchiveInfo(file.absolutePath, 0))
        val versionCode = if (Build.VERSION.SDK_INT >= 28) info.longVersionCode else info.versionCode.toLong()
        check(info.packageName == app.packageName && info.versionName == target.version &&
            versionCode == target.version.substringBefore('.').toLong())
        return file
    }

    private data class Asset(val version: String, val url: String, val size: Long, val sha256: String)
}
