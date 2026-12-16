package com.controldeck.mobile.localization

import android.content.Context
import org.json.JSONObject
import java.text.NumberFormat
import java.util.Locale

internal object Strings {
    private var values: Map<String, String> = emptyMap()
    private var locale: Locale = Locale.ENGLISH
    private val placeholder = Regex("""\{(\d+)\}""")

    fun initialize(context: Context) {
        val requested = context.resources.configuration.locales[0] ?: Locale.ENGLISH
        val assets = context.assets
        val available = assets.list("").orEmpty().associateBy { it.lowercase(Locale.ROOT) }
        val candidates = mutableListOf("en")
        val tagParts = requested.toLanguageTag().split('-')
        for (size in 1..tagParts.size) candidates.add(tagParts.take(size).joinToString("-"))
        val strings = mutableMapOf<String, String>()
        for (tag in candidates.distinct()) {
            val name = available["${tag.lowercase(Locale.ROOT)}.json"] ?: continue
            val data = assets.open(name).bufferedReader().use { JSONObject(it.readText()) }
            data.keys().forEach { key -> strings[key] = data.getString(key) }
            locale = Locale.forLanguageTag(tag)
        }
        values = strings
    }

    fun lookup(key: String): String? = values[key]

    fun text(key: String, vararg arguments: Any?): String = placeholder.replace(values[key] ?: key) { match ->
        val value = arguments.getOrNull(match.groupValues[1].toInt())
        when (value) {
            is Number -> NumberFormat.getNumberInstance(locale).format(value)
            null -> match.value
            else -> value.toString()
        }
    }
}

internal fun tr(key: String, vararg arguments: Any?): String = Strings.text(key, *arguments)
