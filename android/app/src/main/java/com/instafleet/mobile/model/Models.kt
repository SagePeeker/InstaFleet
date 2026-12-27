package com.instafleet.mobile.model

import kotlinx.serialization.Serializable

@Serializable
enum class AccountMode { LIVE, DEMO }

@Serializable
enum class AuthProvider { FACEBOOK_BUSINESS, INSTAGRAM_LOGIN }

@Serializable
enum class MediaKind { REELS, VIDEO, IMAGE, STORY }

@Serializable
enum class OverlayMode { NONE, FRAMED_BORDER, FLOAT_OVER_VIDEO }

@Serializable
enum class JobStatus { PENDING, CHECKING_QUOTA, INITIALIZING, PROCESSING, PUBLISHING, PUBLISHED, FAILED, SKIPPED }

@Serializable
data class AccountDraftMeta(
    val bioDraft: String = "",
    val titleDraft: String = "",
    val defaultMentions: String = "",
    val defaultHashtags: String = "",
    val pollQuestionDraft: String = "",
    val pollOptionA: String = "",
    val pollOptionB: String = "",
    val overlayMode: OverlayMode = OverlayMode.NONE,
    val overlayHeading: String = "",
    val overlayFollowCta: String = "Follow {handle}"
)

@Serializable
data class IgAccount(
    val id: String,
    val igUserId: String,
    val username: String,
    val displayName: String,
    val group: String = "Brands",
    val mode: AccountMode = AccountMode.LIVE,
    val authProvider: AuthProvider = AuthProvider.FACEBOOK_BUSINESS,
    val followers: Long = 0,
    val totalViews: Long = 0,
    val totalReach: Long = 0,
    val totalLikes: Long = 0,
    val totalComments: Long = 0,
    val quotaUsed: Int = 0,
    val quotaTotal: Int = 100,
    val health: String = "Healthy",
    val biography: String = "",
    val lastError: String = "",
    val dailyViews: List<Long> = emptyList(),
    val draft: AccountDraftMeta = AccountDraftMeta(),
    val selected: Boolean = false
) {
    val handle: String get() = if (username.startsWith("@")) username else "@$username"
    val engagementRate: Double
        get() = if (totalReach > 0) ((totalLikes + totalComments).toDouble() / totalReach.toDouble()) * 100.0 else 0.0
}

@Serializable
data class PublishJob(
    val id: String,
    val accountId: String,
    val accountUsername: String,
    val mode: AccountMode,
    val mediaKind: MediaKind,
    val caption: String,
    val status: JobStatus = JobStatus.PENDING,
    val containerId: String = "",
    val publishedMediaId: String = "",
    val errorMessage: String = "",
    val overlayApplied: Boolean = false,
    val updatedAtMs: Long = System.currentTimeMillis()
)

@Serializable
data class AppSettings(
    val graphApiVersion: String = "v27.0",
    val defaultStaggerSeconds: Int = 15,
    val maxRetries: Int = 2,
    val respectDailyQuota: Boolean = true,
    val dryRunByDefault: Boolean = true
)

@Serializable
data class PersistedFleetState(
    val settings: AppSettings = AppSettings(),
    val accounts: List<IgAccount> = emptyList(),
    val jobs: List<PublishJob> = emptyList(),
    val demoSeededOnce: Boolean = false
)

fun renderTokens(template: String, account: IgAccount, index: Int): String {
    var out = template
    val choiceRegex = Regex("""\{choice:([^{}]+)\}""", RegexOption.IGNORE_CASE)
    out = choiceRegex.replace(out) { match ->
        val opts = match.groupValues[1].split("|").map { it.trim() }.filter { it.isNotEmpty() }
        if (opts.isEmpty()) "" else {
            val idx = ((account.id.hashCode() xor index) and 0x7fffffff) % opts.size
            opts[idx]
        }
    }
    return out
        .replace("{username}", account.username, ignoreCase = true)
        .replace("{handle}", account.handle, ignoreCase = true)
        .replace("{name}", account.displayName.ifBlank { account.username }, ignoreCase = true)
        .replace("{group}", account.group, ignoreCase = true)
        .trim()
}

fun formatCompact(value: Long): String = when {
    value >= 1_000_000_000L -> String.format("%.1fB", value / 1_000_000_000.0)
    value >= 1_000_000L -> String.format("%.1fM", value / 1_000_000.0)
    value >= 1_000L -> String.format("%.1fK", value / 1_000.0)
    else -> value.toString()
}
