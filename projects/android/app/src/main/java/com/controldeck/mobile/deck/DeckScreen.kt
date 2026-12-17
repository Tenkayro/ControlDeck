package com.controldeck.mobile.deck

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.Image
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.snap
import androidx.compose.animation.core.spring
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.offset
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.animateIntOffsetAsState
import androidx.compose.runtime.SideEffect
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.zIndex
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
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
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.LocalContentColor
import androidx.compose.runtime.CompositionLocalProvider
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
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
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
    background = Color(0xFF090909), onBackground = Color(0xFFF4F4F4),
    surface = Color(0xFF1B1B1B), onSurface = Color(0xFFF4F4F4),
    surfaceVariant = Color(0xFF252525), onSurfaceVariant = Color(0xFFBFC3CA),
    surfaceContainerLowest = Color(0xFF101010), surfaceContainerLow = Color(0xFF0D0E10),
    surfaceContainer = Color(0xFF1B1B1B), surfaceContainerHigh = Color(0xFF1B1E22),
    surfaceContainerHighest = Color(0xFF252525), outline = Color(0xFF777E88), outlineVariant = Color(0xFF383838),
)
private val light = lightColorScheme(
    primary = Color(0xFF126F59), onPrimary = Color.White,
    background = Color(0xFFFAFAFA), onBackground = Color(0xFF171717),
    surface = Color.White, onSurface = Color(0xFF152730),
    onSurfaceVariant = Color(0xFF4C626C), outlineVariant = Color(0xFFE0E0E0),
)

@Composable
internal fun DeckScreen(connection: DeckConnection, updates: AppUpdates, installUpdate: () -> Unit,
    scan: () -> Unit, rotate: (Int) -> Unit, keepAwake: (Boolean) -> Unit) {
    val deck by connection.deck.collectAsStateWithLifecycle()
    val preferences by connection.preferences.collectAsStateWithLifecycle()
    val selection by connection.selection.collectAsStateWithLifecycle()
    val message by connection.message.collectAsStateWithLifecycle()
    val update by updates.status.collectAsStateWithLifecycle()
    val snackbar = remember { SnackbarHostState() }
    var settingsOpen by rememberSaveable { mutableStateOf(false) }
    var dialog by rememberSaveable { mutableStateOf("") }

    val window = androidx.compose.ui.platform.LocalConfiguration.current
    val portrait = window.screenHeightDp > window.screenWidthDp
    val compact = portrait || window.screenWidthDp < 640
    LaunchedEffect(preferences.rotation) { rotate(preferences.rotation.orientation) }
    LaunchedEffect(preferences.keepAwake) { keepAwake(preferences.keepAwake) }
    LaunchedEffect(update.version, dialog, settingsOpen) {
        val version = update.version ?: return@LaunchedEffect
        if (settingsOpen) return@LaunchedEffect
        if (dialog.isEmpty() && updates.acknowledgeNotice(version)) dialog = "updateNotice"
    }
    LaunchedEffect(message) {
        message?.let {
            snackbar.showSnackbar(it, withDismissAction = true)
            connection.dismissMessage()
        }
    }
    val haptic = LocalHapticFeedback.current
    val tap = { if (preferences.haptics) haptic.performHapticFeedback(HapticFeedbackType.VirtualKey) }
    val profiles = deck.configuration?.profiles.orEmpty()
    val profile = profiles.firstOrNull { it.id == selection.first } ?: profiles.firstOrNull()
    val folders = profile?.folders.orEmpty()
    var folderPath by rememberSaveable(profile?.id) { mutableStateOf(arrayListOf<String>()) }
    val activePath = folderPath.takeWhile { it.substringBefore(':') in folders }
    val folderId = activePath.lastOrNull()?.substringBefore(':')
    val pages = folderId?.let(folders::get) ?: profile?.pages.orEmpty()
    val pageIds = remember(pages) { pages.map { it.id } }
    val initialPage = activePath.lastOrNull() ?: selection.second
    val pager = if (profile == null) null else key(profile.id, folderId, pageIds) {
        rememberPagerState(pageIds.indexOf(initialPage).coerceAtLeast(0)) { pageIds.size }
    }
    val selectedPage = pager?.let { pages.getOrNull(it.settledPage) }
    val scope = rememberCoroutineScope()
    LaunchedEffect(folders, folderPath) {
        if (profile != null && activePath.size != folderPath.size) folderPath = ArrayList(activePath)
    }
    LaunchedEffect(pager, profile?.id, folderId) {
        if (pager == null || profile == null) return@LaunchedEffect
        snapshotFlow { pager.settledPage }.collect { index ->
            val id = pageIds.getOrNull(index) ?: return@collect
            if (folderId == null) connection.select(profile.id, id)
            else if (folderPath.lastOrNull()?.substringBefore(':') == folderId)
                folderPath = ArrayList(folderPath.dropLast(1) + id)
        }
    }
    fun back() {
        folderPath = ArrayList(activePath.dropLast(1))
    }
    fun showPage(index: Int) {
        if (pager != null && index in pages.indices) scope.launch {
            if (preferences.reduceMotion) pager.scrollToPage(index)
            else pager.animateScrollToPage(index, animationSpec = spring(dampingRatio = .92f, stiffness = 650f))
        }
    }
    fun showRoot(target: DeckProfile, page: DeckPage) {
        if (target.id == profile?.id && folderId == null) showPage(pageIds.indexOf(page.id))
        else {
            connection.select(target.id, page.id)
            folderPath = arrayListOf()
        }
    }
    fun navigate(tile: DeckKey) {
        if (profile == null || pager == null) return
        val target = tile.target
        when (tile.action) {
            "nav.folder" -> {
                val destination = target?.let(folders::get)?.firstOrNull()
                if (destination != null) {
                    val ancestor = activePath.indexOfFirst { it.substringBefore(':') == target }
                    folderPath = ArrayList(if (ancestor >= 0) activePath.take(ancestor + 1) else activePath + destination.id)
                    return
                }
            }
            "nav.profile" -> profiles.firstOrNull { it.id == target }?.let {
                showRoot(it, it.pages.first())
                return
            }
            "nav.goTo" -> profile.pages.firstOrNull { it.id == target }?.let {
                showRoot(profile, it)
                return
            }
            "nav.previous" -> { showPage(pager.settledPage - 1); return }
            "nav.next" -> { showPage(pager.settledPage + 1); return }
        }
        scope.launch { snackbar.showSnackbar(tr("nav.targetUnavailable")) }
    }
    val pc = deck.configuration?.pcName?.takeIf { it.isNotBlank() } ?: connection.address
    BackHandler(enabled = (settingsOpen || folderId != null) && dialog.isEmpty()) {
        if (settingsOpen) settingsOpen = false else back()
    }
    val colors = remember(preferences.light, preferences.accent) { deckColors(preferences) }
    DeckTheme(colors) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background).windowInsetsPadding(WindowInsets.safeDrawing)) {
            if (settingsOpen) {
                DeckSettings(preferences, compact, pc, connection.address, deck.connection, deck.hardware,
                    {
                        if (deck.connection == Connection.ONLINE || deck.connection == Connection.CONNECTING)
                            connection.pauseConnection() else connection.resumeConnection()
                    }, update,
                    connection::setPreferences, { dialog = it }, { settingsOpen = false; scan() }, updates::check, installUpdate,
                    { update.version?.let(updates::acknowledgeNotice) }, { settingsOpen = false })
            } else Column(
                Modifier.fillMaxSize().padding(horizontal = 14.dp, vertical = 5.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                val controls: @Composable () -> Unit = {
                    Status(deck.connection, pc) { dialog = if (pc == null) "pair" else "connection" }
                    val rotationLabel = tr("rotation.title")
                    TextButton(onClick = { dialog = "rotation" },
                        modifier = Modifier.size(44.dp).semantics { contentDescription = rotationLabel },
                        contentPadding = PaddingValues(0.dp)) {
                        DeckIcon("ArrowClockwise", MaterialTheme.colorScheme.primary)
                    }
                    val settingsLabel = tr("app.settings")
                    TextButton(onClick = { settingsOpen = true }, modifier = Modifier.size(48.dp, 44.dp).semantics { contentDescription = settingsLabel },
                        contentPadding = PaddingValues(0.dp)) {
                        DeckIcon("Settings", MaterialTheme.colorScheme.primary)
                    }
                }
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    if (profile != null && selectedPage != null) {
                        if (folderId != null) {
                            val label = tr("nav.back")
                            TextButton(onClick = { tap(); back() }, contentPadding = PaddingValues(0.dp),
                                modifier = Modifier.size(44.dp).semantics { contentDescription = label }) {
                                DeckIcon("ChevronDown", MaterialTheme.colorScheme.primary, Modifier.rotate(90f))
                            }
                        }
                        Selector(tr("deck.profile"), profile.name, profiles, { it.name }) {
                            if (it.id != profile.id || folderId != null) showRoot(it, it.pages.first())
                        }
                        if (pages.size > 1)
                            Selector(tr("deck.page"), selectedPage.name, pages, { it.name }) { page ->
                                showPage(pageIds.indexOf(page.id))
                            }
                        else if (folderId != null)
                            Text(selectedPage.name, Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                    } else {
                        Text(tr("app.name"), color = MaterialTheme.colorScheme.onBackground,
                            fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(start = 4.dp))
                    }
                    if (folderId == null || pages.size > 1) Spacer(Modifier.weight(1f))
                    if (!compact) controls()
                }
                if (compact) {
                    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.End) { controls() }
                }

                if (deck.connection == Connection.DISCONNECTED) {
                    Column(Modifier.weight(1f).fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(10.dp, Alignment.CenterVertically)) {
                        Text(pc.orEmpty(), style = MaterialTheme.typography.titleLarge)
                        Text(tr("devices.savedHint"), color = MaterialTheme.colorScheme.onSurfaceVariant)
                        Button(onClick = connection::resumeConnection) { Text(tr("devices.reconnect")) }
                    }
                } else if (profile == null || pager == null || deck.connection == Connection.REVOKED || deck.connection == Connection.UNTRUSTED) {
                    Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
                        if (deck.connection == Connection.UNPAIRED || deck.connection == Connection.REVOKED ||
                            deck.connection == Connection.UNTRUSTED) {
                            Column(Modifier.deckScroll().padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally,
                                verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Text(tr("devices.pair"), style = MaterialTheme.typography.titleLarge)
                                Text(tr("devices.startHint"), color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    textAlign = androidx.compose.ui.text.style.TextAlign.Center)
                                Button(onClick = scan) { Text(tr("devices.scan")) }
                                TextButton(onClick = { dialog = "pair" }) { Text(tr("devices.manual")) }
                            }
                        } else Text(if (deck.connection == Connection.OFFLINE) tr("devices.offlineHint")
                            else tr("devices.loading"), color = MaterialTheme.colorScheme.onSurfaceVariant)
                    }
                } else {
                    val density = androidx.compose.ui.platform.LocalDensity.current
                    HorizontalPager(state = pager, modifier = Modifier.weight(1f).fillMaxWidth().onSizeChanged { size ->
                        connection.previewSize((size.width / density.density).toInt(), (size.height / density.density).toInt(), portrait)
                    },
                        pageSpacing = 8.dp, key = { pageIds[it] }) { screen ->
                        val page = pages[screen]
                        val position = tr("nav.position", screen + 1, pages.size)
                        DeckGrid(page, deck, !pager.isScrollInProgress, position, portrait, preferences, press = { index ->
                            val tile = page.keys[index]
                            if (tile.isNavigation) {
                                tap()
                                navigate(tile)
                            } else if (connection.press(profile, page, index, deck.configuration?.revision)) {
                                tap()
                            }
                        })
                    }
                }
            }
            SnackbarHost(snackbar, Modifier.align(Alignment.BottomCenter).padding(10.dp))
        }

        when (dialog) {
            "rotation" -> AlertDialog(
                onDismissRequest = { dialog = "" },
                title = { Text(tr("rotation.title")) },
                text = {
                    val scroll = androidx.compose.foundation.lazy.rememberLazyListState()
                    LazyColumn(Modifier.fillMaxWidth().heightIn(max = 260.dp).scrollThumb(scroll), state = scroll) {
                        items(DeckRotation.entries) { mode ->
                            Row(Modifier.fillMaxWidth().clickable(role = Role.RadioButton) {
                                dialog = ""
                                connection.setPreferences(preferences.copy(rotation = mode))
                            }.height(48.dp), verticalAlignment = Alignment.CenterVertically) {
                                androidx.compose.material3.RadioButton(selected = preferences.rotation == mode, onClick = null)
                                Text(tr(mode.label), Modifier.padding(start = 12.dp))
                            }
                        }
                    }
                },
                confirmButton = { TextButton(onClick = { dialog = "" }) { Text(tr("app.cancel")) } },
            )
            "connection" -> AlertDialog(
                onDismissRequest = { dialog = "" },
                title = { Text(pc.orEmpty()) },
                text = {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text(connectionLabel(deck.connection))
                        if (pc != connection.address) Text(connection.address.orEmpty())
                        when (deck.connection) {
                            Connection.ONLINE, Connection.DISCONNECTED -> Text(tr("devices.savedHint"))
                            Connection.OFFLINE -> Text(tr("devices.retryHint"))
                            else -> Unit
                        }
                    }
                },
                confirmButton = {
                    when (deck.connection) {
                        Connection.ONLINE, Connection.CONNECTING -> TextButton(onClick = {
                            connection.pauseConnection()
                            dialog = ""
                        }) { Text(tr("devices.disconnect")) }
                        Connection.OFFLINE, Connection.DISCONNECTED -> Button(onClick = {
                            connection.resumeConnection()
                            dialog = ""
                        }) { Text(tr("devices.reconnect")) }
                        else -> TextButton(onClick = { dialog = "pair" }) { Text(tr("devices.pair")) }
                    }
                },
                dismissButton = {
                    if (deck.connection == Connection.OFFLINE) TextButton(onClick = {
                        connection.pauseConnection()
                        dialog = ""
                    }) { Text(tr("devices.disconnect")) }
                    else TextButton(onClick = { dialog = "" }) { Text(tr("app.cancel")) }
                },
            )
            "updateNotice" -> UpdatesDialog(update, installUpdate) { dialog = "" }
            "pair" -> PairDialog(deck.connection, scan, connection::pair) { dialog = "" }
            "accent" -> AccentDialog(preferences, { connection.setPreferences(preferences.copy(accent = it)) }) { dialog = "" }
            "address" -> AddressDialog(connection.address.orEmpty(), connection::updateAddress) { dialog = "" }
            "forget" -> AlertDialog(
                onDismissRequest = { dialog = "" },
                title = { Text(tr("devices.forgetTitle")) },
                text = { Text(tr("devices.forgetHint")) },
                confirmButton = { TextButton(onClick = { connection.forget(); dialog = "" }) { Text(tr("devices.forget")) } },
                dismissButton = { TextButton(onClick = { dialog = "" }) { Text(tr("app.cancel")) } },
            )
        }
    }
}

@Composable
private fun DeckTheme(colors: androidx.compose.material3.ColorScheme, content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = colors) {
        CompositionLocalProvider(LocalContentColor provides colors.onBackground, content = content)
    }
}

internal fun connectionLabel(connection: Connection) = when (connection) {
        Connection.DISCONNECTED -> tr("devices.disconnected")
        Connection.UNPAIRED -> tr("devices.unpaired")
        Connection.PAIRING -> tr("devices.pairing")
        Connection.CONNECTING -> tr("devices.connecting")
        Connection.ONLINE -> tr("devices.online")
        Connection.OFFLINE -> tr("devices.offline")
        Connection.REVOKED -> tr("devices.revoked")
        Connection.UNTRUSTED -> tr("devices.untrusted")
    }

@Composable
private fun Status(connection: Connection, pc: String?, open: () -> Unit) {
    val label = connectionLabel(connection)
    val color = when (connection) {
        Connection.ONLINE -> MaterialTheme.colorScheme.primary
        Connection.CONNECTING, Connection.PAIRING -> Color(0xFFFFC107)
        Connection.OFFLINE, Connection.REVOKED, Connection.UNTRUSTED -> MaterialTheme.colorScheme.error
        else -> MaterialTheme.colorScheme.onSurfaceVariant
    }
    val deviceName = pc?.takeIf { it.isNotBlank() }
    Box(Modifier.height(52.dp).widthIn(max = 170.dp)
        .clickable(enabled = connection != Connection.PAIRING, role = Role.Button, onClick = open)
        .padding(horizontal = 6.dp)) {
        if (deviceName != null) Text(deviceName, Modifier.align(Alignment.TopStart).padding(end = 20.dp),
            style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Row(Modifier.align(Alignment.CenterStart).padding(end = 20.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Box(Modifier.size(8.dp).background(color.copy(alpha = 0.24f), CircleShape).padding(2.dp)
                .background(color, CircleShape))
            Text(label, color = color, style = MaterialTheme.typography.labelMedium, maxLines = 1,
                overflow = TextOverflow.Ellipsis)
        }
        DeckIcon("ChevronDown", color, Modifier.align(Alignment.CenterEnd), size = 14.dp)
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
        DeckIcon("ChevronDown", MaterialTheme.colorScheme.primary, Modifier.padding(start = 4.dp), 12.dp)
    }
    if (open) AlertDialog(onDismissRequest = { open = false }, title = { Text(category) },
        text = {
            val scroll = androidx.compose.foundation.lazy.rememberLazyListState()
            LazyColumn(Modifier.fillMaxWidth().heightIn(max = 220.dp).scrollThumb(scroll), state = scroll) {
                items(options) { option ->
                    Text(name(option), Modifier.fillMaxWidth()
                        .clickable(role = Role.Button) { choose(option); open = false }.padding(vertical = 12.dp))
                }
            }
        }, confirmButton = { TextButton(onClick = { open = false }) { Text(tr("app.cancel")) } })
}

private data class TileSlot(val tile: DeckKey, val identity: Any, val added: Boolean)

private class GridHistory {
    var slots = emptyList<TileSlot>()

    fun match(keys: List<DeckKey>): List<TileSlot> {
        // Reserve stationary copies first so moving a duplicate doesn't move its siblings.
        val moving = slots.filterIndexed { index, slot -> keys.getOrNull(index) != slot.tile }.toMutableList()
        return keys.mapIndexed { index, tile ->
            val same = slots.getOrNull(index)?.takeIf { it.tile == tile }
            val old = same ?: moving.firstOrNull { it.tile == tile }?.also { moving.remove(it) }
            TileSlot(tile, old?.identity ?: Any(), old == null && slots.isNotEmpty())
        }
    }
}

@Composable
private fun DeckGrid(page: DeckPage, deck: DeckState, settled: Boolean, position: String, portrait: Boolean, preferences: LocalPreferences, press: (Int) -> Unit) {
    val columns = if (portrait) page.rows else page.columns
    val rows = if (portrait) page.columns else page.rows
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val natural = maxHeight * columns / rows + 8.dp
        val edge = when {
            !preferences.showMonitor -> null
            preferences.monitorPosition != MonitorPosition.AUTO -> preferences.monitorPosition
            maxWidth - natural >= 140.dp && maxHeight >= 26.dp * preferences.metrics.size -> MonitorPosition.RIGHT
            else -> MonitorPosition.BOTTOM
        }
        val grid: @Composable () -> Unit = {
            SquareGrid(page, deck, settled, position, columns, rows, preferences, press)
        }
        if (edge == MonitorPosition.LEFT || edge == MonitorPosition.RIGHT) {
            val rail = minOf(140.dp, maxWidth * .38f)
            val spacing = (maxHeight / preferences.metrics.size - 22.dp).coerceIn(2.dp, 16.dp)
            val monitor: @Composable () -> Unit = {
                Column(Modifier.width(rail).deckScroll().padding(horizontal = 6.dp),
                    verticalArrangement = Arrangement.spacedBy(spacing)) {
                    Metric.entries.filter { it in preferences.metrics }.forEach {
                        Meter(it, deck.hardware, preferences, Modifier.fillMaxWidth())
                    }
                }
            }
            val gridWidth = minOf(natural, maxWidth - rail)
            Row(Modifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.Center) {
                if (edge == MonitorPosition.LEFT) monitor()
                Box(Modifier.width(gridWidth)) { grid() }
                if (edge == MonitorPosition.RIGHT) monitor()
            }
        } else {
            val limit = (maxHeight / 2 - 6.dp).coerceAtLeast(1.dp)
            val bar: @Composable () -> Unit = {
                Box(Modifier.heightIn(max = limit).deckScroll()) { MonitorBar(deck.hardware, preferences) }
            }
            Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                if (edge == MonitorPosition.TOP) bar()
                Box(Modifier.weight(1f)) { grid() }
                if (edge == MonitorPosition.BOTTOM) bar()
            }
        }
    }
}

@Composable
private fun SquareGrid(page: DeckPage, deck: DeckState, settled: Boolean, position: String,
    columns: Int, rows: Int, preferences: LocalPreferences, press: (Int) -> Unit) {
    val online = deck.connection == Connection.ONLINE
    val level = deck.states["audio.level"]?.toIntOrNull()
    val history = remember(page.id, columns, rows) { GridHistory() }
    val slots = remember(history, page.keys) { history.match(page.keys) }
    SideEffect { history.slots = slots }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val gap = minOf(7.dp, maxWidth / columns / 10, maxHeight / rows / 10)
        val side = minOf((maxWidth + gap) / columns, (maxHeight + gap) / rows) - gap
        val step = side + gap
        val left = (maxWidth + gap - step * columns) / 2
        val top = (maxHeight + gap - step * rows) / 2
        val density = androidx.compose.ui.platform.LocalDensity.current
        slots.forEachIndexed { index, slot ->
            val target = with(density) {
                IntOffset((left + step * (index % columns)).roundToPx(),
                    (top + step * (index / columns)).roundToPx())
            }
            val tile = slot.tile
            val size = Modifier.size(side)
            if (!tile.hasContent) {
                val shape = RoundedCornerShape(7.dp)
                Box(size.offset { target }.background(MaterialTheme.colorScheme.surfaceContainerLowest, shape)
                    .border(1.dp, MaterialTheme.colorScheme.outlineVariant, shape))
            } else key(slot.identity) {
                val location = animateIntOffsetAsState(target,
                    if (preferences.reduceMotion) snap() else spring(dampingRatio = .8f, stiffness = 650f), label = "Move key")
                val entrance = remember { Animatable(if (slot.added && !preferences.reduceMotion) .82f else 1f) }
                LaunchedEffect(Unit) {
                    if (slot.added && !preferences.reduceMotion) entrance.animateTo(1f, spring(dampingRatio = .58f, stiffness = 780f))
                }
                val counter = tile.action == "nav.pageNumber"
                val enabled = settled && tile.action.isNotEmpty() && !counter &&
                    (tile.isNavigation || (online && !deck.pending))
                val song = if (tile.action == "spotify.play" || tile.action == "spotify.info") deck.song else null
                val moving by remember(target) { androidx.compose.runtime.derivedStateOf { location.value != target } }
                val animated = size.zIndex(if (moving) 1f else 0f).offset { location.value }
                    .graphicsLayer { scaleX = entrance.value; scaleY = entrance.value }
                DeckTile(tile, song, preferences, deck.states[tile.state], level, enabled && !moving, animated, side,
                    position = position.takeIf { counter }) { press(index) }
            }
        }
    }
}

@Composable
private fun DeckTile(key: DeckKey, song: Song?, preferences: LocalPreferences, state: String?, level: Int?, enabled: Boolean, modifier: Modifier, side: androidx.compose.ui.unit.Dp, position: String?,
    press: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    val fill = if (key.color.equals("#2A353D", ignoreCase = true)) colors.surface
    else remember(key.color, colors.surface) {
        runCatching { Color(android.graphics.Color.parseColor(key.color)) }.getOrDefault(colors.surface)
    }
    val textColor = if (fill.luminance() > 0.179f) Color.Black else Color.White
    val active = state == "on"
    val activeColor = remember(colors.primary, fill) { readableAccent(colors.primary, fill, textColor == Color.Black) }
    var pressed by remember(key, enabled) { mutableStateOf(false) }
    val scale = animateFloatAsState(if (pressed) .955f else 1f,
        if (preferences.reduceMotion) snap() else spring(dampingRatio = .78f, stiffness = 1450f), label = "Key press")
    val outline by animateColorAsState(if (active || pressed) activeColor else colors.outlineVariant,
        if (preferences.reduceMotion) snap() else spring(stiffness = 1300f), label = "Key border")
    val surface by animateColorAsState(lerp(fill, activeColor, when {
        pressed -> .19f
        active -> .09f
        else -> 0f
    }), if (preferences.reduceMotion) snap() else spring(stiffness = 1400f), label = "Key surface")
    val statusText = when (state) {
        "on" -> when (key.action) {
            "audio.mute", "audio.mic", "obs.mute", "discord.mute" -> tr("status.muted")
            "obs.record" -> tr("status.recording")
            "obs.recordPause" -> tr("status.paused")
            "obs.stream" -> tr("status.live")
            "media.play", "spotify.play", "obs.media" -> tr("status.playing")
            else -> tr("status.active")
        }
        "off", null -> ""
        "unavailable" -> tr("status.unavailable")
        else -> (state.trimEnd('%', ' ').trim().toIntOrNull() ?: level)?.let { tr("status.percent", it) }.orEmpty()
    }
    val shape = RoundedCornerShape(7.dp)
    val interactive = enabled && state != "unavailable"
    val behavior = if (position != null) Modifier
    else Modifier.pointerInput(key, interactive) {
        if (!interactive) return@pointerInput
        awaitEachGesture {
            awaitFirstDown(requireUnconsumed = false)
            pressed = true
            try { waitForUpOrCancellation() } finally { pressed = false }
        }
    }.clickable(enabled = interactive, role = Role.Button, onClick = press)
    Box(
        modifier.graphicsLayer { scaleX = scale.value; scaleY = scale.value }.clip(shape).background(surface).border(if (active) 2.dp else 1.dp, outline, shape)
            .then(behavior).padding(if (song == null) 3.dp else 2.dp),
        contentAlignment = Alignment.Center,
    ) {
        if (song != null) {
            if (preferences.showArtwork) song.cover?.let {
                Image(it, null, Modifier.fillMaxSize().clip(RoundedCornerShape(5.dp)),
                    contentScale = androidx.compose.ui.layout.ContentScale.Crop)
            }
            Row(Modifier.align(Alignment.BottomCenter).fillMaxWidth().background(Color(0xDC090909))
                .padding(horizontal = 5.dp, vertical = 3.dp), verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                DeckIcon(if (key.action == "spotify.info") "Spotify" else if (song.playing) "Pause" else "Play", Color.White, size = 14.dp)
                Column(Modifier.weight(1f)) {
                    Text(song.title, color = Color.White, fontWeight = FontWeight.SemiBold, fontSize = 12.sp,
                        lineHeight = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (song.artist.isNotBlank()) Text(song.artist, color = Color.LightGray, fontSize = 10.sp,
                        lineHeight = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
            }
        } else Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(2.dp)) {
            val bitmap = remember(key.image) {
                key.image?.let {
                    runCatching {
                        val bytes = Base64.decode(it, Base64.DEFAULT)
                        BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
                    }.getOrNull()
                }
            }
            val iconSize = minOf(side * .48f, minOf(54.dp, side * .32f) * (key.iconSize / 100f))
            val iconColor = remember(key.iconColor, textColor) {
                key.iconColor?.let { runCatching { Color(android.graphics.Color.parseColor(it)) }.getOrNull() } ?: textColor
            }
            if (position != null)
                Text(position, color = textColor, fontSize = 23.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
            else if (bitmap != null) Image(bitmap, null, Modifier.size(iconSize))
            else DeckIcon(key.iconId ?: "Grid", if (active && key.iconColor == null) activeColor else iconColor, size = iconSize)
            if (key.label.isNotEmpty() && (side >= 46.dp || statusText.isEmpty()))
                Text(key.label, color = textColor, fontSize = 12.sp, lineHeight = 13.sp,
                    fontWeight = FontWeight.Medium, textAlign = androidx.compose.ui.text.style.TextAlign.Center,
                    maxLines = if (side >= iconSize + (if (statusText.isEmpty()) 36.dp else 50.dp)) 2 else 1,
                    overflow = TextOverflow.Ellipsis)
            if (statusText.isNotEmpty())
                Text(statusText, color = if (active) activeColor else textColor, fontSize = 10.sp,
                    lineHeight = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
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
