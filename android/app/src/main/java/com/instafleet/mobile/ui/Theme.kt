package com.instafleet.mobile.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

object FleetColors {
    val BgCanvas = Color(0xFF0D1117)
    val BgNav = Color(0xFF090D12)
    val BgCard = Color(0xFF141922)
    val BgInput = Color(0xFF0F141C)
    val Border = Color(0xFF252D3A)
    val TextPrimary = Color(0xFFEDF2F7)
    val TextSecondary = Color(0xFF9BA6B4)
    val AccentPink = Color(0xFFE1306C)
    val AccentViolet = Color(0xFF833AB4)
    val Success = Color(0xFF2EA043)
    val Warning = Color(0xFFD29922)
    val Danger = Color(0xFFF85149)
    val Info = Color(0xFF58A6FF)
    val Teal = Color(0xFF2FB8A6)
}

private val DarkPalette = darkColorScheme(
    primary = FleetColors.AccentPink,
    secondary = FleetColors.Teal,
    background = FleetColors.BgCanvas,
    surface = FleetColors.BgCard,
    surfaceVariant = FleetColors.BgInput,
    onPrimary = Color.White,
    onBackground = FleetColors.TextPrimary,
    onSurface = FleetColors.TextPrimary,
    onSurfaceVariant = FleetColors.TextSecondary,
    error = FleetColors.Danger,
    outline = FleetColors.Border
)

@Composable
fun InstaFleetTheme(content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = DarkPalette, content = content)
}
