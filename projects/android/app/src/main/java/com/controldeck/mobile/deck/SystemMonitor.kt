package com.controldeck.mobile.deck

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.snap
import androidx.compose.animation.core.spring
import androidx.compose.foundation.layout.*
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.controldeck.mobile.localization.tr
import kotlin.math.round

enum class Metric(val label: String) {
    CPU("status.cpu"), GPU("status.gpu"), RAM("status.ram"), TEMPERATURE("monitor.temperature"),
    MEMORY("monitor.memory"), DOWNLOAD("monitor.download"), UPLOAD("monitor.upload"), UPTIME("monitor.uptime");

    companion object {
        val defaults = setOf(CPU, GPU, RAM, TEMPERATURE, MEMORY)
    }
}

private fun rate(bytes: Long): String = if (bytes >= 1_000_000)
    tr("monitor.rateMB", round(bytes / 10000.0) / 100)
else tr("monitor.rateKB", round(bytes / 100.0) / 10)

@Composable
internal fun MonitorBar(hardware: Hardware, prefs: LocalPreferences) {
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val metrics = Metric.entries.filter { it in prefs.metrics }
        val count = (maxWidth / 118.dp).toInt().coerceAtLeast(2)
        val rows = (metrics.size + count - 1) / count
        Column(verticalArrangement = Arrangement.spacedBy(5.dp)) {
            metrics.chunked((metrics.size + rows - 1) / rows).forEach { line ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    line.forEach { Meter(it, hardware, prefs, Modifier.weight(1f)) }
                }
            }
        }
    }
}

@Composable
internal fun Meter(metric: Metric, hw: Hardware, prefs: LocalPreferences, modifier: Modifier) {
    val percent = when (metric) {
        Metric.CPU -> hw.cpu
        Metric.GPU -> hw.gpu
        Metric.RAM -> hw.ram
        else -> null
    }
    val value = when (metric) {
        Metric.TEMPERATURE -> hw.gpuCelsius?.let { tr("status.celsius", it) }
        Metric.MEMORY -> hw.usedGiB?.let { used ->
            hw.ramGiB?.let { tr("monitor.used", used, it) } ?: tr("status.gib", used)
        }
        Metric.DOWNLOAD -> hw.downloadBps?.let(::rate)
        Metric.UPLOAD -> hw.uploadBps?.let(::rate)
        Metric.UPTIME -> hw.uptimeMinutes?.let { tr("monitor.hours", it / 60, it % 60) }
        else -> percent?.let { tr("status.percent", it) }
    }
    val label = when (metric) {
        Metric.TEMPERATURE -> tr("status.gpu")
        Metric.MEMORY -> tr("status.ram")
        else -> tr(metric.label)
    }
    Column(modifier, verticalArrangement = Arrangement.spacedBy(3.dp)) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(label, Modifier.weight(1f), color = MaterialTheme.colorScheme.onSurfaceVariant,
                style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(value ?: tr("status.noMeasurement"), style = MaterialTheme.typography.labelSmall,
                maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (prefs.meterBars && metric in listOf(Metric.CPU, Metric.GPU, Metric.RAM)) {
            val progress = animateFloatAsState((percent ?: 0) / 100f,
                if (prefs.reduceMotion) snap() else spring(dampingRatio = 1f, stiffness = 220f), label = label)
            LinearProgressIndicator(progress = { progress.value }, modifier = Modifier.fillMaxWidth().height(3.dp),
                trackColor = MaterialTheme.colorScheme.outlineVariant, gapSize = 0.dp, drawStopIndicator = {})
        }
    }
}
