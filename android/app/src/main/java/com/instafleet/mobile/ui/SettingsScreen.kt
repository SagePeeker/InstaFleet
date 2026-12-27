package com.instafleet.mobile.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.instafleet.mobile.data.FleetUiState
import com.instafleet.mobile.model.AppSettings
import com.instafleet.mobile.model.AuthProvider

@Composable
fun SettingsScreen(
    state: FleetUiState,
    onAddAccount: (String, String, String, AuthProvider, String) -> Unit,
    onRemoveAccount: (String) -> Unit,
    onLoadDemo: (Int) -> Unit,
    onClearDemo: () -> Unit,
    onSaveSettings: (AppSettings) -> Unit
) {
    var apiVersion by remember(state.settings.graphApiVersion) { mutableStateOf(state.settings.graphApiVersion) }
    var stagger by remember(state.settings.defaultStaggerSeconds) { mutableStateOf(state.settings.defaultStaggerSeconds.toString()) }
    var respectQuota by remember(state.settings.respectDailyQuota) { mutableStateOf(state.settings.respectDailyQuota) }
    var dryRunDefault by remember(state.settings.dryRunByDefault) { mutableStateOf(state.settings.dryRunByDefault) }

    var igUserId by remember { mutableStateOf("") }
    var username by remember { mutableStateOf("") }
    var group by remember { mutableStateOf("Brands") }
    var token by remember { mutableStateOf("") }
    var provider by remember { mutableStateOf(AuthProvider.FACEBOOK_BUSINESS) }

    LazyColumn(
        modifier = Modifier.fillMaxSize().padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
        contentPadding = PaddingValues(vertical = 14.dp)
    ) {
        item {
            Text("Settings & Linked Accounts", fontSize = 22.sp, fontWeight = FontWeight.Bold)
            Text("OAuth tokens are encrypted locally via Android Keystore (AES-256-GCM).", fontSize = 12.sp, color = FleetColors.TextSecondary)
        }

        // Link Official Account
        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Link Instagram Account (Official API)", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        FilterChip(selected = provider == AuthProvider.FACEBOOK_BUSINESS, onClick = { provider = AuthProvider.FACEBOOK_BUSINESS }, label = { Text("FB Business", fontSize = 11.sp) })
                        FilterChip(selected = provider == AuthProvider.INSTAGRAM_LOGIN, onClick = { provider = AuthProvider.INSTAGRAM_LOGIN }, label = { Text("IG Login", fontSize = 11.sp) })
                    }
                    OutlinedTextField(value = igUserId, onValueChange = { igUserId = it.filter(Char::isDigit) }, label = { Text("Numeric IG User ID") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = username, onValueChange = { username = it }, label = { Text("Username (no @)") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(value = group, onValueChange = { group = it }, label = { Text("Group") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    OutlinedTextField(
                        value = token,
                        onValueChange = { token = it },
                        label = { Text("Long-Lived Access Token") },
                        visualTransformation = PasswordVisualTransformation(),
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Button(
                        onClick = {
                            onAddAccount(igUserId, username, group, provider, token)
                            igUserId = ""; username = ""; token = ""
                        },
                        modifier = Modifier.fillMaxWidth()
                    ) { Text("Connect & Encrypt Account") }
                }
            }
        }

        // API Settings
        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Meta Graph API Settings", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedTextField(value = apiVersion, onValueChange = { apiVersion = it }, label = { Text("API Version") }, singleLine = true, modifier = Modifier.weight(1f))
                        OutlinedTextField(value = stagger, onValueChange = { stagger = it.filter(Char::isDigit) }, label = { Text("Stagger (s)") }, singleLine = true, modifier = Modifier.weight(1f))
                    }
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(checked = respectQuota, onCheckedChange = { respectQuota = it })
                        Text("Check 24h publish quota before posting", fontSize = 12.sp)
                    }
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(checked = dryRunDefault, onCheckedChange = { dryRunDefault = it })
                        Text("Default Post tab to Dry-Run simulation", fontSize = 12.sp)
                    }
                    Button(onClick = {
                        onSaveSettings(AppSettings(apiVersion, stagger.toIntOrNull() ?: 15, state.settings.maxRetries, respectQuota, dryRunDefault))
                    }) { Text("Save Settings") }
                }
            }
        }

        // Demo Sandbox Controls
        item {
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(12.dp), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Demo Sandbox", fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedButton(onClick = { onLoadDemo(24) }) { Text("24 Demo") }
                        Button(onClick = { onLoadDemo(100) }) { Text("100 Demo") }
                        TextButton(onClick = onClearDemo) { Text("Clear", color = FleetColors.Danger) }
                    }
                }
            }
        }

        item { Text("Linked Accounts (${state.accounts.size})", fontWeight = FontWeight.SemiBold, fontSize = 14.sp) }
        items(state.accounts, key = { "link_${it.id}" }) { acc ->
            Surface(color = FleetColors.BgCard, shape = RoundedCornerShape(10.dp), modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(12.dp), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text("${acc.handle} • ${acc.group}", fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                        Text("${acc.authProvider.name} • Quota ${acc.quotaUsed}/${acc.quotaTotal}", fontSize = 11.sp, color = FleetColors.TextSecondary)
                    }
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        BadgePill(acc.mode.name, if (acc.mode.name == "LIVE") FleetColors.Success else FleetColors.Teal)
                        TextButton(onClick = { onRemoveAccount(acc.id) }) { Text("Remove", color = FleetColors.Danger, fontSize = 11.sp) }
                    }
                }
            }
        }
    }
}
