package com.instafleet.mobile.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.instafleet.mobile.data.FleetUiState
import com.instafleet.mobile.model.JobStatus
import com.instafleet.mobile.model.MediaKind
import com.instafleet.mobile.model.OverlayMode

@Composable
fun PostScreen(
    state: FleetUiState,
    onToggleSelect: (String) -> Unit,
    onSelectAll: (Boolean) -> Unit,
    onSelectGroup: (String) -> Unit,
    onLaunch: (
        mediaKind: MediaKind,
        publicHttpsUrl: String,
        title: String,
        caption: String,
        mentions: String,
        hashtags: String,
        pollPrompt: String,
        overlayMode: OverlayMode,
        overlayHeading: String,
        overlayFollowCta: String,
        staggerSeconds: Int,
        dryRun: Boolean
    ) -> Unit,
    onShowToast: (String) -> Unit
) {
    val ctx = LocalContext.current
    var mediaKind by remember { mutableStateOf(MediaKind.REELS) }
    var pickedUriLabel by remember { mutableStateOf("No local media picked") }
    var publicUrl by remember { mutableStateOf("") }
    var title by remember { mutableStateOf("") }
    var caption by remember { mutableStateOf("{choice:Fresh drop on|Watch this on} {name}!") }
    var mentions by remember { mutableStateOf("") }
    var hashtags by remember { mutableStateOf("#reels #update") }
    var pollPrompt by remember { mutableStateOf("") }
    var overlayMode by remember { mutableStateOf(OverlayMode.FRAMED_BORDER) }
    var overlayHeading by remember { mutableStateOf("WATCH TILL END") }
    var overlayFollowCta by remember { mutableStateOf("Follow {handle}") }
    var staggerText by remember { mutableStateOf(state.settings.defaultStaggerSeconds.toString()) }
    var dryRun by remember { mutableStateOf(state.settings.dryRunByDefault) }

    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        pickedUriLabel = uri?.toString() ?: "Cancelled"
    }

    val selectedCount = state.accounts.count { it.selected }

    LazyColumn(
        modifier = Modifier.fillMaxSize().padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
        contentPadding = PaddingValues(vertical = 14.dp)
    ) {
        item {
            Text("Post to Fleet", fontSize = 22.sp, fontWeight = FontWeight.Bold)
            Text("Target $selectedCount selected account(s) • tokens: {handle}, {name}, {choice:a|b}", fontSize = 12.sp, color = FleetColors.TextSecondary)
        }

        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        MediaKind.entries.forEach { k ->
                            FilterChip(selected = mediaKind == k, onClick = { mediaKind = k }, label = { Text(k.name, fontSize = 11.sp) })
                        }
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                        OutlinedButton(onClick = {
                            val type = if (mediaKind == MediaKind.IMAGE) ActivityResultContracts.PickVisualMedia.ImageOnly else ActivityResultContracts.PickVisualMedia.VideoOnly
                            picker.launch(PickVisualMediaRequest(type))
                        }) { Text("Pick Media") }
                        Text(pickedUriLabel, fontSize = 11.sp, color = FleetColors.TextSecondary, maxLines = 1)
                    }

                    OutlinedTextField(
                        value = publicUrl,
                        onValueChange = { publicUrl = it },
                        label = { Text("Public HTTPS Media URL (required for Live API)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    OutlinedTextField(value = title, onValueChange = { title = it }, label = { Text("Title / Hook") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = caption, onValueChange = { caption = it }, label = { Text("Caption Template") }, minLines = 2, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = mentions, onValueChange = { mentions = it }, label = { Text("@Mentions") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = hashtags, onValueChange = { hashtags = it }, label = { Text("#Hashtags") }, singleLine = true, modifier = Modifier.fillMaxWidth())

                    OutlinedTextField(value = pollPrompt, onValueChange = { pollPrompt = it }, label = { Text("Poll Question (caption/copy draft)") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    Text(
                        "Note: Meta's official API blocks native interactive poll stickers. Add polls in the IG app after posting or tap Copy Poll.",
                        fontSize = 10.sp,
                        color = FleetColors.Warning
                    )
                    if (pollPrompt.isNotBlank()) {
                        TextButton(onClick = {
                            val cm = ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            cm.setPrimaryClip(ClipData.newPlainText("Poll", pollPrompt))
                            onShowToast("Poll prompt copied for Instagram app.")
                        }) { Text("Copy Poll Prompt") }
                    }
                }
            }
        }

        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Frame / Overlay Plan", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        OverlayMode.entries.forEach { m ->
                            FilterChip(selected = overlayMode == m, onClick = { overlayMode = m }, label = { Text(m.name.replace("_", " "), fontSize = 10.sp) })
                        }
                    }
                    if (overlayMode != OverlayMode.NONE) {
                        OutlinedTextField(value = overlayHeading, onValueChange = { overlayHeading = it }, label = { Text("Heading Text") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                        OutlinedTextField(value = overlayFollowCta, onValueChange = { overlayFollowCta = it }, label = { Text("Follow Me CTA") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                        Text("Tip: On Windows InstaFleet, overlays bake directly into H.264 Reels via FFmpeg. Android saves the overlay config with the post.", fontSize = 10.sp, color = FleetColors.TextSecondary)
                    }
                }
            }
        }

        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = dryRun, onCheckedChange = { dryRun = it })
                            Text("Dry-Run (safe)", fontSize = 12.sp, color = FleetColors.Teal)
                        }
                        OutlinedTextField(
                            value = staggerText,
                            onValueChange = { staggerText = it.filter(Char::isDigit) },
                            label = { Text("Stagger (s)") },
                            singleLine = true,
                            modifier = Modifier.width(110.dp)
                        )
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        TextButton(onClick = { onSelectAll(true) }) { Text("All") }
                        TextButton(onClick = { onSelectGroup("Brands") }) { Text("Brands") }
                        TextButton(onClick = { onSelectGroup("Creators") }) { Text("Creators") }
                        TextButton(onClick = { onSelectAll(false) }) { Text("Clear") }
                    }
                    Button(
                        onClick = {
                            onLaunch(
                                mediaKind, publicUrl, title, caption, mentions, hashtags,
                                pollPrompt, overlayMode, overlayHeading, overlayFollowCta,
                                staggerText.toIntOrNull() ?: 15, dryRun
                            )
                        },
                        enabled = !state.isWorking && selectedCount > 0,
                        modifier = Modifier.fillMaxWidth()
                    ) {
                        Text("Launch Post ($selectedCount profiles)")
                    }
                }
            }
        }

        if (state.jobs.isNotEmpty()) {
            item { Text("Recent Posting Queue (${state.jobs.size})", fontWeight = FontWeight.SemiBold, fontSize = 14.sp) }
            items(state.jobs.take(25), key = { it.id }) { job ->
                val badgeColor = when (job.status) {
                    JobStatus.PUBLISHED -> FleetColors.Success
                    JobStatus.FAILED -> FleetColors.Danger
                    JobStatus.SKIPPED -> FleetColors.Warning
                    else -> FleetColors.Info
                }
                Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                    Row(Modifier.padding(10.dp), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text("@${job.accountUsername} • ${job.mediaKind}", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            if (job.errorMessage.isNotBlank()) Text(job.errorMessage, fontSize = 10.sp, color = FleetColors.Danger)
                        }
                        BadgePill(job.status.name, badgeColor)
                    }
                }
            }
        }

        item { Text("Select Profiles", fontWeight = FontWeight.SemiBold, fontSize = 14.sp) }
        items(state.accounts, key = { "pick_${it.id}" }) { acc ->
            Surface(
                color = FleetColors.BgCard,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth().clickable { onToggleSelect(acc.id) }
            ) {
                Row(Modifier.padding(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Checkbox(checked = acc.selected, onCheckedChange = { onToggleSelect(acc.id) })
                    Column(Modifier.weight(1f)) {
                        Text(acc.handle, fontSize = 13.sp, fontWeight = FontWeight.Medium)
                        Text("${acc.group} • Quota ${acc.quotaUsed}/${acc.quotaTotal}", fontSize = 11.sp, color = FleetColors.TextSecondary)
                    }
                    BadgePill(acc.mode.name, if (acc.mode.name == "LIVE") FleetColors.Success else FleetColors.Teal)
                }
            }
        }
    }
}
