package com.controldeck.mobile.deck

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Slider
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.controldeck.mobile.localization.tr
import com.controldeck.mobile.updates.UpdateStatus
import java.util.Locale

private val accentPattern = Regex("#[0-9a-fA-F]{6}")

@Composable
internal fun SettingsDialog(preferences: LocalPreferences, address: String?, change: (LocalPreferences) -> Unit, open: (String) -> Unit) {
    AlertDialog(
        onDismissRequest = { open("") },
        title = { Text(tr("app.settings")) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Toggle(tr("app.light"), preferences.light) { change(preferences.copy(light = it)) }
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(18.dp).background(parseAccent(preferences.accent), RoundedCornerShape(4.dp)))
                    TextButton(onClick = { open("accent") }) { Text(tr("app.accent")) }
                }
                Toggle(tr("settings.haptics"), preferences.haptics) { change(preferences.copy(haptics = it)) }
                Toggle(tr("settings.keepAwake"), preferences.keepAwake) { change(preferences.copy(keepAwake = it)) }
                TextButton(onClick = { open("updates") }) { Text(tr("update.title")) }
                if (address != null) {
                    Text(address, style = MaterialTheme.typography.labelMedium, modifier = Modifier.padding(top = 8.dp))
                    Row {
                        TextButton(onClick = { open("address") }) { Text(tr("devices.changeAddress")) }
                        TextButton(onClick = { open("forget") }) { Text(tr("devices.forget")) }
                    }
                }
            }
        },
        confirmButton = { TextButton(onClick = { open("") }) { Text(tr("app.done")) } },
        dismissButton = { TextButton(onClick = { open("pair") }) { Text(tr("devices.pair")) } },
    )
}

@Composable
internal fun UpdatesDialog(status: UpdateStatus, automatic: Boolean, check: () -> Unit, install: () -> Unit, dismiss: () -> Unit) {
    AlertDialog(
        onDismissRequest = dismiss,
        title = { Text(tr(if (automatic) "update.notice" else "update.title")) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(status.message)
                if (status.progress != null) {
                    androidx.compose.material3.LinearProgressIndicator(progress = { status.progress }, modifier = Modifier.fillMaxWidth())
                    Text(status.details, style = MaterialTheme.typography.labelMedium)
                } else if (status.busy) androidx.compose.material3.LinearProgressIndicator(Modifier.fillMaxWidth())
            }
        },
        confirmButton = {
            if (status.version != null) TextButton(onClick = install, enabled = !status.busy) { Text(tr("update.install")) }
            else TextButton(onClick = check, enabled = !status.busy) { Text(tr("update.check")) }
        },
        dismissButton = { TextButton(onClick = dismiss) { Text(tr(if (automatic && !status.busy) "update.later" else "app.close")) } },
    )
}

@Composable
private fun Toggle(label: String, checked: Boolean, toggle: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.SpaceBetween) {
        Text(label, modifier = Modifier.weight(1f).padding(end = 8.dp))
        Switch(checked, toggle, modifier = Modifier.semantics { contentDescription = label })
    }
}

@Composable
internal fun AccentDialog(preferences: LocalPreferences, save: (String) -> Unit, dismiss: () -> Unit) {
    var input by remember { mutableStateOf(preferences.accent) }
    var color by remember { mutableStateOf(parseAccent(preferences.accent)) }
    val valid = accentPattern.matches(input)
    fun update(next: Color) {
        color = next
        input = String.format(Locale.ROOT, "#%06X", next.toArgb() and 0xffffff)
    }

    AlertDialog(
        onDismissRequest = dismiss,
        title = { Text(tr("app.accent")) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Box(Modifier.size(24.dp).background(color, RoundedCornerShape(4.dp)))
                    OutlinedTextField(input, {
                        input = it
                        if (accentPattern.matches(it)) color = parseAccent(it)
                    }, singleLine = true, isError = !valid, label = { Text(tr("app.accentHex")) }, modifier = Modifier.weight(1f))
                }
                AccentSlider("color.red", color.red) { update(color.copy(red = it)) }
                AccentSlider("color.green", color.green) { update(color.copy(green = it)) }
                AccentSlider("color.blue", color.blue) { update(color.copy(blue = it)) }
                TextButton(onClick = { update(parseAccent(DEFAULT_ACCENT)) }) { Text(tr("app.accentReset")) }
            }
        },
        confirmButton = { TextButton(enabled = valid, onClick = { save(input.uppercase(Locale.ROOT)); dismiss() }) { Text(tr("app.save")) } },
        dismissButton = { TextButton(onClick = dismiss) { Text(tr("app.cancel")) } },
    )
}

@Composable
private fun AccentSlider(key: String, channel: Float, change: (Float) -> Unit) {
    val label = tr(key)
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        Text(label, style = MaterialTheme.typography.labelMedium, modifier = Modifier.weight(.26f))
        Slider(channel, change, modifier = Modifier.weight(.74f).semantics { contentDescription = label })
    }
}

@Composable
internal fun PairDialog(connection: Connection, scan: () -> Unit, pair: (String) -> Unit, dismiss: () -> Unit) {
    var link by remember { mutableStateOf("") }
    AlertDialog(
        onDismissRequest = dismiss,
        title = { Text(tr("devices.pair")) },
        text = {
            OutlinedTextField(link, { link = it }, singleLine = true, label = { Text(tr("devices.link")) },
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, autoCorrectEnabled = false),
                modifier = Modifier.fillMaxWidth())
        },
        confirmButton = {
            TextButton(onClick = { pair(link); dismiss() }, enabled = link.isNotBlank() && connection != Connection.PAIRING) {
                Text(tr("devices.connect"))
            }
        },
        dismissButton = {
            TextButton(onClick = { dismiss(); scan() }) {
                DeckIcon("QrCode", MaterialTheme.colorScheme.primary, Modifier.padding(end = 5.dp))
                Text(tr("devices.scan"))
            }
        },
    )
}

@Composable
internal fun AddressDialog(address: String, save: (String) -> Unit, dismiss: () -> Unit) {
    var value by remember { mutableStateOf(address) }
    AlertDialog(
        onDismissRequest = dismiss,
        title = { Text(tr("devices.changeAddress")) },
        text = { OutlinedTextField(value, { value = it }, singleLine = true, label = { Text(tr("devices.pcAddress")) },
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, autoCorrectEnabled = false)) },
        confirmButton = { TextButton(onClick = { save(value); dismiss() }, enabled = value.isNotBlank()) { Text(tr("app.save")) } },
        dismissButton = { TextButton(onClick = dismiss) { Text(tr("app.cancel")) } },
    )
}
