package com.controldeck.mobile.deck

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp

@Composable
internal fun Modifier.deckScroll(): Modifier {
    val state = rememberScrollState()
    return thumb(state.isScrollInProgress) {
        state.value.toFloat() to state.maxValue.toFloat()
    }.verticalScroll(state)
}

@Composable
internal fun Modifier.scrollThumb(state: LazyListState) = thumb(state.isScrollInProgress) {
    val layout = state.layoutInfo
    val height = layout.visibleItemsInfo.firstOrNull()?.size ?: 0
    val viewport = layout.viewportEndOffset - layout.viewportStartOffset
    (state.firstVisibleItemIndex * height + state.firstVisibleItemScrollOffset).toFloat() to
        (layout.totalItemsCount * height - viewport).toFloat()
}

@Composable
private fun Modifier.thumb(scrolling: Boolean, range: () -> Pair<Float, Float>): Modifier {
    val opacity = animateFloatAsState(if (scrolling) .62f else 0f,
        spring(dampingRatio = 1f, stiffness = if (scrolling) 900f else 80f), label = "Scroll thumb")
    val color = MaterialTheme.colorScheme.onSurfaceVariant
    return drawWithContent {
        drawContent()
        if (opacity.value <= 0f || size.height <= 0f) return@drawWithContent
        val (offset, max) = range()
        if (max <= 0f) return@drawWithContent
        val width = 3.dp.toPx()
        val height = (size.height * size.height / (size.height + max))
            .coerceIn(22.dp.toPx().coerceAtMost(size.height), size.height)
        val x = if (layoutDirection == LayoutDirection.Rtl) 0f else size.width - width
        val y = (size.height - height) * (offset / max).coerceIn(0f, 1f)
        drawRoundRect(color, Offset(x, y), Size(width, height), CornerRadius(width / 2), alpha = opacity.value)
    }
}
