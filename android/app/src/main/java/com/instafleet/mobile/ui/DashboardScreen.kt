package com.instafleet.mobile.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.instafleet.mobile.data.FleetUiState
import com.instafleet.mobile.model.JobStatus
import com.instafleet.mobile.model.formatCompact

@Composable
fun DashboardScreen(state: FleetUiState, onSyncAll: () -> Unit) {
    val totalViews = state.accounts.sumOf { it.totalViews }
    val totalFollowers = state.accounts.sumOf { it.followers }
    val totalReach = state.accounts.sumOf { it.totalReach }
    val totalEng = state.accounts.sumOf { it.totalLikes + it.totalComments }
    val avgEng = if (totalReach > 0) (totalEng.toDouble() / totalReach) * 100.0 else 0.0
    val healthy = state.accounts.count { it.health == "Healthy" }
    val attention = state.accounts.count { it.health != "Healthy" }
    val pubCount = state.jobs.count { it.status == JobStatus.PUBLISHED }
    val failCount = state.jobs.count { it.status == JobStatus.FAILED }

    val dailyTotals = (0 until 14).map { dayIdx ->
        state.accounts.sumOf { it.dailyViews.getOrElse(dayIdx) { 0L } }.toFloat()
    }
    val topAccounts = state.accounts.sortedByDescending { it.totalViews }.take(8)
    val alerts = state.accounts.filter { it.health != "Healthy" }.take(5)

    LazyColumn(
        modifier = Modifier.fillMaxSize().padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
        contentPadding = PaddingValues(vertical = 14.dp)
    ) {
        item {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                Column {
                    Text("Dashboard", fontSize = 22.sp, fontWeight = FontWeight.Bold, color = FleetColors.TextPrimary)
                    Text("${state.accounts.size} accounts • $healthy healthy • $attention attention", fontSize = 12.sp, color = FleetColors.TextSecondary)
                }
                Button(onClick = onSyncAll, enabled = !state.isWorking) {
                    Text(if (state.isWorking) "Syncing..." else "Sync All")
                }
            }
        }

        item {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                KpiCard("TOTAL VIEWS", formatCompact(totalViews), "Reach ${formatCompact(totalReach)}", Modifier.weight(1f))
                KpiCard("FOLLOWERS", formatCompact(totalFollowers), String.format("Eng %.1f%%", avgEng), Modifier.weight(1f))
            }
        }

        item {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                KpiCard("PUBLISHED", pubCount.toString(), "$failCount failed jobs", Modifier.weight(1f))
                KpiCard("QUOTA USED", state.accounts.sumOf { it.quotaUsed }.toString(), "of ${state.accounts.sumOf { it.quotaTotal }} slots", Modifier.weight(1f))
            }
        }

        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp)) {
                    Text("14-Day Views Growth", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    Spacer(Modifier.height(10.dp))
                    GrowthBarChart(dailyTotals, Modifier.fillMaxWidth().height(150.dp))
                }
            }
        }

        if (alerts.isNotEmpty()) {
            item {
                Text("Attention Needed", fontWeight = FontWeight.SemiBold, fontSize = 14.sp, color = FleetColors.Warning)
            }
            items(alerts, key = { "alert_${it.id}" }) { acc ->
                Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                    Row(Modifier.padding(12.dp), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(acc.handle, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                            Text(acc.lastError.ifBlank { "${acc.health} • Quota ${acc.quotaUsed}/${acc.quotaTotal}" }, fontSize = 11.sp, color = FleetColors.TextSecondary)
                        }
                        BadgePill(acc.health, if (acc.health == "RateLimited") FleetColors.Warning else FleetColors.Danger)
                    }
                }
            }
        }

        item {
            Text("Top Accounts by Views", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
        }
        items(topAccounts, key = { it.id }) { acc ->
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(12.dp), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text("${acc.handle}  (${acc.group})", fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                        Text("${formatCompact(acc.followers)} followers • ${String.format("%.1f%%", acc.engagementRate)} eng.", fontSize = 11.sp, color = FleetColors.TextSecondary)
                    }
                    Column(horizontalAlignment = Alignment.End) {
                        Text(formatCompact(acc.totalViews), fontWeight = FontWeight.Bold, fontSize = 14.sp, color = FleetColors.AccentPink)
                        Text("views", fontSize = 10.sp, color = FleetColors.TextSecondary)
                    }
                }
            }
        }
    }
}

@Composable
private fun KpiCard(label: String, value: String, subtitle: String, modifier: Modifier) {
    Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = modifier) {
        Column(Modifier.padding(14.dp)) {
            Text(label, fontSize = 10.sp, fontWeight = FontWeight.SemiBold, color = FleetColors.TextSecondary)
            Text(value, fontSize = 22.sp, fontWeight = FontWeight.Bold, color = FleetColors.TextPrimary, modifier = Modifier.padding(vertical = 2.dp))
            Text(subtitle, fontSize = 11.sp, color = FleetColors.Teal)
        }
    }
}

@Composable
private fun GrowthBarChart(values: List<Float>, modifier: Modifier) {
    val maxVal = (values.maxOrNull() ?: 1f).coerceAtLeast(1f)
    Canvas(modifier = modifier) {
        if (values.isEmpty()) return@Canvas
        val slotW = size.width / values.size
        val barW = (slotW * 0.62f).coerceAtLeast(4f)
        val brush = Brush.verticalGradient(listOf(FleetColors.AccentPink, FleetColors.AccentViolet))
        values.forEachIndexed { idx, v ->
            val h = ((v / maxVal) * size.height).coerceAtLeast(4f)
            val x = idx * slotW + (slotW - barW) / 2f
            drawRoundRect(
                brush = brush,
                topLeft = Offset(x, size.height - h),
                size = Size(barW, h),
                cornerRadius = CornerRadius(6f, 6f)
            )
        }
    }
}

@Composable
fun BadgePill(text: String, color: androidx.compose.ui.graphics.Color) {
    Box(
        modifier = Modifier
            .background(color.copy(alpha = 0.2f), RoundedCornerShape(6.dp))
            .padding(horizontal = 8.dp, vertical = 3.dp)
    ) {
        Text(text, fontSize = 10.sp, fontWeight = FontWeight.Bold, color = color)
    }
}
