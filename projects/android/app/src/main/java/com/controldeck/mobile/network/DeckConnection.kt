package com.controldeck.mobile.network

import android.app.Application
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
    private var activeHold: HeldKey? = null
    private val reconnect = Runnable(::connect)
    private val heartbeat = Runnable(::checkHeartbeat)
    private val commandTimeout = Runnable(::commandTimedOut)
    private val holdHeartbeat = Runnable(::renewHold)

    private val _deck = MutableStateFlow(DeckState(
        connection = if (host == null) Connection.UNPAIRED else Connection.OFFLINE,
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
                host = paired
                _deck.value = DeckState(Connection.OFFLINE, _deck.value.configuration.takeIf { unchanged })
            } else _message.value = tr("error.pairSave")
        } else _message.value = failure
        showConnection(if (host == null) Connection.UNPAIRED else Connection.OFFLINE)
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
        showConnection(Connection.OFFLINE)
        retry = 0
        connect()
    }

    fun dismissMessage() { _message.value = null }

    fun cameraDenied() {
        _message.value = tr("error.cameraDenied")
    }

    fun press(profile: DeckProfile, page: DeckPage, index: Int, visibleRevision: String?): Boolean =
        sendPress("press", profile, page, index, visibleRevision) != null

    fun beginHold(profile: DeckProfile, page: DeckPage, index: Int, visibleRevision: String?): Long? {
        if (activeHold != null || visibleRevision == null) return null
        val id = sendPress("holdStart", profile, page, index, visibleRevision) ?: return null
        activeHold = HeldKey(id, visibleRevision)
        handler.postDelayed(holdHeartbeat, 400)
        return id
    }

    fun endHold(id: Long) {
        if (activeHold?.id != id) return
        activeHold = null
        handler.removeCallbacks(holdHeartbeat)
        socket?.send(JSONObject().put("type", "holdStop").put("holdId", id).put("sequence", ++sequence).toString())
    }

    private fun renewHold() {
        val hold = activeHold ?: return
        val connection = socket
        if (connection == null || connection.queueSize() > 0L || _deck.value.configuration?.revision != hold.revision ||
            SystemClock.elapsedRealtime() - lastLive > 1500L || lease.isEmpty()) {
            endHold(hold.id)
            return
        }
        val request = JSONObject().put("type", "holdRenew").put("holdId", hold.id).put("sequence", ++sequence)
            .put("revision", hold.revision).put("lease", lease)
        if (connection.send(request.toString())) handler.postDelayed(holdHeartbeat, 400) else endHold(hold.id)
    }

    private fun sendPress(type: String, profile: DeckProfile, page: DeckPage, index: Int, visibleRevision: String?): Long? {
        val connection = socket ?: return null
        val state = _deck.value
        val revision = state.configuration?.revision ?: return null
        if (revision != visibleRevision || state.connection != Connection.ONLINE || pendingSequence != null ||
            SystemClock.elapsedRealtime() - lastLive > 1500L || lease.isEmpty()) return null
        val id = ++sequence
        val request = JSONObject().put("type", type).put("revision", revision).put("profile", profile.id)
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
        if (!running || socket != null || pairingCall != null) return
        if (retry == 0) showConnection(Connection.CONNECTING)
        val transport = client ?: pinnedTransport(paired.endpoint).also { client = it }
        val request = Request.Builder().url(paired.endpoint.url("deck"))
            .header("Authorization", "Bearer ${paired.token}").build()
        socket = transport.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                handler.post {
                    if (socket != webSocket) return@post
                    sequence = 0
                    lastLive = SystemClock.elapsedRealtime()
                    handler.postDelayed(heartbeat, 2600)
                }
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                val parsed = runCatching {
                    val json = JSONObject(text)
                    val config = if (json.getString("type") == "configuration") Configuration.read(json) else null
                    json to config
                }
                handler.post {
                    if (socket != webSocket) return@post
                    val (json, configuration) = parsed.getOrElse {
                        disconnect()
                        showConnection(Connection.OFFLINE)
                        _message.value = tr(if (it is UnsupportedDeckProtocol) "error.protocol" else "error.invalidConfig")
                        return@post
                    }
                    readMessage(json, configuration, paired.endpoint.pin)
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

    private fun readMessage(message: JSONObject, configuration: Configuration?, pin: String) {
        when (message.optString("type")) {
            "configuration" -> if (configuration != null) {
                lastLive = SystemClock.elapsedRealtime()
                activeHold?.takeIf { it.revision != configuration.revision }?.let { endHold(it.id) }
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
                    endHold(message.optLong("sequence"))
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
        activeHold?.let { endHold(it.id) }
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
        _deck.value = _deck.value.copy(connection = connection, hardware = Hardware(), states = emptyMap())
    }

    private fun commandTimedOut() {
        pendingSequence?.let(::endHold)
        finishPress()
        _message.value = tr("error.noAck")
    }

    private data class HeldKey(val id: Long, val revision: String)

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
