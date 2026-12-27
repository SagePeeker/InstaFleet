package com.instafleet.mobile.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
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
import com.instafleet.mobile.model.AccountDraftMeta
import com.instafleet.mobile.model.OverlayMode

@Composable
fun EditScreen(
    state: FleetUiState,
    onApplyBulk: (AccountDraftMeta, Boolean) -> Unit,
    onToggleSelect: (String) -> Unit,
    onSelectAll: (Boolean) -> Unit,
    onShowToast: (String) -> Unit
) {
    val ctx = LocalContext.current
    var bio by remember { mutableStateOf("") }
    var title by remember { mutableStateOf("") }
    var mentions by remember { mutableStateOf("") }
    var hashtags by remember { mutableStateOf("") }
    var pollQ by remember { mutableStateOf("") }
    var pollA by remember { mutableStateOf("") }
    var pollB by remember { mutableStateOf("") }
    var overlayHeading by remember { mutableStateOf("") }
    var overlayFollow by remember { mutableStateOf("") }
    var overlayMode by remember { mutableStateOf(OverlayMode.NONE) }
    var onlyNonBlank by remember { mutableStateOf(true) }

    val selectedCount = state.accounts.count { it.selected }

    LazyColumn(
        modifier = Modifier.fillMaxSize().padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
        contentPadding = PaddingValues(vertical = 14.dp)
    ) {
        item {
            Text("Bulk Edit Data", fontSize = 22.sp, fontWeight = FontWeight.Bold)
            Text(
                "Update bio drafts, post titles, @mentions, #hashtags, poll prompts & overlay text across all selected accounts ($selectedCount selected).",
                fontSize = 12.sp,
                color = FleetColors.TextSecondary
            )
        }

        item {
            Surface(color = FleetColors.Warning.copy(alpha = 0.14f), shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                Text(
                    "Official Meta API Note: Live profile bios, already-published captions/titles, and native poll stickers are read-only in Instagram's API. InstaFleet saves these drafts per account so you can reuse them on upcoming posts or copy into the Instagram app in one tap.",
                    fontSize = 11.sp,
                    color = FleetColors.Warning,
                    modifier = Modifier.padding(12.dp)
                )
            }
        }

        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(value = bio, onValueChange = { bio = it }, label = { Text("Bio Draft (max 150 chars)") }, supportingText = { Text("${bio.length}/150") }, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = title, onValueChange = { title = it }, label = { Text("Default Title / Hook") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = mentions, onValueChange = { mentions = it }, label = { Text("Default @Mentions") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = hashtags, onValueChange = { hashtags = it }, label = { Text("Default #Hashtags") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = pollQ, onValueChange = { pollQ = it }, label = { Text("Poll Question Draft") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedTextField(value = pollA, onValueChange = { pollA = it }, label = { Text("Option A") }, singleLine = true, modifier = Modifier.weight(1f))
                        OutlinedTextField(value = pollB, onValueChange = { pollB = it }, label = { Text("Option B") }, singleLine = true, modifier = Modifier.weight(1f))
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        OverlayMode.entries.forEach { m ->
                            FilterChip(selected = overlayMode == m, onClick = { overlayMode = m }, label = { Text(m.name.replace("_", " "), fontSize = 10.sp) })
                        }
                    }
                    OutlinedTextField(value = overlayHeading, onValueChange = { overlayHeading = it }, label = { Text("Overlay Heading ({handle}, {name})") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = overlayFollow, onValueChange = { overlayFollow = it }, label = { Text("Follow Me CTA") }, singleLine = true, modifier = Modifier.fillMaxWidth())

                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(checked = onlyNonBlank, onCheckedChange = { onlyNonBlank = it })
                        Text("Only overwrite non-empty fields", fontSize = 12.sp)
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedButton(onClick = { onSelectAll(true) }) { Text("Select All") }
                        OutlinedButton(onClick = { onSelectAll(false) }) { Text("Clear") }
                    }
                    Button(
                        onClick = {
                            onApplyBulk(
                                AccountDraftMeta(
                                    bioDraft = bio.take(150),
                                    titleDraft = title,
                                    defaultMentions = mentions,
                                    defaultHashtags = hashtags,
                                    pollQuestionDraft = pollQ,
                                    pollOptionA = pollA,
                                    pollOptionB = pollB,
                                    overlayMode = overlayMode,
                                    overlayHeading = overlayHeading,
                                    overlayFollowCta = overlayFollow
                                ),
                                onlyNonBlank
                            )
                        },
                        enabled = selectedCount > 0,
                        modifier = Modifier.fillMaxWidth()
                    ) { Text("Apply to $selectedCount Selected Account(s)") }
                }
            }
        }

        item { Text("Saved Drafts per Account", fontWeight = FontWeight.SemiBold, fontSize = 14.sp) }
        items(state.accounts, key = { "edit_${it.id}" }) { acc ->
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = acc.selected, onCheckedChange = { onToggleSelect(acc.id) })
                            Text(acc.handle, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                        }
                        Row {
                            if (acc.draft.bioDraft.isNotBlank()) {
                                TextButton(onClick = {
                                    val cm = ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                                    cm.setPrimaryClip(ClipData.newPlainText("Bio", acc.draft.bioDraft))
                                    onShowToast("Copied bio draft for ${acc.handle}.")
                                }) { Text("Copy Bio", fontSize = 11.sp) }
                            }
                            TextButton(onClick = {
                                val intent = Intent(Intent.ACTION_VIEW, Uri.parse("https://www.instagram.com/${acc.username}/"))
                                ctx.startActivity(intent)
                            }) { Text("Open IG", fontSize = 11.sp) }
                        }
                    }
                    if (acc.draft.bioDraft.isNotBlank()) Text("Bio: ${acc.draft.bioDraft}", fontSize = 11.sp, color = FleetColors.TextSecondary)
                    if (acc.draft.titleDraft.isNotBlank()) Text("Title: ${acc.draft.titleDraft}", fontSize = 11.sp, color = FleetColors.TextSecondary)
                    if (acc.draft.defaultHashtags.isNotBlank()) Text("Tags: ${acc.draft.defaultHashtags}", fontSize = 11.sp, color = FleetColors.Info)
                    if (acc.draft.pollQuestionDraft.isNotBlank()) Text("Poll: ${acc.draft.pollQuestionDraft} (${acc.draft.pollOptionA}/${acc.draft.pollOptionB})", fontSize = 11.sp, color = FleetColors.Teal)
                }
            }
        }
    }
}
