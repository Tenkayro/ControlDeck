package com.controldeck.mobile.deck

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.disabled
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.controldeck.mobile.network.DeckConnection
import com.controldeck.mobile.localization.tr
import com.controldeck.mobile.updates.AppUpdates
import kotlinx.coroutines.launch

private val dark = darkColorScheme(
    primary = Color(0xFF78E0C1), onPrimary = Color(0xFF0C3129),
    background = Color.Black, onBackground = Color(0xFFF4F4F4),
    surface = Color(0xFF15171A), onSurface = Color(0xFFF4F4F4),
    surfaceVariant = Color(0xFF24272B), onSurfaceVariant = Color(0xFFBFC3CA),
    surfaceContainerLowest = Color.Black, surfaceContainerLow = Color(0xFF0D0E10),
    surfaceContainer = Color(0xFF15171A), surfaceContainerHigh = Color(0xFF1B1E22),
    surfaceContainerHighest = Color(0xFF24272B), outline = Color(0xFF777E88), outlineVariant = Color(0xFF383C42),
)
private val light = lightColorScheme(
    primary = Color(0xFF126F59), onPrimary = Color.White,
    background = Color(0xFFF3F6F7), onBackground = Color(0xFF152730),
    surface = Color.White, onSurface = Color(0xFF152730),
    onSurfaceVariant = Color(0xFF4C626C), outlineVariant = Color(0xFFD5E0E4),
)

@Composable
internal fun DeckScreen(connection: DeckConnection, updates: AppUpdates, installUpdate: () -> Unit,
    scan: () -> Unit, keepAwake: (Boolean) -> Unit) {
    val deck by connection.deck.collectAsStateWithLifecycle()
    val preferences by connection.preferences.collectAsStateWithLifecycle()
    val selection by connection.selection.collectAsStateWithLifecycle()
    val message by connection.message.collectAsStateWithLifecycle()
    val update by updates.status.collectAsStateWithLifecycle()
    val snackbar = remember { SnackbarHostState() }
    var dialog by rememberSaveable { mutableStateOf("") }

    LaunchedEffect(preferences.keepAwake) { keepAwake(preferences.keepAwake) }
    LaunchedEffect(update.version, dialog) {
        val version = update.version ?: return@LaunchedEffect
        if (dialog == "updates") updates.acknowledgeNotice(version)
        else if (dialog.isEmpty() && updates.acknowledgeNotice(version)) dialog = "updateNotice"
    }
    LaunchedEffect(message) {
        message?.let {
            snackbar.showSnackbar(it, withDismissAction = true)
            connection.dismissMessage()
        }
    }
    val haptic = LocalHapticFeedback.current
    val profiles = deck.configuration?.profiles.orEmpty()
    val profile = profiles.firstOrNull { it.id == selection.first } ?: profiles.firstOrNull()
    val pageIds = remember(profile?.pages) { profile?.pages.orEmpty().map { it.id } }
    val pager = if (profile == null) null else key(profile.id, pageIds) {
        rememberPagerState(pageIds.indexOfFirst { it == selection.second }.coerceAtLeast(0)) { pageIds.size }
    }
    val selectedPage = pager?.let { profile?.pages?.getOrNull(it.settledPage) }
    val scope = rememberCoroutineScope()
    LaunchedEffect(pager) {
        if (pager != null && profile != null) {
            snapshotFlow { pager.settledPage }.collect { index ->
                pageIds.getOrNull(index)?.let { connection.select(profile.id, it) }
            }
        }
    }
    MaterialTheme(colorScheme = remember(preferences.light, preferences.accent) { deckColors(preferences) }) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background).windowInsetsPadding(WindowInsets.safeDrawing)) {
            Column(
                Modifier.fillMaxSize().padding(horizontal = 14.dp, vertical = 5.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    if (profile != null && selectedPage != null) {
                        Selector(tr("deck.profile"), profile.name, profiles, { it.name }) {
                            if (it.id != profile.id) connection.select(it.id, it.pages.first().id)
                        }
                        if (profile.pages.size > 1)
                            Selector(tr("deck.page"), selectedPage.name, profile.pages, { it.name }) { page ->
                                scope.launch { pager.scrollToPage(pageIds.indexOf(page.id)) }
                            }
                    } else {
                        Text(tr("app.name"), color = MaterialTheme.colorScheme.onBackground,
                            fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(start = 4.dp))
                    }
                    Spacer(Modifier.weight(1f))
                    Status(deck.connection)
                    val settingsLabel = tr("app.settings")
                    TextButton(onClick = { dialog = "settings" }, modifier = Modifier.size(48.dp, 44.dp).semantics { contentDescription = settingsLabel },
                        contentPadding = PaddingValues(0.dp)) {
                        FluentIcon("Settings", MaterialTheme.colorScheme.primary)
                    }
                }

                if (profile == null || pager == null) {
                    Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
                        if (deck.connection == Connection.UNPAIRED || deck.connection == Connection.REVOKED ||
                            deck.connection == Connection.UNTRUSTED) {
                            Button(onClick = { dialog = "pair" }) { Text(tr("devices.pair")) }
                        } else Text(if (deck.connection == Connection.OFFLINE) tr("devices.offlineHint")
                            else tr("devices.loading"), color = MaterialTheme.colorScheme.onSurfaceVariant)
                    }
                } else {
                    HorizontalPager(state = pager, modifier = Modifier.weight(1f).fillMaxWidth(),
                        pageSpacing = 8.dp, key = { pageIds[it] }) { screen ->
                        val page = profile.pages[screen]
                        DeckGrid(page, deck, !pager.isScrollInProgress, press = { index ->
                            if (connection.press(profile, page, index, deck.configuration?.revision) && preferences.haptics)
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        }, beginHold = { index ->
                            connection.beginHold(profile, page, index, deck.configuration?.revision)?.also {
                                if (preferences.haptics) haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            }
                        }, endHold = connection::endHold)
                    }
                    MonitorBar(deck.hardware)
                }
            }
            SnackbarHost(snackbar, Modifier.align(Alignment.BottomCenter).padding(10.dp))
        }

        when (dialog) {
            "settings" -> SettingsDialog(preferences, connection.address, connection::setPreferences, { dialog = it })
            "updates", "updateNotice" -> {
                val automatic = dialog == "updateNotice"
                UpdatesDialog(update, automatic, updates::check, installUpdate) { dialog = if (automatic) "" else "settings" }
            }
            "pair" -> PairDialog(deck.connection, scan, connection::pair) { dialog = "" }
            "accent" -> AccentDialog(preferences, { connection.setPreferences(preferences.copy(accent = it)) }) { dialog = "settings" }
            "address" -> AddressDialog(connection.address.orEmpty(), connection::updateAddress) { dialog = "settings" }
            "forget" -> AlertDialog(
                onDismissRequest = { dialog = "settings" },
                title = { Text(tr("devices.forgetTitle")) },
                text = { Text(tr("devices.forgetHint")) },
                confirmButton = { TextButton(onClick = { connection.forget(); dialog = "" }) { Text(tr("devices.forget")) } },
                dismissButton = { TextButton(onClick = { dialog = "settings" }) { Text(tr("app.cancel")) } },
            )
        }
    }
}

@Composable
private fun Status(connection: Connection) {
    val label = when (connection) {
        Connection.UNPAIRED -> tr("devices.unpaired")
        Connection.PAIRING -> tr("devices.pairing")
        Connection.CONNECTING -> tr("devices.connecting")
        Connection.ONLINE -> tr("devices.online")
        Connection.OFFLINE -> tr("devices.offline")
        Connection.REVOKED -> tr("devices.revoked")
        Connection.UNTRUSTED -> tr("devices.untrusted")
    }
    val color = when (connection) {
        Connection.ONLINE -> MaterialTheme.colorScheme.primary
        Connection.REVOKED, Connection.UNTRUSTED -> MaterialTheme.colorScheme.error
        else -> MaterialTheme.colorScheme.onSurfaceVariant
    }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        Box(Modifier.size(7.dp).background(color, CircleShape))
        Text(label, color = color, style = MaterialTheme.typography.labelMedium, maxLines = 1)
    }
}

@Composable
private fun <T> Selector(category: String, current: String, options: List<T>, name: (T) -> String, choose: (T) -> Unit) {
    var open by remember { mutableStateOf(false) }
    TextButton(onClick = { open = true }, modifier = Modifier.height(44.dp),
        contentPadding = PaddingValues(horizontal = 7.dp)) {
        Text(current, maxLines = 1, overflow = TextOverflow.Ellipsis,
            modifier = Modifier.widthIn(max = 125.dp).semantics { contentDescription = tr("deck.selected", category, current) },
            fontWeight = FontWeight.SemiBold)
        FluentIcon("ChevronDown", MaterialTheme.colorScheme.primary, Modifier.padding(start = 4.dp), 12.sp)
    }
    if (open) AlertDialog(onDismissRequest = { open = false }, title = { Text(category) },
        text = {
            LazyColumn(Modifier.fillMaxWidth().heightIn(max = 220.dp)) {
                items(options) { option ->
                    Text(name(option), Modifier.fillMaxWidth()
                        .clickable(role = Role.Button) { choose(option); open = false }.padding(vertical = 12.dp))
                }
            }
        }, confirmButton = { TextButton(onClick = { open = false }) { Text(tr("app.cancel")) } })
}

@Composable
private fun DeckGrid(page: DeckPage, deck: DeckState, settled: Boolean, press: (Int) -> Unit,
    beginHold: (Int) -> Long?, endHold: (Long) -> Unit) {
    val online = settled && deck.connection == Connection.ONLINE
    val level = deck.states["audio.level"]?.toIntOrNull()
    Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(7.dp)) {
        repeat(DECK_ROWS) { row ->
            Row(Modifier.fillMaxWidth().weight(1f), horizontalArrangement = Arrangement.spacedBy(7.dp)) {
                repeat(DECK_COLUMNS) { column ->
                    val index = row * DECK_COLUMNS + column
                    val tile = page.keys.getOrNull(index)
                    val size = Modifier.weight(1f).fillMaxHeight()
                    if (tile == null) Spacer(size)
                    else {
                        val hold = tile.action == "discord.pushToTalk" || tile.action == "discord.pushToMute"
                        val enabled = online && tile.action.isNotEmpty() && (hold || !deck.pending)
                        DeckTile(tile, deck.states[tile.state], level, enabled, size,
                            beginHold = if (hold) ({ beginHold(index) }) else null, endHold = endHold) { press(index) }
                    }
                }
            }
        }
    }
}

@Composable
private fun DeckTile(key: DeckKey, state: String?, level: Int?, enabled: Boolean, modifier: Modifier,
    beginHold: (() -> Long?)?, endHold: (Long) -> Unit, press: () -> Unit) {
    val hasContent = key.action.isNotEmpty() || key.label.isNotEmpty() || key.iconId != null || key.image != null
    val colors = MaterialTheme.colorScheme
    val fill = if (!hasContent) colors.surfaceContainerLowest else if (key.color.equals("#2A353D", ignoreCase = true)) colors.surface
    else remember(key.color, colors.surface) {
        runCatching { Color(android.graphics.Color.parseColor(key.color)) }.getOrDefault(colors.surface)
    }
    val textColor = if (!hasContent) colors.onSurfaceVariant else if (fill.luminance() > 0.179f) Color.Black else Color.White
    var holding by remember(key.action) { mutableStateOf(false) }
    val active = state == "on" || holding
    val activeColor = readableAccent(colors.primary, fill, textColor == Color.Black)
    val outline = if (active) activeColor else colors.outlineVariant
    val statusText = when (state) {
        "on" -> when (key.action) {
            "audio.mute", "audio.mic", "obs.mute" -> tr("status.muted")
            "obs.record" -> tr("status.recording")
            "obs.recordPause" -> tr("status.paused")
            "obs.stream" -> tr("status.live")
            "media.play", "obs.media" -> tr("status.playing")
            else -> tr("status.active")
        }
        "off", null -> ""
        "unavailable" -> tr("status.unavailable")
        else -> (state.trimEnd('%', ' ').trim().toIntOrNull() ?: level)?.let { tr("status.percent", it) }.orEmpty()
    }
    val shape = RoundedCornerShape(7.dp)
    val interactive = enabled && state != "unavailable"
    val start by rememberUpdatedState(beginHold)
    val stop by rememberUpdatedState(endHold)
    val behavior = if (beginHold == null) Modifier.clickable(enabled = interactive, role = Role.Button, onClick = press)
    else Modifier.semantics {
        role = Role.Button
        if (!interactive) disabled()
    }.pointerInput(key.action, interactive) {
        if (interactive) detectTapGestures(onPress = {
            val id = start?.invoke()
            if (id != null) {
                holding = true
                try { tryAwaitRelease() }
                finally { holding = false; stop(id) }
            }
        })
    }
    Box(
        modifier.clip(shape).background(fill).border(if (active) 2.dp else 1.dp, outline, shape)
            .then(behavior).padding(3.dp),
        contentAlignment = Alignment.Center,
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(2.dp)) {
            val bitmap = remember(key.image) {
                key.image?.let {
                    runCatching {
                        val bytes = Base64.decode(it, Base64.DEFAULT)
                        BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
                    }.getOrNull()
                }
            }
            if (bitmap != null) Image(bitmap, null, Modifier.size(28.dp))
            else if (hasContent) FluentIcon(key.iconId ?: "Grid", textColor, size = 27.sp)
            if (key.label.isNotEmpty())
                Text(key.label, color = textColor, fontSize = 12.sp, lineHeight = 13.sp,
                    fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (statusText.isNotEmpty())
                Text(statusText, color = if (active) activeColor else textColor, fontSize = 10.sp,
                    lineHeight = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun MonitorBar(hardware: Hardware) {
    Row(Modifier.fillMaxWidth().padding(vertical = 3.dp, horizontal = 2.dp), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        Meter(tr("status.cpu"), hardware.cpu, Modifier.weight(1f))
        Meter(tr("status.gpu"), hardware.gpu, Modifier.weight(1f), hardware.gpuCelsius?.let { tr("status.celsius", it) })
        Meter(tr("status.ram"), hardware.ram, Modifier.weight(1f), hardware.ramGiB?.let { tr("status.gib", it) })
    }
}

@Composable
private fun Meter(name: String, value: Int?, modifier: Modifier, detail: String? = null) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(3.dp)) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(name, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
            val text = value?.let { tr("status.percent", it) } ?: tr("status.noMeasurement")
            Text(if (detail == null) text else tr("status.meterDetail", text, detail), color = MaterialTheme.colorScheme.onBackground,
                style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        LinearProgressIndicator(progress = { (value ?: 0) / 100f }, modifier = Modifier.fillMaxWidth().height(3.dp),
            trackColor = MaterialTheme.colorScheme.outlineVariant, gapSize = 0.dp, drawStopIndicator = {})
    }
}


internal fun parseAccent(value: String): Color = runCatching {
    Color(android.graphics.Color.parseColor(value)).copy(alpha = 1f)
}.getOrDefault(Color(0xFF78E0C1))

private fun deckColors(preferences: LocalPreferences): androidx.compose.material3.ColorScheme {
    val base = if (preferences.light) light else dark
    val accent = readableAccent(parseAccent(preferences.accent), base.background, preferences.light)
    val onAccent = if (accent.luminance() > .179f) Color.Black else Color.White
    val subtle = lerp(base.surface, accent, if (preferences.light) .15f else .23f)
    return base.copy(primary = accent, onPrimary = onAccent, secondary = accent, onSecondary = onAccent,
        tertiary = accent, onTertiary = onAccent, primaryContainer = subtle, onPrimaryContainer = base.onSurface,
        secondaryContainer = subtle, onSecondaryContainer = base.onSurface, surfaceTint = accent,
        inversePrimary = readableAccent(parseAccent(preferences.accent), base.inverseSurface, !preferences.light))
}

private fun readableAccent(accent: Color, background: Color, darken: Boolean): Color {
    var result = accent
    val lightness = background.luminance()
    val destination = if (darken) Color.Black else Color.White
    repeat(25) {
        val foreground = result.luminance()
        val contrast = (maxOf(lightness, foreground) + .05f) / (minOf(lightness, foreground) + .05f)
        if (contrast >= 4.5f) return result
        result = lerp(result, destination, .15f)
    }
    return destination
}
