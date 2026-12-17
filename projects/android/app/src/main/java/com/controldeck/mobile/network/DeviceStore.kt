package com.controldeck.mobile.network

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.AtomicFile
import android.util.Base64
import com.controldeck.mobile.deck.Configuration
import com.controldeck.mobile.deck.DEFAULT_ACCENT
import com.controldeck.mobile.deck.LocalPreferences
import com.controldeck.mobile.deck.Metric
import com.controldeck.mobile.deck.MonitorPosition
import com.controldeck.mobile.deck.DeckRotation
import okhttp3.HttpUrl
import org.json.JSONObject
import java.io.File
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

internal data class Endpoint(val host: String, val port: Int, val pin: String) {
    fun url(path: String): HttpUrl = HttpUrl.Builder()
        .scheme("https").host(host).port(port).addPathSegment(path).build()
}

internal data class PairedHost(val endpoint: Endpoint, val token: String)

internal class DeviceStore(context: Context) {
    private val values = context.getSharedPreferences("deck", Context.MODE_PRIVATE)
    private val configuration = AtomicFile(File(context.filesDir, "configuration.json"))

    var paused: Boolean
        get() = values.getBoolean("paused", false)
        set(value) { values.edit().putBoolean("paused", value).apply() }

    fun pairedHost(): PairedHost? = values.getString("host", null)?.let { sealed ->
        runCatching {
            val bytes = Base64.decode(sealed, Base64.NO_WRAP)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, bytes.copyOfRange(0, 12)))
            val json = JSONObject(cipher.doFinal(bytes.copyOfRange(12, bytes.size)).decodeToString())
            PairedHost(Endpoint(json.getString("host"), json.getInt("port"), json.getString("pin")), json.getString("token"))
        }.getOrNull()
    }

    fun setPairedHost(host: PairedHost) {
        val json = JSONObject()
            .put("host", host.endpoint.host)
            .put("port", host.endpoint.port)
            .put("pin", host.endpoint.pin)
            .put("token", host.token)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key())
        val bytes = cipher.iv + cipher.doFinal(json.toString().encodeToByteArray())
        check(values.edit().putString("host", Base64.encodeToString(bytes, Base64.NO_WRAP)).commit())
    }

    fun clear() {
        configuration.delete()
        check(values.edit().remove("paused").remove("host").remove("profile").remove("page").commit())
    }

    fun readConfiguration(pin: String): Configuration? = runCatching {
        val json = JSONObject(configuration.readFully().decodeToString())
        if (json.optString("certificate") == pin) Configuration.read(json) else null
    }.getOrNull()

    fun saveConfiguration(raw: JSONObject, pin: String) {
        val file = configuration.startWrite()
        try {
            file.write(raw.put("certificate", pin).toString().encodeToByteArray())
            configuration.finishWrite(file)
        } catch (error: Exception) {
            configuration.failWrite(file)
            throw error
        }
    }

    var selection: Pair<String?, String?>
        get() = values.getString("profile", null) to values.getString("page", null)
        set(value) { values.edit().putString("profile", value.first).putString("page", value.second).apply() }

    var preferences: LocalPreferences
        get() = LocalPreferences(values.getBoolean("light", false),
            values.getBoolean("haptics", true), values.getBoolean("keepAwake", false), values.getString("accent", null) ?: DEFAULT_ACCENT,
            DeckRotation.entries.find { it.name == values.getString("rotation", null) } ?: DeckRotation.AUTO,
            metrics = values.getStringSet("metrics", null)?.let { saved ->
                Metric.entries.filterTo(mutableSetOf()) { it.name in saved }
            }?.ifEmpty { null } ?: Metric.defaults,
            monitorPosition = MonitorPosition.entries.find { it.name == values.getString("monitorPosition", null) }
                ?: MonitorPosition.AUTO,
            meterBars = values.getBoolean("meterBars", true),
            showMonitor = values.getBoolean("showMonitor", true),
            showArtwork = values.getBoolean("showArtwork", true),
            reduceMotion = values.getBoolean("reduceMotion", false),
            checkUpdates = values.getBoolean("checkUpdates", true))
        set(value) {
            values.edit().putBoolean("light", value.light).putBoolean("haptics", value.haptics)
                .putBoolean("keepAwake", value.keepAwake).putString("accent", value.accent)
                .putString("rotation", value.rotation.name)
                .putStringSet("metrics", value.metrics.mapTo(mutableSetOf()) { it.name })
                .putString("monitorPosition", value.monitorPosition.name)
                .putBoolean("meterBars", value.meterBars)
                .putBoolean("showMonitor", value.showMonitor).putBoolean("showArtwork", value.showArtwork)
                .putBoolean("reduceMotion", value.reduceMotion).putBoolean("checkUpdates", value.checkUpdates).apply()
        }

    private fun key(): SecretKey {
        val store = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        val name = "ControlDeck.Device"
        (store.getKey(name, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").run {
            init(KeyGenParameterSpec.Builder(name, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .build())
            generateKey()
        }
    }
}
