package com.controldeck.mobile.deck

import android.content.res.Resources
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Icon
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.graphics.Color
import com.controldeck.mobile.R

private object DeckIcons {
    private var icons: Map<String, Int>? = null

    fun get(resources: Resources, id: String): Int {
        val lookup = icons ?: resources.obtainTypedArray(R.array.deck_drawables).let { values ->
            try {
                resources.getStringArray(R.array.deck_ids).mapIndexed { index, name ->
                    name to values.getResourceId(index, R.drawable.deck_grid)
                }.toMap().also { icons = it }
            } finally { values.recycle() }
        }
        return lookup[id] ?: R.drawable.deck_grid
    }
}

@Composable
internal fun DeckIcon(id: String, color: Color, modifier: Modifier = Modifier, size: Dp = 20.dp) {
    val drawable = DeckIcons.get(LocalContext.current.resources, id)
    Icon(painterResource(drawable), null, modifier.size(size), tint = color)
}
