package com.controldeck.mobile.deck

import org.json.JSONArray
import org.json.JSONObject
import com.controldeck.mobile.localization.Strings
import com.controldeck.mobile.localization.tr

internal const val DECK_COLUMNS = 5
internal const val DECK_ROWS = 3

data class DeckKey(
    val action: String = "",
    val label: String = "",
    val icon: String = "",
    val color: String = "#2A353D",
    val image: String? = null,
    val state: String = "",
    val iconSize: Int = 100,
    val iconColor: String? = null,
    val iconId: String? = null,
    val target: String? = null,
) {
    val hasContent get() = action.isNotEmpty() || label.isNotEmpty() || iconId != null || image != null
    val isNavigation get() = action.startsWith("nav.")
}

data class DeckPage(val id: String, val name: String, val keys: List<DeckKey>, val columns: Int, val rows: Int)
data class DeckProfile(
    val id: String,
    val name: String,
    val pages: List<DeckPage>,
    val folders: Map<String, List<DeckPage>> = emptyMap(),
)

data class Configuration(val revision: String, val profiles: List<DeckProfile>, val pcName: String) {
    companion object {
        fun read(json: JSONObject): Configuration {
            if (json.getInt("protocol") != 1) throw UnsupportedDeckProtocol()
            return Configuration(json.getString("revision"), json.getJSONArray("profiles").objects { profile ->
                val profileName = Strings.lookup(profile.optString("nameKey")) ?: profile.getString("name")
                val folders = profile.optJSONArray("folders")?.objects { folder ->
                    folder.getString("id") to readPages(folder.getJSONArray("pages"))
                }.orEmpty().toMap()
                DeckProfile(profile.getString("id"), profileName, readPages(profile.getJSONArray("pages")), folders)
            }.also { require(it.isNotEmpty()) }, json.optString("pcName").trim().take(64))
        }

        private fun readPages(pages: JSONArray): List<DeckPage> = pages.objects { page ->
            val pageKey = page.optString("nameKey")
            val pageName = if (Strings.lookup(pageKey) != null) tr(pageKey, 1) else page.getString("name")
            val columns = page.optInt("columns", DECK_COLUMNS)
            val capacity = page.optInt("tilesPerScreen", DECK_COLUMNS * DECK_ROWS)
            require(columns in 1..10 && capacity in columns..(columns * 6))
            val tileCount = page.optInt("tileCount", capacity)
            require(tileCount in 1..capacity)
            DeckPage(page.getString("id"), pageName, page.getJSONArray("keys").objects { key ->
                DeckKey(
                    action = key.getString("action"),
                    label = Strings.lookup(key.optString("labelKey")) ?: key.getString("label"),
                    icon = key.getString("icon"),
                    color = key.getString("color"),
                    image = if (key.isNull("image")) null else key.getString("image"),
                    state = key.getString("state"),
                    iconSize = key.optInt("iconSize", 100).coerceIn(60, 160),
                    iconColor = if (key.isNull("iconColor")) null else key.getString("iconColor"),
                    iconId = key.optString("iconId").takeIf { it.isNotBlank() && it != "null" },
                    target = if (key.isNull("target")) null else key.getString("target").takeIf { it.isNotBlank() },
                )
            }.also { require(it.size == maxOf(15, capacity)) }.take(tileCount), columns, (capacity + columns - 1) / columns)
        }.also { require(it.isNotEmpty()) }

        private fun <T> JSONArray.objects(read: (JSONObject) -> T): List<T> =
            List(length()) { index -> read(getJSONObject(index)) }
    }
}

data class Hardware(
    val cpu: Int? = null,
    val gpu: Int? = null,
    val ram: Int? = null,
    val ramGiB: Double? = null,
    val gpuCelsius: Int? = null,
    val usedGiB: Double? = null,
    val downloadBps: Long? = null,
    val uploadBps: Long? = null,
    val uptimeMinutes: Long? = null,
) {
    companion object {
        fun read(json: JSONObject) = Hardware(
            json.percent("cpu"), json.percent("gpu"), json.percent("ram"),
            json.optDouble("ramGiB").takeIf { it.isFinite() },
            json.optInt("gpuCelsius", -1).takeIf { it in 1..149 },
            json.optDouble("usedGiB").takeIf { it.isFinite() && it >= 0 },
            json.optLong("downloadBps", -1).takeIf { it >= 0 },
            json.optLong("uploadBps", -1).takeIf { it >= 0 },
            json.optLong("uptimeMinutes", -1).takeIf { it >= 0 },
        )

        private fun JSONObject.percent(name: String): Int? = optInt(name, -1).takeIf { it in 0..100 }
    }
}

enum class Connection { UNPAIRED, PAIRING, CONNECTING, ONLINE, OFFLINE, DISCONNECTED, REVOKED, UNTRUSTED }

data class Song(val title: String, val artist: String, val playing: Boolean, val cover: androidx.compose.ui.graphics.ImageBitmap?)

data class DeckState(
    val connection: Connection = Connection.UNPAIRED,
    val configuration: Configuration? = null,
    val hardware: Hardware = Hardware(),
    val states: Map<String, String> = emptyMap(),
    val pending: Boolean = false,
    val song: Song? = null,
)

internal class UnsupportedDeckProtocol : IllegalArgumentException()
internal const val DEFAULT_ACCENT = "#78E0C1"
enum class DeckRotation(val label: String, val orientation: Int) {
    AUTO("rotation.auto", android.content.pm.ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR),
    PORTRAIT("rotation.portrait", android.content.pm.ActivityInfo.SCREEN_ORIENTATION_PORTRAIT),
    LANDSCAPE("rotation.landscape", android.content.pm.ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE),
    REVERSE_PORTRAIT("rotation.reversePortrait", android.content.pm.ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT),
    REVERSE_LANDSCAPE("rotation.reverseLandscape", android.content.pm.ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE)
}

enum class MonitorPosition(val label: String) {
    AUTO("monitor.auto"), TOP("monitor.top"), BOTTOM("monitor.bottom"), LEFT("monitor.left"), RIGHT("monitor.right")
}

data class LocalPreferences(val light: Boolean = false, val haptics: Boolean = true, val keepAwake: Boolean = false,
    val accent: String = DEFAULT_ACCENT, val rotation: DeckRotation = DeckRotation.AUTO,
    val monitorPosition: MonitorPosition = MonitorPosition.AUTO,
    val metrics: Set<Metric> = Metric.defaults, val meterBars: Boolean = true,
    val showMonitor: Boolean = true, val showArtwork: Boolean = true,
    val reduceMotion: Boolean = false, val checkUpdates: Boolean = true)
