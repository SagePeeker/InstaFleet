package com.instafleet.mobile.data

import com.instafleet.mobile.model.AuthProvider
import com.instafleet.mobile.model.IgAccount
import com.instafleet.mobile.model.MediaKind
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

data class QuotaInfo(val used: Int, val total: Int)

/**
 * Zero-bloat official Meta Graph API client using HttpURLConnection.
 * Supports Facebook Login for Business (graph.facebook.com) and Instagram Login (graph.instagram.com).
 * Note: Published captions/titles, profile bios, and native interactive polls are NOT writable via Meta's official API.
 */
class MetaGraphClient(private val apiVersionProvider: () -> String) {

    private fun host(provider: AuthProvider): String =
        if (provider == AuthProvider.INSTAGRAM_LOGIN) "https://graph.instagram.com"
        else "https://graph.facebook.com"

    private fun version(): String {
        val raw = apiVersionProvider().trim()
        return if (raw.isBlank()) "v27.0" else if (raw.startsWith("v")) raw else "v$raw"
    }

    private fun encode(v: String): String = URLEncoder.encode(v, "UTF-8")

    private fun redact(msg: String, secret: String): String {
        var out = msg
        if (secret.length >= 8) out = out.replace(secret, "[REDACTED]")
        return out.replace(Regex("(access_token)=([^&\\s\"']+)", RegexOption.IGNORE_CASE), "$1=[REDACTED]")
    }

    suspend fun testConnection(account: IgAccount, token: String): String = withContext(Dispatchers.IO) {
        val fields = if (account.authProvider == AuthProvider.INSTAGRAM_LOGIN) "user_id,username,followers_count" else "id,username,followers_count"
        val url = "${host(account.authProvider)}/${version()}/${encode(account.igUserId)}?fields=$fields&access_token=${encode(token)}"
        val obj = request("GET", url, null, token)
        "Connected as @${obj.optString("username")} (${obj.optLong("followers_count")} followers)"
    }

    suspend fun checkQuota(account: IgAccount, token: String): QuotaInfo = withContext(Dispatchers.IO) {
        val url = "${host(account.authProvider)}/${version()}/${encode(account.igUserId)}/content_publishing_limit?fields=quota_usage,config&access_token=${encode(token)}"
        val obj = request("GET", url, null, token)
        val arr = obj.optJSONArray("data")
        if (arr != null && arr.length() > 0) {
            val first = arr.getJSONObject(0)
            val used = first.optInt("quota_usage", 0)
            val total = first.optJSONObject("config")?.optInt("quota_total", 100) ?: 100
            QuotaInfo(used, if (total > 0) total else 100)
        } else QuotaInfo(0, 100)
    }

    suspend fun syncProfile(account: IgAccount, token: String): IgAccount = withContext(Dispatchers.IO) {
        val fields = "username,name,biography,followers_count,media_count"
        val url = "${host(account.authProvider)}/${version()}/${encode(account.igUserId)}?fields=$fields&access_token=${encode(token)}"
        val obj = request("GET", url, null, token)
        val quota = checkQuota(account, token)
        account.copy(
            username = obj.optString("username").ifBlank { account.username },
            displayName = obj.optString("name").ifBlank { account.displayName },
            biography = obj.optString("biography"),
            followers = obj.optLong("followers_count", account.followers),
            quotaUsed = quota.used,
            quotaTotal = quota.total,
            health = if (quota.used >= quota.total * 0.9) "RateLimited" else "Healthy",
            lastError = ""
        )
    }

    suspend fun createMediaContainer(
        account: IgAccount,
        token: String,
        mediaKind: MediaKind,
        publicHttpsUrl: String,
        caption: String
    ): String = withContext(Dispatchers.IO) {
        val form = mutableMapOf("access_token" to token)
        when (mediaKind) {
            MediaKind.IMAGE -> form["image_url"] = publicHttpsUrl
            MediaKind.STORY -> {
                form["media_type"] = "STORIES"
                form["video_url"] = publicHttpsUrl
            }
            else -> {
                form["media_type"] = "REELS"
                form["video_url"] = publicHttpsUrl
                form["share_to_feed"] = "true"
            }
        }
        if (mediaKind != MediaKind.STORY && caption.isNotBlank()) {
            form["caption"] = caption
        }
        val url = "${host(account.authProvider)}/${version()}/${encode(account.igUserId)}/media"
        val obj = request("POST", url, form, token)
        obj.optString("id").ifBlank { throw IllegalStateException("Meta API did not return a container ID.") }
    }

    suspend fun getContainerStatus(account: IgAccount, token: String, containerId: String): String = withContext(Dispatchers.IO) {
        val url = "${host(account.authProvider)}/${version()}/${encode(containerId)}?fields=status_code&access_token=${encode(token)}"
        request("GET", url, null, token).optString("status_code")
    }

    suspend fun publishContainer(account: IgAccount, token: String, containerId: String): String = withContext(Dispatchers.IO) {
        val url = "${host(account.authProvider)}/${version()}/${encode(account.igUserId)}/media_publish"
        val obj = request("POST", url, mapOf("creation_id" to containerId, "access_token" to token), token)
        obj.optString("id")
    }

    private fun request(method: String, urlStr: String, formBody: Map<String, String>?, secret: String): JSONObject {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 20_000
            readTimeout = 30_000
            setRequestProperty("Accept", "application/json")
        }
        try {
            if (formBody != null && method == "POST") {
                conn.doOutput = true
                conn.setRequestProperty("Content-Type", "application/x-www-form-urlencoded")
                val encoded = formBody.entries.joinToString("&") { (k, v) -> "${encode(k)}=${encode(v)}" }
                conn.outputStream.use { it.write(encoded.toByteArray(Charsets.UTF_8)) }
            }
            val code = conn.responseCode
            val stream = if (code in 200..299) conn.inputStream else conn.errorStream
            val body = stream?.bufferedReader()?.use { it.readText() }.orEmpty()
            if (code !in 200..299) {
                val errMsg = try {
                    JSONObject(body).optJSONObject("error")?.optString("message") ?: "HTTP $code"
                } catch (_: Exception) {
                    "HTTP $code"
                }
                throw IllegalStateException(redact(errMsg, secret))
            }
            return if (body.isBlank()) JSONObject() else JSONObject(body)
        } finally {
            conn.disconnect()
        }
    }
}
