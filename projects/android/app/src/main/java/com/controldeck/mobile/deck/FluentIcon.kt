package com.controldeck.mobile.deck

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.sp
import com.controldeck.mobile.R
import org.json.JSONObject

private val fluent = FontFamily(Font(R.font.fluent_regular))

@Composable
internal fun FluentIcon(id: String, color: Color, modifier: Modifier = Modifier, size: TextUnit = 20.sp) {
    val context = LocalContext.current
    val glyphs = remember(context.assets) {
        context.assets.open("fluent-icons.json").bufferedReader().use { JSONObject(it.readText()) }
    }
    val codePoint = glyphs.optInt(id, glyphs.getInt("Grid"))
    Text(String(Character.toChars(codePoint)), color = color, fontFamily = fluent, fontSize = size,
        lineHeight = size, modifier = modifier.clearAndSetSemantics {})
}
