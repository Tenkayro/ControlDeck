package com.controldeck.mobile.deck

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.controldeck.mobile.BuildConfig
import com.controldeck.mobile.localization.tr
import com.controldeck.mobile.updates.UpdateStatus

private val sections = listOf("Settings" to "settings.general", "Palette" to "app.appearance",
    "Wifi" to "settings.connection", "Monitor" to "monitor.title", "Download" to "update.title")

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun DeckSettings(
    prefs: LocalPreferences, compact: Boolean, pc: String?, address: String?, connection: Connection, hardware: Hardware,
    toggleConnection: () -> Unit, update: UpdateStatus, change: (LocalPreferences) -> Unit, open: (String) -> Unit, scan: () -> Unit,
    check: () -> Unit, install: () -> Unit, acknowledge: () -> Unit, close: () -> Unit,
) {
    var selected by rememberSaveable { mutableIntStateOf(0) }
    val colors = MaterialTheme.colorScheme
    LaunchedEffect(selected, update.version) { if (selected == 4) acknowledge() }
    Column(Modifier.fillMaxSize()) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = close, modifier = Modifier.semantics { contentDescription = tr("app.done") }) {
                DeckIcon("ArrowLeft", colors.onSurface)
            }
            Text(tr("app.settings"), style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold)
        }
        if (compact) {
            val labels = listOf("settings.general", "settings.theme", "settings.pc", "settings.stats", "update.title")
            SecondaryTabRow(selectedTabIndex = selected, containerColor = colors.background, contentColor = colors.primary) {
                sections.forEachIndexed { index, (icon, label) ->
                    val active = selected == index
                    Tab(active, onClick = { selected = index }, unselectedContentColor = colors.onSurfaceVariant,
                        modifier = Modifier.semantics { contentDescription = tr(label) }) {
                        Spacer(Modifier.height(8.dp))
                        DeckIcon(icon, if (active) colors.primary else colors.onSurfaceVariant)
                        Text(tr(labels[index]), style = MaterialTheme.typography.labelSmall,
                            modifier = Modifier.padding(vertical = 5.dp))
                    }
                }
            }
        } else HorizontalDivider(color = colors.outlineVariant)
        Row(Modifier.fillMaxSize()) {
            if (!compact) {
                Column(Modifier.width(184.dp).fillMaxHeight().deckScroll().padding(10.dp)) {
                    sections.forEachIndexed { index, (icon, label) ->
                        val active = selected == index
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(8.dp))
                            .background(if (active) colors.primaryContainer else colors.background)
                            .clickable { selected = index }.heightIn(min = 48.dp).padding(horizontal = 12.dp),
                            horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                            DeckIcon(icon, if (active) colors.primary else colors.onSurfaceVariant)
                            Text(tr(label), style = MaterialTheme.typography.labelLarge)
                        }
                    }
                }
                VerticalDivider(color = colors.outlineVariant)
            }
            key(selected) {
                Column(Modifier.weight(1f).fillMaxHeight().deckScroll().padding(horizontal = 20.dp, vertical = 14.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    when (selected) {
                        0 -> {
                            Heading("settings.feedback")
                            Toggle("settings.haptics", prefs.haptics) { change(prefs.copy(haptics = it)) }
                            Toggle("settings.motion", prefs.reduceMotion) { change(prefs.copy(reduceMotion = it)) }
                            HorizontalDivider(color = colors.outlineVariant)
                            Heading("settings.display")
                            Toggle("settings.keepAwake", prefs.keepAwake) { change(prefs.copy(keepAwake = it)) }
                            Toggle("settings.artwork", prefs.showArtwork) { change(prefs.copy(showArtwork = it)) }
                            Row(Modifier.fillMaxWidth().clickable { open("rotation") }.heightIn(min = 48.dp),
                                verticalAlignment = Alignment.CenterVertically) {
                                Text(tr("rotation.title"), Modifier.weight(1f))
                                Text(tr(prefs.rotation.label), color = colors.primary)
                                DeckIcon("ChevronDown", colors.primary, Modifier.padding(start = 6.dp))
                            }
                        }
                        1 -> {
                            Heading("settings.theme")
                            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                                listOf("app.dark", "app.light").forEachIndexed { index, label ->
                                    SegmentedButton(selected = prefs.light == (index == 1),
                                        onClick = { change(prefs.copy(light = index == 1)) },
                                        shape = SegmentedButtonDefaults.itemShape(index, 2)) { Text(tr(label)) }
                                }
                            }
                            Heading("app.accent")
                            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                                listOf(DEFAULT_ACCENT, "#77AEFF", "#A78BFA", "#F494BD", "#FF956C", "#E7C458").forEach { hex ->
                                    IconButton(onClick = { change(prefs.copy(accent = hex)) },
                                        modifier = Modifier.weight(1f).semantics { contentDescription = hex }) {
                                        val ring = if (prefs.accent.equals(hex, true))
                                            Modifier.border(2.dp, colors.onSurface, CircleShape) else Modifier
                                        Box(Modifier.size(35.dp).then(ring).padding(5.dp).background(parseAccent(hex), CircleShape))
                                    }
                                }
                            }
                            TextButton(onClick = { open("accent") }) { Text(tr("settings.customColor") + " · " + prefs.accent) }
                        }
                        2 -> {
                            Heading("settings.connection")
                            if (pc != null) Text(pc, style = MaterialTheme.typography.titleLarge)
                            if (address != null && address != pc) Text(address, color = colors.onSurfaceVariant)
                            Text(connectionLabel(connection), color = colors.primary)
                            if (address != null) {
                                if (connection !in listOf(Connection.REVOKED, Connection.UNTRUSTED, Connection.PAIRING)) {
                                    Button(onClick = toggleConnection) {
                                        Text(tr(if (connection == Connection.ONLINE || connection == Connection.CONNECTING)
                                            "devices.disconnect" else "devices.reconnect"))
                                    }
                                }
                                TextButton(onClick = { open("address") }) { Text(tr("devices.changeAddress")) }
                                TextButton(onClick = { open("forget") }) { Text(tr("devices.forget"), color = colors.error) }
                            }
                            if (pc == null) {
                                Text(tr("devices.startHint"), color = colors.onSurfaceVariant)
                                Button(onClick = scan, enabled = connection != Connection.PAIRING) {
                                    Text(tr("devices.scan"))
                                }
                            }
                            TextButton(onClick = { open("pair") }, enabled = connection != Connection.PAIRING) {
                                DeckIcon("QrCode", colors.primary, Modifier.padding(end = 8.dp))
                                Text(tr(if (pc == null) "devices.manual" else "devices.pair"))
                            }
                        }
                        3 -> {
                            Toggle("settings.monitor", prefs.showMonitor) { change(prefs.copy(showMonitor = it)) }
                            if (prefs.showMonitor) {
                                Heading("monitor.position")
                                FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                    MonitorPosition.entries.forEach { position ->
                                        FilterChip(selected = prefs.monitorPosition == position,
                                            onClick = { change(prefs.copy(monitorPosition = position)) },
                                            label = { Text(tr(if (compact && position == MonitorPosition.AUTO) "monitor.shortAuto" else position.label)) })
                                    }
                                }
                                MonitorBar(hardware, prefs)
                                Toggle("monitor.bars", prefs.meterBars) { change(prefs.copy(meterBars = it)) }
                                HorizontalDivider(color = colors.outlineVariant)
                                Heading("monitor.values")
                                Metric.entries.forEach { metric ->
                                    Toggle(metric.label, metric in prefs.metrics) { enabled ->
                                        val next = if (enabled) prefs.metrics + metric else prefs.metrics - metric
                                        change(if (next.isEmpty()) prefs.copy(showMonitor = false) else prefs.copy(metrics = next))
                                    }
                                }
                            }
                        }
                        4 -> {
                            Heading("update.title")
                            Text(tr("settings.version") + " · " + BuildConfig.VERSION_NAME)
                            Toggle("settings.checkUpdates", prefs.checkUpdates) { change(prefs.copy(checkUpdates = it)) }
                            HorizontalDivider(color = colors.outlineVariant)
                            UpdateProgress(update)
                            if (update.version != null) Button(onClick = install, enabled = !update.busy) { Text(tr("update.install")) }
                            TextButton(onClick = check, enabled = !update.busy) { Text(tr("update.check")) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun Heading(label: String) {
    Text(tr(label), Modifier.padding(vertical = 6.dp), color = MaterialTheme.colorScheme.primary,
        style = MaterialTheme.typography.titleSmall)
}

@Composable
private fun Toggle(label: String, checked: Boolean, toggle: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().toggleable(checked, role = Role.Switch, onValueChange = toggle).heightIn(min = 48.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Text(tr(label), Modifier.weight(1f).padding(end = 8.dp))
        Switch(checked, onCheckedChange = null)
    }
}
