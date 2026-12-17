package com.controldeck.mobile.network

import android.app.Application
import android.graphics.BitmapFactory
import android.util.Base64
import androidx.compose.ui.graphics.asImageBitmap
import com.controldeck.mobile.deck.Song
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import androidx.lifecycle.AndroidViewModel
import com.controldeck.mobile.deck.Configuration
import com.controldeck.mobile.deck.Connection
import com.controldeck.mobile.deck.DeckPage
import com.controldeck.mobile.deck.DeckProfile
import com.controldeck.mobile.deck.DeckState
import com.controldeck.mobile.deck.Hardware
import com.controldeck.mobile.deck.LocalPreferences
import com.controldeck.mobile.deck.Metric
import com.controldeck.mobile.deck.UnsupportedDeckProtocol
import com.controldeck.mobile.localization.Strings
import com.controldeck.mobile.localization.tr
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import okhttp3.Call
import okhttp3.Callback
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.io.IOException
import javax.net.ssl.SSLPeerUnverifiedException

internal class DeckConnection(application: Application) : AndroidViewModel(application) {
    private val store = DeviceStore(application)
    private val handler = Handler(Looper.getMainLooper())
    private var host = store.pairedHost()
    private var client: OkHttpClient? = null
    private var socket: WebSocket? = null
    private var pairingCall: Call? = null
    private var running = false
    private var retry = 0
    private var lease = ""
    private var lastLive = 0L
    private var sequence = 0L
    private var pendingSequence: Long? = null
    private val reconnect = Runnable(::connect)
    private val heartbeat = Runnable(::checkHeartbeat)
    private val commandTimeout = Runnable(::commandTimedOut)

    private val _deck = MutableStateFlow(DeckState(
        connection = idleState(),
        configuration = host?.let { store.readConfiguration(it.endpoint.pin) },
    ))
    val deck = _deck.asStateFlow()
    private val _preferences = MutableStateFlow(store.preferences)
    val preferences = _preferences.asStateFlow()
    private val _selection = MutableStateFlow(store.selection)
    val selection = _selection.asStateFlow()
    private val _message = MutableStateFlow<String?>(null)
    val message = _message.asStateFlow()
    val address: String?
        get() = host?.endpoint?.let { "${it.host}:${it.port}" }

    private fun idleState() = when {
        host == null -> Connection.UNPAIRED
        store.paused -> Connection.DISCONNECTED
        else -> Connection.OFFLINE
    }

    fun pauseConnection() {
        if (host == null || pairingCall != null) return
        store.paused = true
        disconnect()
        showConnection(Connection.DISCONNECTED)
    }

    fun resumeConnection() {
        if (host == null || pairingCall != null) return
        store.paused = false
        disconnect()
        retry = 0
        connect()
    }

    fun start() {
        running = true
        if (_deck.value.connection !in setOf(Connection.REVOKED, Connection.UNTRUSTED)) connect()
    }

    fun stop() {
        running = false
        disconnect()
        if (_deck.value.connection in setOf(Connection.ONLINE, Connection.CONNECTING)) showConnection(Connection.OFFLINE)
    }

    fun setPreferences(value: LocalPreferences) {
        store.preferences = value
        _preferences.value = value
        sendPreview()
    }

    private var viewport: Triple<Int, Int, Boolean>? = null

    fun previewSize(width: Int, height: Int, portrait: Boolean) {
        if (width <= 0 || height <= 0) return
        viewport = Triple(width, height, portrait)
        sendPreview()
    }

    private fun sendPreview() {
        val (width, height, portrait) = viewport ?: return
        val prefs = _preferences.value
        val metrics = Metric.entries.filter { prefs.showMonitor && it in prefs.metrics }.map { it.name }
        val display = JSONObject().put("width", width).put("height", height).put("portrait", portrait)
            .put("position", prefs.monitorPosition.name).put("metrics", org.json.JSONArray(metrics))
            .put("bars", prefs.meterBars).put("artwork", prefs.showArtwork)
            .put("light", prefs.light).put("accent", prefs.accent)
        socket?.send(JSONObject().put("type", "preview").put("display", display).toString())
    }

    fun select(profileId: String, pageId: String) {
        val selected = profileId to pageId
        if (_selection.value == selected) return
        store.selection = selected
        _selection.value = selected
    }

    fun pair(text: String) {
        val invite = runCatching { Invitation.parse(text) }.getOrElse {
            _message.value = tr("error.invalidLink")
            return
        }
        disconnect()
        pairingCall?.cancel()
        showConnection(Connection.PAIRING)
        val transport = pinnedTransport(invite.endpoint)
        val name = listOf(Build.MANUFACTURER, Build.MODEL).filter { it.isNotBlank() }.distinct()
            .joinToString(" ").take(80).ifBlank { tr("devices.androidName") }
        val payload = JSONObject().put("code", invite.code).put("name", name)
        val request = Request.Builder().url(invite.endpoint.url("pair"))
            .post(payload.toString().toRequestBody("application/json".toMediaType())).build()
        val attempt = transport.newCall(request)
        pairingCall = attempt
        attempt.enqueue(object : Callback {
            override fun onFailure(call: Call, e: IOException) {
                val message = if (untrusted(e)) tr("error.certificate")
                    else tr("error.pcUnreachable")
                handler.post { completePair(transport, attempt, null, message) }
            }

            override fun onResponse(call: Call, response: Response) {
                response.use {
                    val token = if (it.isSuccessful) runCatching {
                        JSONObject(it.body?.string().orEmpty()).getString("token").takeIf(secretPattern::matches)
                    }.getOrNull() else null
                    handler.post {
                        completePair(transport, attempt, token?.let { PairedHost(invite.endpoint, it) },
                            if (response.code == 401) tr("error.codeRejected")
                            else tr("error.pairRejected"))
                    }
                }
            }
        })
    }

    private fun completePair(transport: OkHttpClient, attempt: Call, paired: PairedHost?, failure: String) {
        close(transport)
        if (pairingCall != attempt) return
        pairingCall = null
        if (paired != null) {
            val saved = runCatching { store.setPairedHost(paired) }.isSuccess
            if (saved) {
                val unchanged = host?.endpoint?.pin == paired.endpoint.pin
                store.paused = false
                host = paired
                _deck.value = DeckState(Connection.OFFLINE, _deck.value.configuration.takeIf { unchanged })
            } else _message.value = tr("error.pairSave")
        } else _message.value = failure
        showConnection(idleState())
        retry = 0
        connect()
    }

    fun forget() {
        disconnect()
        pairingCall?.cancel()
        pairingCall = null
        if (runCatching { store.clear() }.isFailure) {
            _message.value = tr("error.forget")
            connect()
            return
        }
        host = null
        _selection.value = null to null
        _deck.value = DeckState()
    }

    fun updateAddress(input: String) {
        val current = host ?: return
        val updated = runCatching {
            current.copy(endpoint = current.endpoint.withAddress(input)).also(store::setPairedHost)
        }.getOrElse {
            _message.value = tr("error.address")
            return
        }
        disconnect()
        host = updated
        showConnection(idleState())
        retry = 0
        connect()
    }

    fun dismissMessage() { _message.value = null }

    fun cameraDenied() {
        _message.value = tr("error.cameraDenied")
    }

    fun press(profile: DeckProfile, page: DeckPage, index: Int, visibleRevision: String?): Boolean =
        sendPress(profile, page, index, visibleRevision) != null

    private fun sendPress(profile: DeckProfile, page: DeckPage, index: Int, visibleRevision: String?): Long? {
        val connection = socket ?: return null
        val state = _deck.value
        val revision = state.configuration?.revision ?: return null
        if (revision != visibleRevision || state.connection != Connection.ONLINE || pendingSequence != null ||
            SystemClock.elapsedRealtime() - lastLive > 1500L || lease.isEmpty()) return null
        val id = ++sequence
        val request = JSONObject().put("type", "press").put("revision", revision).put("profile", profile.id)
            .put("page", page.id).put("index", index).put("lease", lease).put("sequence", id)
        if (connection.queueSize() > 0L || !connection.send(request.toString())) {
            disconnect()
            scheduleRetry()
            return null
        }
        pendingSequence = id
        _deck.value = state.copy(pending = true)
        handler.postDelayed(commandTimeout, 7000)
        return id
    }

    private fun connect() {
        handler.removeCallbacks(reconnect)
        val paired = host ?: return
        if (!running || store.paused || socket != null || pairingCall != null) return
        if (retry == 0) showConnection(Connection.CONNECTING)
        val transport = client ?: pinnedTransport(paired.endpoint).also { client = it }
        val request = Request.Builder().url(paired.endpoint.url("deck"))
            .header("Authorization", "Bearer ${paired.token}").build()
        socket = transport.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                handler.post {
                    if (socket != webSocket) return@post
                    sendPreview()
                    sequence = 0
                    lastLive = SystemClock.elapsedRealtime()
                    handler.postDelayed(heartbeat, 2600)
                }
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                val parsed = runCatching {
                    val json = JSONObject(text)
                    val config = if (json.getString("type") == "configuration") Configuration.read(json) else null
                    val song = if (json.optString("type") == "spotify") json.optJSONObject("song")?.let(::parseSong) else null
                    Triple(json, config, song)
                }
                handler.post {
                    if (socket != webSocket) return@post
                    val (json, configuration, song) = parsed.getOrElse {
                        disconnect()
                        showConnection(Connection.OFFLINE)
                        _message.value = tr(if (it is UnsupportedDeckProtocol) "error.protocol" else "error.invalidConfig")
                        return@post
                    }
                    if (json.optString("type") == "spotify") _deck.value = _deck.value.copy(song = song)
                    else readMessage(json, configuration, paired.endpoint.pin)
                }
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                handler.post { lost(webSocket, response?.code == 401, untrusted(t)) }
            }

            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
                handler.post { lost(webSocket) }
            }
        })
    }

    // Decode on the socket reader thread once per update, never during composition.
    private fun parseSong(data: JSONObject): Song {
        val cover = runCatching {
            val encoded = data.optString("cover")
            if (encoded.length !in 8..200000) return@runCatching null
            val bytes = Base64.decode(encoded, Base64.DEFAULT)
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
            if (bounds.outWidth !in 1..160 || bounds.outHeight !in 1..160) return@runCatching null
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
        }.getOrNull()
        return Song(data.optString("title"), data.optString("artist"), data.optBoolean("playing"), cover)
    }

    private fun readMessage(message: JSONObject, configuration: Configuration?, pin: String) {
        when (message.optString("type")) {
            "configuration" -> if (configuration != null) {
                lastLive = SystemClock.elapsedRealtime()
                _deck.value = _deck.value.copy(configuration = configuration)
                runCatching { store.saveConfiguration(message, pin) }
            }
            "live" -> {
                val hardware = message.optJSONObject("hardware") ?: return
                val states = message.optJSONObject("states") ?: return
                lease = message.optString("lease")
                lastLive = SystemClock.elapsedRealtime()
                retry = 0
                _deck.value = _deck.value.copy(connection = Connection.ONLINE, hardware = Hardware.read(hardware),
                    states = states.keys().asSequence().associateWith { states.optString(it) })
            }
            "result" -> if (message.optLong("sequence") == pendingSequence) {
                finishPress()
                if (!message.isNull("error")) {
                    _message.value = localizedResult(message, "error") ?: tr("error.actionFailed")
                } else {
                    localizedResult(message, "notice")?.let { _message.value = it }
                }
            }
        }
    }

    private fun localizedResult(message: JSONObject, field: String): String? {
        val key = message.optString(field + "Key")
        if (Strings.lookup(key) == null) return null
        val args = message.optJSONArray(field + "Args")
        return tr(key, *Array(args?.length() ?: 0) { args?.opt(it) })
    }

    private fun checkHeartbeat() {
        if (socket == null) return
        val elapsed = SystemClock.elapsedRealtime() - lastLive
        if (elapsed >= 2600L) {
            disconnect()
            scheduleRetry()
        } else handler.postDelayed(heartbeat, 2600L - elapsed)
    }

    private fun lost(webSocket: WebSocket, revoked: Boolean = false, pinMismatch: Boolean = false) {
        if (socket != webSocket) return
        disconnect()
        when {
            revoked -> showConnection(Connection.REVOKED)
            pinMismatch -> showConnection(Connection.UNTRUSTED)
            else -> scheduleRetry()
        }
    }

    private fun scheduleRetry() {
        showConnection(Connection.OFFLINE)
        if (running) {
            val delay = 1000L shl retry.coerceAtMost(3)
            retry++
            handler.postDelayed(reconnect, delay)
        }
    }

    private fun disconnect() {
        val oldSocket = socket
        socket = null
        client?.let { close(it, oldSocket) }
        client = null
        handler.removeCallbacks(reconnect)
        handler.removeCallbacks(heartbeat)
        lease = ""
        if (pendingSequence != null) commandTimedOut()
    }

    private fun showConnection(connection: Connection) {
        _deck.value = _deck.value.copy(connection = connection, hardware = Hardware(), states = emptyMap(), song = null)
    }

    private fun commandTimedOut() {
        finishPress()
        _message.value = tr("error.noAck")
    }


    private fun finishPress() {
        handler.removeCallbacks(commandTimeout)
        pendingSequence = null
        _deck.value = _deck.value.copy(pending = false)
    }

    private fun close(transport: OkHttpClient, connection: WebSocket? = null) {
        val executor = transport.dispatcher.executorService
        executor.execute {
            try {
                connection?.cancel()
                transport.connectionPool.evictAll()
            } finally {
                executor.shutdown()
            }
        }
    }

    private fun untrusted(error: Throwable): Boolean =
        generateSequence(error) { it.cause }.any { it is SSLPeerUnverifiedException || it is DeckCertificateException }

    override fun onCleared() {
        stop()
        pairingCall?.cancel()
        pairingCall = null
        handler.removeCallbacksAndMessages(null)
    }
}
