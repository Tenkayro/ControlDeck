package com.controldeck.mobile.network

import okhttp3.OkHttpClient
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import java.net.URI
import java.security.MessageDigest
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.X509TrustManager

internal val secretPattern = Regex("[0-9a-f]{64}")
internal class DeckCertificateException(cause: Throwable? = null) :
    CertificateException("ControlDeck certificate could not be verified", cause)

internal data class Invitation(val endpoint: Endpoint, val code: String) {
    companion object {
        fun parse(text: String): Invitation {
            val uri = URI(text.trim())
            require(uri.scheme == "controldeck" && uri.path == "/pair" && uri.userInfo == null && uri.fragment == null)
            val query = uri.rawQuery.orEmpty().split('&').associate { it.substringBefore('=') to it.substringAfter('=', "") }
            val pin = query["pin"].orEmpty()
            val code = query["code"].orEmpty()
            require(pin.matches(secretPattern) && code.matches(secretPattern))
            val host = requireNotNull(uri.host)
            require(uri.port in 1..65535)
            return Invitation(Endpoint(host, uri.port, pin).also { it.url("pair") }, code)
        }
    }
}

internal fun Endpoint.withAddress(address: String): Endpoint {
    val parsed = ("https://" + address.trim()).toHttpUrlOrNull()
    require(parsed != null && parsed.encodedPath == "/" && parsed.query == null && parsed.fragment == null &&
        parsed.username.isEmpty() && parsed.password.isEmpty())
    val lookup = URI("https://" + address.trim())
    require(lookup.host != null && lookup.userInfo == null)
    return copy(host = parsed.host, port = if (lookup.port == -1) port else parsed.port)
}

internal fun pinnedTransport(endpoint: Endpoint): OkHttpClient {
    val pin = endpoint.pin.chunked(2).map { it.toInt(16).toByte() }.toByteArray()

    fun verify(certificate: X509Certificate?) {
        if (certificate == null) throw DeckCertificateException()
        try {
            certificate.checkValidity()
        } catch (error: CertificateException) {
            throw DeckCertificateException(error)
        }
        val actual = MessageDigest.getInstance("SHA-256").digest(certificate.encoded)
        if (!MessageDigest.isEqual(pin, actual)) throw DeckCertificateException()
    }

    val trust = object : X509TrustManager {
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {
            throw CertificateException("Client authentication is not supported")
        }
        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
            verify(chain?.firstOrNull())
        }
    }
    val tls = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust), null) }
    return OkHttpClient.Builder()
        .sslSocketFactory(tls.socketFactory, trust)
        .hostnameVerifier { hostname, session ->
            hostname == endpoint.host && runCatching {
                verify(session.peerCertificates.firstOrNull() as? X509Certificate)
            }.isSuccess
        }
        .connectTimeout(4, TimeUnit.SECONDS)
        .writeTimeout(4, TimeUnit.SECONDS)
        .readTimeout(5, TimeUnit.SECONDS)
        .pingInterval(5, TimeUnit.SECONDS)
        .followRedirects(false)
        .followSslRedirects(false)
        .retryOnConnectionFailure(false)
        .proxy(java.net.Proxy.NO_PROXY)
        .build()
}
