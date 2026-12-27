package com.instafleet.mobile.data

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.instafleet.mobile.model.*
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.util.UUID
import kotlin.random.Random

data class FleetUiState(
    val settings: AppSettings = AppSettings(),
    val accounts: List<IgAccount> = emptyList(),
    val jobs: List<PublishJob> = emptyList(),
    val toast: String = "",
    val isWorking: Boolean = false
)

class FleetViewModel(app: Application) : AndroidViewModel(app) {

    private val store = SecureStore(app)
    private val graph = MetaGraphClient { _ui.value.settings.graphApiVersion }

    private val _ui = MutableStateFlow(FleetUiState())
    val ui: StateFlow<FleetUiState> = _ui.asStateFlow()

    init {
        val loaded = store.loadState()
        if (!loaded.demoSeededOnce && loaded.accounts.isEmpty()) {
            val demo = generateDemoAccounts(24)
            _ui.value = FleetUiState(settings = loaded.settings, accounts = demo, jobs = emptyList())
            persist(demoSeeded = true)
        } else {
            _ui.value = FleetUiState(settings = loaded.settings, accounts = loaded.accounts, jobs = loaded.jobs)
        }
    }

    private fun persist(demoSeeded: Boolean = true) {
        val cur = _ui.value
        store.saveState(PersistedFleetState(cur.settings, cur.accounts, cur.jobs.take(250), demoSeeded))
    }

    fun clearToast() {
        _ui.value = _ui.value.copy(toast = "")
    }

    fun showToast(msg: String) {
        _ui.value = _ui.value.copy(toast = msg)
    }

    fun toggleSelect(accountId: String) {
        val updated = _ui.value.accounts.map { if (it.id == accountId) it.copy(selected = !it.selected) else it }
        _ui.value = _ui.value.copy(accounts = updated)
        persist()
    }

    fun selectAll(selected: Boolean) {
        _ui.value = _ui.value.copy(accounts = _ui.value.accounts.map { it.copy(selected = selected) })
        persist()
    }

    fun selectByGroup(group: String) {
        _ui.value = _ui.value.copy(accounts = _ui.value.accounts.map { it.copy(selected = it.group.equals(group, ignoreCase = true)) })
        persist()
    }

    fun addLiveAccount(igUserId: String, username: String, group: String, provider: AuthProvider, token: String) {
        if (!igUserId.all(Char::isDigit) || igUserId.isBlank()) {
            showToast("IG User ID must be numeric.")
            return
        }
        if (username.isBlank() || token.length < 10) {
            showToast("Username and valid OAuth token are required.")
            return
        }
        val cleanUser = username.trim().removePrefix("@")
        val id = UUID.randomUUID().toString()
        store.saveToken(id, token)
        val acc = IgAccount(
            id = id,
            igUserId = igUserId.trim(),
            username = cleanUser,
            displayName = cleanUser,
            group = group.ifBlank { "Brands" },
            mode = AccountMode.LIVE,
            authProvider = provider,
            health = "Unknown"
        )
        _ui.value = _ui.value.copy(accounts = listOf(acc) + _ui.value.accounts, toast = "Linked ${acc.handle} (encrypted in Android Keystore).")
        persist()
    }

    fun removeAccount(accountId: String) {
        store.deleteToken(accountId)
        _ui.value = _ui.value.copy(
            accounts = _ui.value.accounts.filterNot { it.id == accountId },
            toast = "Account disconnected locally."
        )
        persist()
    }

    fun loadDemo(count: Int) {
        val liveOnly = _ui.value.accounts.filter { it.mode == AccountMode.LIVE }
        val demo = generateDemoAccounts(count)
        _ui.value = _ui.value.copy(accounts = liveOnly + demo, toast = "Loaded $count [DEMO] accounts for testing.")
        persist()
    }

    fun clearDemo() {
        val liveOnly = _ui.value.accounts.filter { it.mode == AccountMode.LIVE }
        _ui.value = _ui.value.copy(accounts = liveOnly, toast = "Cleared all Demo accounts.")
        persist()
    }

    fun updateSettings(newSettings: AppSettings) {
        _ui.value = _ui.value.copy(settings = newSettings, toast = "Settings saved.")
        persist()
    }

    fun syncSelectedAccounts() {
        val targets = _ui.value.accounts.filter { it.selected }.ifEmpty { _ui.value.accounts }
        if (targets.isEmpty()) {
            showToast("No accounts to sync.")
            return
        }
        viewModelScope.launch {
            _ui.value = _ui.value.copy(isWorking = true)
            var ok = 0
            var fail = 0
            val map = _ui.value.accounts.associateBy { it.id }.toMutableMap()
            for (acc in targets) {
                if (acc.mode == AccountMode.DEMO) {
                    delay(40)
                    val bump = Random.nextLong(200, 1800)
                    map[acc.id] = acc.copy(
                        followers = acc.followers + Random.nextLong(0, 12),
                        totalViews = acc.totalViews + bump,
                        totalReach = acc.totalReach + (bump * 0.76).toLong(),
                        health = if (acc.quotaUsed >= 90) "RateLimited" else "Healthy"
                    )
                    ok++
                } else {
                    try {
                        val token = store.getToken(acc.id)
                        map[acc.id] = graph.syncProfile(acc, token)
                        ok++
                    } catch (e: Exception) {
                        map[acc.id] = acc.copy(health = "Error", lastError = e.message ?: "Sync failed")
                        fail++
                    }
                }
            }
            _ui.value = _ui.value.copy(
                accounts = _ui.value.accounts.map { map[it.id] ?: it },
                isWorking = false,
                toast = "Synced $ok account(s)" + if (fail > 0) ", $fail failed" else "."
            )
            persist()
        }
    }

    /**
     * Bulk-updates draft metadata (bio target, post title, @mentions, #hashtags, poll draft, overlay heading/CTA)
     * across all selected accounts. Official Graph API does not allow patching live bio/title/polls, so InstaFleet
     * saves these drafts per account for 1-click Copy & upcoming posts!
     */
    fun applyBulkEditDraft(draftUpdate: AccountDraftMeta, onlyNonBlankFields: Boolean) {
        val targets = _ui.value.accounts.filter { it.selected }
        if (targets.isEmpty()) {
            showToast("Select one or more accounts first.")
            return
        }
        val updated = _ui.value.accounts.map { acc ->
            if (!acc.selected) acc
            else {
                val cur = acc.draft
                acc.copy(
                    draft = AccountDraftMeta(
                        bioDraft = if (!onlyNonBlankFields || draftUpdate.bioDraft.isNotBlank()) draftUpdate.bioDraft else cur.bioDraft,
                        titleDraft = if (!onlyNonBlankFields || draftUpdate.titleDraft.isNotBlank()) draftUpdate.titleDraft else cur.titleDraft,
                        defaultMentions = if (!onlyNonBlankFields || draftUpdate.defaultMentions.isNotBlank()) draftUpdate.defaultMentions else cur.defaultMentions,
                        defaultHashtags = if (!onlyNonBlankFields || draftUpdate.defaultHashtags.isNotBlank()) draftUpdate.defaultHashtags else cur.defaultHashtags,
                        pollQuestionDraft = if (!onlyNonBlankFields || draftUpdate.pollQuestionDraft.isNotBlank()) draftUpdate.pollQuestionDraft else cur.pollQuestionDraft,
                        pollOptionA = if (!onlyNonBlankFields || draftUpdate.pollOptionA.isNotBlank()) draftUpdate.pollOptionA else cur.pollOptionA,
                        pollOptionB = if (!onlyNonBlankFields || draftUpdate.pollOptionB.isNotBlank()) draftUpdate.pollOptionB else cur.pollOptionB,
                        overlayMode = if (!onlyNonBlankFields || draftUpdate.overlayMode != OverlayMode.NONE) draftUpdate.overlayMode else cur.overlayMode,
                        overlayHeading = if (!onlyNonBlankFields || draftUpdate.overlayHeading.isNotBlank()) draftUpdate.overlayHeading else cur.overlayHeading,
                        overlayFollowCta = if (!onlyNonBlankFields || draftUpdate.overlayFollowCta.isNotBlank()) draftUpdate.overlayFollowCta else cur.overlayFollowCta
                    )
                )
            }
        }
        _ui.value = _ui.value.copy(accounts = updated, toast = "Updated draft data for ${targets.size} account(s).")
        persist()
    }

    fun launchBulkPost(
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
    ) {
        val targets = _ui.value.accounts.filter { it.selected }
        if (targets.isEmpty()) {
            showToast("Select at least one account to post to.")
            return
        }
        if (!dryRun && targets.any { it.mode == AccountMode.LIVE }) {
            if (!publicHttpsUrl.trim().startsWith("https://", ignoreCase = true)) {
                showToast("Live API publishing from Android requires a publicly accessible https:// media URL.")
                return
            }
        }

        val newJobs = targets.mapIndexed { idx, acc ->
            val parts = listOfNotNull(
                title.ifBlank { acc.draft.titleDraft }.takeIf { it.isNotBlank() },
                renderTokens(caption, acc, idx).takeIf { it.isNotBlank() },
                pollPrompt.ifBlank { acc.draft.pollQuestionDraft }.takeIf { it.isNotBlank() }?.let { "Poll: $it" },
                mentions.ifBlank { acc.draft.defaultMentions }.takeIf { it.isNotBlank() },
                hashtags.ifBlank { acc.draft.defaultHashtags }.takeIf { it.isNotBlank() }
            )
            PublishJob(
                id = UUID.randomUUID().toString(),
                accountId = acc.id,
                accountUsername = acc.username,
                mode = acc.mode,
                mediaKind = mediaKind,
                caption = parts.joinToString("\n\n").take(2200),
                overlayApplied = overlayMode != OverlayMode.NONE || acc.draft.overlayMode != OverlayMode.NONE
            )
        }

        _ui.value = _ui.value.copy(
            jobs = newJobs + _ui.value.jobs,
            isWorking = true,
            toast = "Queued ${newJobs.size} post job(s)" + if (dryRun) " [DRY-RUN]" else ""
        )
        persist()

        viewModelScope.launch {
            val accMap = _ui.value.accounts.associateBy { it.id }
            val jobMap = _ui.value.jobs.associateBy { it.id }.toMutableMap()
            val settings = _ui.value.settings

            for ((index, job) in newJobs.withIndex()) {
                val acc = accMap[job.accountId] ?: continue
                try {
                    jobMap[job.id] = job.copy(status = JobStatus.CHECKING_QUOTA)
                    emitJobs(jobMap)

                    if (settings.respectDailyQuota && acc.quotaUsed >= acc.quotaTotal) {
                        jobMap[job.id] = job.copy(status = JobStatus.SKIPPED, errorMessage = "Quota reached (${acc.quotaUsed}/${acc.quotaTotal})")
                        emitJobs(jobMap)
                        continue
                    }

                    if (dryRun || acc.mode == AccountMode.DEMO) {
                        delay(160)
                        jobMap[job.id] = job.copy(
                            status = JobStatus.PUBLISHED,
                            containerId = "demo_${job.id.take(8)}",
                            publishedMediaId = if (dryRun) "dryrun_${job.id.take(8)}" else "demo_pub_${Random.nextInt(10000, 99999)}"
                        )
                    } else {
                        val token = store.getToken(acc.id)
                        jobMap[job.id] = job.copy(status = JobStatus.INITIALIZING)
                        emitJobs(jobMap)

                        val cntId = graph.createMediaContainer(acc, token, mediaKind, publicHttpsUrl.trim(), job.caption)
                        jobMap[job.id] = jobMap[job.id]!!.copy(status = JobStatus.PROCESSING, containerId = cntId)
                        emitJobs(jobMap)

                        var ready = false
                        repeat(24) {
                            val code = graph.getContainerStatus(acc, token, cntId)
                            if (code.equals("FINISHED", true)) { ready = true; return@repeat }
                            if (code.equals("ERROR", true) || code.equals("EXPIRED", true)) {
                                throw IllegalStateException("Meta container status: $code")
                            }
                            delay(4000)
                        }
                        if (!ready) throw IllegalStateException("Timed out processing container $cntId")

                        jobMap[job.id] = jobMap[job.id]!!.copy(status = JobStatus.PUBLISHING)
                        emitJobs(jobMap)
                        val pubId = graph.publishContainer(acc, token, cntId)
                        jobMap[job.id] = jobMap[job.id]!!.copy(status = JobStatus.PUBLISHED, publishedMediaId = pubId)
                    }
                } catch (e: Exception) {
                    jobMap[job.id] = (jobMap[job.id] ?: job).copy(status = JobStatus.FAILED, errorMessage = e.message ?: "Error")
                }

                emitJobs(jobMap)
                if (!dryRun && index < newJobs.lastIndex && staggerSeconds > 0) {
                    delay(staggerSeconds.coerceIn(1, 300) * 1000L)
                }
            }
            _ui.value = _ui.value.copy(isWorking = false, toast = "Bulk post run finished.")
            persist()
        }
    }

    private fun emitJobs(jobMap: Map<String, PublishJob>) {
        _ui.value = _ui.value.copy(jobs = _ui.value.jobs.map { jobMap[it.id] ?: it })
    }

    private fun generateDemoAccounts(count: Int): List<IgAccount> {
        val groups = listOf("Brands", "Regional", "Creators", "Campaigns")
        val prefixes = listOf("pulse", "north", "studio", "craft", "drift", "spark", "aura", "lumen")
        val suffixes = listOf("daily", "hq", "media", "reels", "labs", "club", "edits", "live")
        val rng = Random(42)
        return List(count) { i ->
            val idx = i + 1
            val views = rng.nextLong(28_000, 420_000)
            val reach = (views * 0.74).toLong()
            val likes = (reach * 0.065).toLong()
            val cmts = (likes * 0.05).toLong()
            val uname = "${prefixes[(idx * 3) % prefixes.size]}_${suffixes[(idx * 5) % suffixes.size]}_${idx.toString().padStart(3, '0')}"
            IgAccount(
                id = "demo_$idx",
                igUserId = "17849000${idx.toString().padStart(6, '0')}",
                username = uname,
                displayName = "${prefixes[(idx * 3) % prefixes.size].replaceFirstChar(Char::uppercase)} #$idx",
                group = groups[i % groups.size],
                mode = AccountMode.DEMO,
                followers = rng.nextLong(4_500, 140_000),
                totalViews = views,
                totalReach = reach,
                totalLikes = likes,
                totalComments = cmts,
                quotaUsed = if (idx % 19 == 0) 95 else rng.nextInt(1, 28),
                quotaTotal = 100,
                health = when {
                    idx % 17 == 0 -> "NeedsReauth"
                    idx % 19 == 0 -> "RateLimited"
                    else -> "Healthy"
                },
                biography = "[DEMO] Sample Instagram profile for InstaFleet mobile.",
                dailyViews = List(14) { d -> (rng.nextLong(1_500, 22_000) * (0.65 + d * 0.03)).toLong() },
                selected = i < 5
            )
        }
    }
}
