package com.instafleet.mobile

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AddCircle
import androidx.compose.material.icons.filled.Dashboard
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.lifecycle.viewmodel.compose.viewModel
import com.instafleet.mobile.data.FleetViewModel
import com.instafleet.mobile.ui.*

enum class FleetTab(val label: String, val icon: ImageVector) {
    Dashboard("Dashboard", Icons.Default.Dashboard),
    Post("Post", Icons.Default.AddCircle),
    Edit("Edit", Icons.Default.Edit),
    Settings("Settings", Icons.Default.Settings)
}

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            InstaFleetTheme {
                InstaFleetMobileApp()
            }
        }
    }
}

@Composable
private fun InstaFleetMobileApp(vm: FleetViewModel = viewModel()) {
    val state by vm.ui.collectAsState()
    var activeTab by remember { mutableStateOf(FleetTab.Dashboard) }
    val snackbarHostState = remember { SnackbarHostState() }

    LaunchedEffect(state.toast) {
        if (state.toast.isNotBlank()) {
            snackbarHostState.showSnackbar(state.toast)
            vm.clearToast()
        }
    }

    Scaffold(
        containerColor = FleetColors.BgCanvas,
        snackbarHost = { SnackbarHost(snackbarHostState) },
        bottomBar = {
            NavigationBar(containerColor = FleetColors.BgNav) {
                FleetTab.entries.forEach { tab ->
                    NavigationBarItem(
                        selected = activeTab == tab,
                        onClick = { activeTab = tab },
                        icon = { Icon(tab.icon, contentDescription = tab.label) },
                        label = { Text(tab.label) },
                        colors = NavigationBarItemDefaults.colors(
                            selectedIconColor = FleetColors.AccentPink,
                            selectedTextColor = FleetColors.AccentPink,
                            indicatorColor = FleetColors.AccentPink.copy(alpha = 0.16f),
                            unselectedIconColor = FleetColors.TextSecondary,
                            unselectedTextColor = FleetColors.TextSecondary
                        )
                    )
                }
            }
        }
    ) { padding ->
        Box(modifier = Modifier.fillMaxSize().padding(padding)) {
            when (activeTab) {
                FleetTab.Dashboard -> DashboardScreen(
                    state = state,
                    onSyncAll = vm::syncSelectedAccounts
                )
                FleetTab.Post -> PostScreen(
                    state = state,
                    onToggleSelect = vm::toggleSelect,
                    onSelectAll = vm::selectAll,
                    onSelectGroup = vm::selectByGroup,
                    onLaunch = vm::launchBulkPost,
                    onShowToast = vm::showToast
                )
                FleetTab.Edit -> EditScreen(
                    state = state,
                    onApplyBulk = vm::applyBulkEditDraft,
                    onToggleSelect = vm::toggleSelect,
                    onSelectAll = vm::selectAll,
                    onShowToast = vm::showToast
                )
                FleetTab.Settings -> SettingsScreen(
                    state = state,
                    onAddAccount = vm::addLiveAccount,
                    onRemoveAccount = vm::removeAccount,
                    onLoadDemo = vm::loadDemo,
                    onClearDemo = vm::clearDemo,
                    onSaveSettings = vm::updateSettings
                )
            }
        }
    }
}
