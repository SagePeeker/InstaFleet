package com.instafleet.app;

import android.os.Build;
import org.json.JSONArray;
import org.json.JSONObject;
import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/**
 * Two-way encrypted sync client compatible with Windows InstaFleet LanSyncServer and .ifsync files.
 */
public final class SyncClient {

    private SyncClient() {}

    public static String buildBundleJson(
            Models.AppSettings settings,
            List<Models.IgAccount> accounts,
            List<String> deletedIgUserIds,
            List<Models.MediaPost> mediaPosts,
            List<Models.CommentItem> comments,
            List<Models.PublishJob> jobs,
            KeystoreVault vault,
            boolean includeTokens) throws Exception {

        JSONObject root = new JSONObject();
        root.put("schemaVersion", 2);
        root.put("deviceName", Build.MODEL == null ? "Android" : Build.MODEL);
        root.put("exportedAtMs", System.currentTimeMillis());

        JSONObject st = new JSONObject();
        st.put("graphApiVersion", settings.graphApiVersion);
        st.put("defaultStaggerSeconds", settings.defaultStaggerSeconds);
        st.put("defaultMaxConcurrency", 2);
        st.put("defaultMaxRetries", 3);
        root.put("settings", st);

        JSONArray delArr = new JSONArray();
        for (String id : deletedIgUserIds) delArr.put(id);
        root.put("deletedIgUserIds", delArr);

        Map<String, Models.IgAccount> byId = new HashMap<>();
        JSONArray aArr = new JSONArray();
        for (Models.IgAccount a : accounts) {
            byId.put(a.id, a);
            JSONObject ao = new JSONObject();
            ao.put("id", a.id);
            ao.put("igUserId", a.igUserId);
            ao.put("username", a.username);
            ao.put("displayName", a.displayName);
            ao.put("group", a.group);
            ao.put("tags", a.tags);
            ao.put("authProvider", a.authProvider);
            if (includeTokens) {
                try {
                    String tok = vault.getToken(a.id);
                    if (tok != null && !tok.isEmpty()) ao.put("accessToken", tok);
                } catch (Exception ignored) {}
            }
            if (a.tokenExpiresAtMs > 0) ao.put("tokenExpiresAtMs", a.tokenExpiresAtMs);
            ao.put("followers", a.followers);
            ao.put("biography", a.biography);
            ao.put("health", a.health);
            ao.put("lastError", a.lastError);
            ao.put("quotaUsed", a.quotaUsed);
            ao.put("quotaTotal", a.quotaTotal);
            ao.put("totalViews", a.totalViews);
            ao.put("totalReach", a.totalReach);
            ao.put("totalLikes", a.totalLikes);
            ao.put("totalComments", a.totalComments);
            ao.put("totalShares", a.totalShares);
            ao.put("totalSaves", a.totalSaves);
            ao.put("avgEngagementRate", a.engagementRate());
            ao.put("updatedAtMs", a.updatedAtMs);

            ao.put("bioDraft", a.bioDraft);
            ao.put("titleDraft", a.titleDraft);
            ao.put("mentionsDraft", a.mentionsDraft);
            ao.put("hashtagsDraft", a.hashtagsDraft);
            ao.put("pollQuestion", a.pollQuestion);
            ao.put("pollOptionA", a.pollOptionA);
            ao.put("pollOptionB", a.pollOptionB);
            ao.put("draftUpdatedAtMs", a.draftUpdatedAtMs);

            ao.put("overlayMode", a.overlayMode);
            ao.put("overlayHeading", a.overlayHeading);
            ao.put("overlayFollowCta", a.overlayFollowCta);
            ao.put("overlayAccentHex", a.overlayAccentHex);
            ao.put("overlayFrameBgHex", a.overlayFrameBgHex);

            JSONArray dm = new JSONArray();
            for (int i = 0; i < a.dailyDates.length; i++) {
                if (a.dailyDates[i] == null || a.dailyDates[i].isEmpty()) continue;
                JSONObject pt = new JSONObject();
                pt.put("date", a.dailyDates[i]);
                pt.put("views", a.dailyViews[i]);
                dm.put(pt);
            }
            ao.put("dailyMetrics", dm);
            aArr.put(ao);
        }
        root.put("accounts", aArr);

        JSONArray pArr = new JSONArray();
        for (int i = 0; i < Math.min(250, mediaPosts.size()); i++) {
            Models.MediaPost p = mediaPosts.get(i);
            Models.IgAccount acc = byId.get(p.accountId);
            String igId = acc != null ? acc.igUserId : p.accountIgUserId;
            if (igId.isEmpty()) continue;
            JSONObject po = new JSONObject();
            po.put("accountIgUserId", igId);
            po.put("accountUsername", p.accountUsername);
            po.put("accountGroup", p.accountGroup);
            po.put("igMediaId", p.igMediaId);
            po.put("caption", p.caption);
            po.put("mediaProductType", p.mediaProductType);
            po.put("permalink", p.permalink);
            po.put("timestampMs", p.timestampMs);
            po.put("views", p.views);
            po.put("reach", p.reach);
            po.put("likes", p.likes);
            po.put("commentsCount", p.commentsCount);
            po.put("shares", p.shares);
            po.put("saves", p.saves);
            po.put("engagementRate", p.engagementRate);
            pArr.put(po);
        }
        root.put("mediaPosts", pArr);

        JSONArray cArr = new JSONArray();
        for (int i = 0; i < Math.min(300, comments.size()); i++) {
            Models.CommentItem c = comments.get(i);
            Models.IgAccount acc = byId.get(c.accountId);
            String igId = acc != null ? acc.igUserId : c.accountIgUserId;
            if (igId.isEmpty()) continue;
            JSONObject co = new JSONObject();
            co.put("accountIgUserId", igId);
            co.put("accountUsername", c.accountUsername);
            co.put("igCommentId", c.igCommentId);
            co.put("igMediaId", c.igMediaId);
            co.put("authorUsername", c.authorUsername);
            co.put("text", c.text);
            co.put("timestampMs", c.timestampMs);
            co.put("isHidden", c.isHidden);
            co.put("isDeleted", c.isDeleted);
            co.put("likeCount", c.likeCount);
            co.put("hasOwnerReply", c.hasOwnerReply);
            co.put("lastActionStatus", c.lastActionStatus);
            cArr.put(co);
        }
        root.put("comments", cArr);

        JSONArray jArr = new JSONArray();
        for (int i = 0; i < Math.min(200, jobs.size()); i++) {
            Models.PublishJob j = jobs.get(i);
            Models.IgAccount acc = byId.get(j.accountId);
            JSONObject jo = new JSONObject();
            jo.put("id", j.id);
            jo.put("campaignId", j.campaignId);
            jo.put("campaignName", j.campaignName);
            jo.put("accountIgUserId", acc != null ? acc.igUserId : j.accountIgUserId);
            jo.put("accountUsername", j.accountUsername);
            jo.put("mediaKind", j.mediaKind);
            jo.put("caption", j.caption);
            jo.put("status", j.status);
            jo.put("containerId", j.containerId);
            jo.put("publishedMediaId", j.publishedMediaId);
            jo.put("permalink", j.permalink);
            jo.put("errorMessage", j.errorMessage);
            jo.put("overlayApplied", j.overlayPlanned);
            jo.put("updatedAtMs", j.updatedAtMs);
            jArr.put(jo);
        }
        root.put("jobs", jArr);
        return root.toString();
    }

    public static String mergeBundleJson(
            String jsonStr,
            Models.AppSettings settings,
            List<Models.IgAccount> accounts,
            List<String> deletedIgUserIds,
            List<Models.MediaPost> mediaPosts,
            List<Models.CommentItem> comments,
            List<Models.PublishJob> jobs,
            KeystoreVault vault) throws Exception {

        JSONObject root = new JSONObject(jsonStr);
        long exportedAt = root.optLong("exportedAtMs", System.currentTimeMillis());

        // 1. Tombstones
        JSONArray delArr = root.optJSONArray("deletedIgUserIds");
        int removed = 0;
        if (delArr != null) {
            for (int i = 0; i < delArr.length(); i++) {
                String del = delArr.optString(i);
                if (del.isEmpty()) continue;
                if (!deletedIgUserIds.contains(del)) deletedIgUserIds.add(del);
                for (int k = accounts.size() - 1; k >= 0; k--) {
                    if (del.equalsIgnoreCase(accounts.get(k).igUserId)) {
                        vault.deleteToken(accounts.get(k).id);
                        accounts.remove(k);
                        removed++;
                    }
                }
            }
        }
        Set<String> allDel = new HashSet<>(deletedIgUserIds);

        // 2. Settings
        JSONObject st = root.optJSONObject("settings");
        if (st != null && !st.optString("graphApiVersion").isEmpty()) {
            settings.graphApiVersion = st.optString("graphApiVersion");
        }

        // 3. Accounts
        int added = 0, updated = 0;
        JSONArray aArr = root.optJSONArray("accounts");
        if (aArr != null) {
            for (int i = 0; i < aArr.length(); i++) {
                JSONObject ao = aArr.getJSONObject(i);
                String igId = ao.optString("igUserId");
                if (igId.isEmpty() || allDel.contains(igId)) continue;

                long inUpd = ao.optLong("updatedAtMs", exportedAt);
                long inDraftUpd = ao.optLong("draftUpdatedAtMs", exportedAt);
                String plainTok = ao.optString("accessToken", "");

                Models.IgAccount ex = null;
                for (Models.IgAccount a : accounts) {
                    if (igId.equalsIgnoreCase(a.igUserId)) { ex = a; break; }
                }

                if (ex == null) {
                    Models.IgAccount a = new Models.IgAccount();
                    a.id = ao.optString("id", a.id);
                    a.igUserId = igId;
                    a.username = ao.optString("username");
                    a.displayName = ao.optString("displayName");
                    a.group = ao.optString("group", "Brands");
                    a.tags = ao.optString("tags");
                    a.authProvider = ao.optString("authProvider", "FB_BUSINESS");
                    a.tokenExpiresAtMs = ao.optLong("tokenExpiresAtMs");
                    a.followers = ao.optLong("followers");
                    a.biography = ao.optString("biography");
                    a.health = ao.optString("health", "Unknown");
                    a.lastError = ao.optString("lastError");
                    a.quotaUsed = ao.optInt("quotaUsed");
                    a.quotaTotal = Math.max(1, ao.optInt("quotaTotal", 100));
                    a.totalViews = ao.optLong("totalViews");
                    a.totalReach = ao.optLong("totalReach");
                    a.totalLikes = ao.optLong("totalLikes");
                    a.totalComments = ao.optLong("totalComments");
                    a.totalShares = ao.optLong("totalShares");
                    a.totalSaves = ao.optLong("totalSaves");
                    a.updatedAtMs = inUpd;
                    a.bioDraft = ao.optString("bioDraft");
                    a.titleDraft = ao.optString("titleDraft");
                    a.mentionsDraft = ao.optString("mentionsDraft");
                    a.hashtagsDraft = ao.optString("hashtagsDraft");
                    a.pollQuestion = ao.optString("pollQuestion");
                    a.pollOptionA = ao.optString("pollOptionA");
                    a.pollOptionB = ao.optString("pollOptionB");
                    a.draftUpdatedAtMs = inDraftUpd;
                    a.overlayMode = ao.optString("overlayMode", "GLOBAL");
                    a.overlayHeading = ao.optString("overlayHeading");
                    a.overlayFollowCta = ao.optString("overlayFollowCta", "Follow {handle}");
                    a.overlayAccentHex = ao.optString("overlayAccentHex", "#E1306C");
                    a.overlayFrameBgHex = ao.optString("overlayFrameBgHex", "#0D1117");
                    applyDaily(a, ao.optJSONArray("dailyMetrics"));
                    if (!plainTok.isEmpty()) vault.saveToken(a.id, plainTok);
                    accounts.add(a);
                    added++;
                } else {
                    boolean changed = false;
                    if (!plainTok.isEmpty()) {
                        String curTok = "";
                        try { curTok = vault.getToken(ex.id); } catch (Exception ignored) {}
                        if (curTok.isEmpty() || inUpd > ex.updatedAtMs) {
                            vault.saveToken(ex.id, plainTok);
                            changed = true;
                        }
                    }
                    if (inUpd > ex.updatedAtMs) {
                        ex.username = ao.optString("username", ex.username);
                        ex.displayName = ao.optString("displayName", ex.displayName);
                        ex.group = ao.optString("group", ex.group);
                        ex.tags = ao.optString("tags", ex.tags);
                        ex.authProvider = ao.optString("authProvider", ex.authProvider);
                        ex.followers = Math.max(ex.followers, ao.optLong("followers"));
                        String bio = ao.optString("biography");
                        if (!bio.isEmpty()) ex.biography = bio;
                        ex.health = ao.optString("health", ex.health);
                        ex.lastError = ao.optString("lastError");
                        ex.quotaUsed = ao.optInt("quotaUsed");
                        ex.quotaTotal = Math.max(1, ao.optInt("quotaTotal", ex.quotaTotal));
                        ex.totalViews = Math.max(ex.totalViews, ao.optLong("totalViews"));
                        ex.totalReach = Math.max(ex.totalReach, ao.optLong("totalReach"));
                        ex.totalLikes = Math.max(ex.totalLikes, ao.optLong("totalLikes"));
                        ex.totalComments = Math.max(ex.totalComments, ao.optLong("totalComments"));
                        ex.totalShares = Math.max(ex.totalShares, ao.optLong("totalShares"));
                        ex.totalSaves = Math.max(ex.totalSaves, ao.optLong("totalSaves"));
                        ex.updatedAtMs = inUpd;
                        applyDaily(ex, ao.optJSONArray("dailyMetrics"));
                        changed = true;
                    }
                    if (inDraftUpd > ex.draftUpdatedAtMs) {
                        ex.bioDraft = ao.optString("bioDraft");
                        ex.titleDraft = ao.optString("titleDraft");
                        ex.mentionsDraft = ao.optString("mentionsDraft");
                        ex.hashtagsDraft = ao.optString("hashtagsDraft");
                        ex.pollQuestion = ao.optString("pollQuestion");
                        ex.pollOptionA = ao.optString("pollOptionA");
                        ex.pollOptionB = ao.optString("pollOptionB");
                        ex.overlayMode = ao.optString("overlayMode", ex.overlayMode);
                        ex.overlayHeading = ao.optString("overlayHeading");
                        ex.overlayFollowCta = ao.optString("overlayFollowCta", ex.overlayFollowCta);
                        ex.draftUpdatedAtMs = inDraftUpd;
                        changed = true;
                    }
                    if (changed) updated++;
                }
            }
        }

        // Map IgUserId -> Account
        Map<String, Models.IgAccount> byIgId = new HashMap<>();
        for (Models.IgAccount a : accounts) byIgId.put(a.igUserId, a);

        // 4. Media Posts
        int postsMerged = 0;
        JSONArray pArr = root.optJSONArray("mediaPosts");
        if (pArr != null) {
            for (int i = 0; i < pArr.length(); i++) {
                JSONObject po = pArr.getJSONObject(i);
                Models.IgAccount acc = byIgId.get(po.optString("accountIgUserId"));
                if (acc == null) continue;
                String mid = po.optString("igMediaId");
                Models.MediaPost ex = null;
                for (Models.MediaPost p : mediaPosts) {
                    if (acc.id.equals(p.accountId) && mid.equals(p.igMediaId)) { ex = p; break; }
                }
                if (ex == null) {
                    Models.MediaPost p = new Models.MediaPost();
                    p.accountId = acc.id;
                    p.accountIgUserId = acc.igUserId;
                    p.accountUsername = po.optString("accountUsername", acc.username);
                    p.accountGroup = po.optString("accountGroup", acc.group);
                    p.igMediaId = mid;
                    p.caption = po.optString("caption");
                    p.mediaProductType = po.optString("mediaProductType", "REELS");
                    p.permalink = po.optString("permalink");
                    p.timestampMs = po.optLong("timestampMs");
                    p.views = po.optLong("views");
                    p.reach = po.optLong("reach");
                    p.likes = po.optLong("likes");
                    p.commentsCount = po.optLong("commentsCount");
                    p.shares = po.optLong("shares");
                    p.saves = po.optLong("saves");
                    p.engagementRate = po.optDouble("engagementRate");
                    mediaPosts.add(p);
                    postsMerged++;
                } else if (po.optLong("views") >= ex.views) {
                    ex.views = po.optLong("views");
                    ex.reach = po.optLong("reach");
                    ex.likes = po.optLong("likes");
                    ex.commentsCount = po.optLong("commentsCount");
                    ex.shares = po.optLong("shares");
                    ex.saves = po.optLong("saves");
                    ex.engagementRate = po.optDouble("engagementRate");
                }
            }
        }

        // 5. Comments
        int cmtsMerged = 0;
        JSONArray cArr = root.optJSONArray("comments");
        if (cArr != null) {
            for (int i = 0; i < cArr.length(); i++) {
                JSONObject co = cArr.getJSONObject(i);
                Models.IgAccount acc = byIgId.get(co.optString("accountIgUserId"));
                if (acc == null) continue;
                String cid = co.optString("igCommentId");
                Models.CommentItem ex = null;
                for (Models.CommentItem c : comments) {
                    if (acc.id.equals(c.accountId) && cid.equals(c.igCommentId)) { ex = c; break; }
                }
                if (ex == null) {
                    Models.CommentItem c = new Models.CommentItem();
                    c.accountId = acc.id;
                    c.accountIgUserId = acc.igUserId;
                    c.accountUsername = co.optString("accountUsername", acc.username);
                    c.igCommentId = cid;
                    c.igMediaId = co.optString("igMediaId");
                    c.authorUsername = co.optString("authorUsername");
                    c.text = co.optString("text");
                    c.timestampMs = co.optLong("timestampMs");
                    c.isHidden = co.optBoolean("isHidden");
                    c.isDeleted = co.optBoolean("isDeleted");
                    c.likeCount = co.optInt("likeCount");
                    c.hasOwnerReply = co.optBoolean("hasOwnerReply");
                    c.lastActionStatus = co.optString("lastActionStatus");
                    comments.add(c);
                    cmtsMerged++;
                } else {
                    if (co.optBoolean("isDeleted")) ex.isDeleted = true;
                    if (co.optBoolean("hasOwnerReply")) ex.hasOwnerReply = true;
                    ex.isHidden = ex.isHidden || co.optBoolean("isHidden");
                }
            }
        }

        // 6. Jobs
        int jobsMerged = 0;
        JSONArray jArr = root.optJSONArray("jobs");
        if (jArr != null) {
            for (int i = 0; i < jArr.length(); i++) {
                JSONObject jo = jArr.getJSONObject(i);
                String jid = jo.optString("id");
                if (jid.isEmpty()) continue;
                Models.PublishJob ex = null;
                for (Models.PublishJob j : jobs) {
                    if (jid.equals(j.id)) { ex = j; break; }
                }
                long jUpd = jo.optLong("updatedAtMs", exportedAt);
                if (ex == null) {
                    Models.IgAccount acc = byIgId.get(jo.optString("accountIgUserId"));
                    Models.PublishJob j = new Models.PublishJob();
                    j.id = jid;
                    j.campaignId = jo.optString("campaignId");
                    j.campaignName = jo.optString("campaignName", "Windows Campaign");
                    j.accountId = acc != null ? acc.id : "";
                    j.accountIgUserId = jo.optString("accountIgUserId");
                    j.accountUsername = jo.optString("accountUsername");
                    j.mediaKind = jo.optString("mediaKind", "REELS");
                    j.caption = jo.optString("caption");
                    j.status = jo.optString("status", "PENDING");
                    j.containerId = jo.optString("containerId");
                    j.publishedMediaId = jo.optString("publishedMediaId");
                    j.permalink = jo.optString("permalink");
                    j.errorMessage = jo.optString("errorMessage");
                    j.overlayPlanned = jo.optBoolean("overlayApplied");
                    j.updatedAtMs = jUpd;
                    jobs.add(0, j);
                    jobsMerged++;
                } else if (jUpd > ex.updatedAtMs && !"PUBLISHED".equals(ex.status)) {
                    ex.status = jo.optString("status", ex.status);
                    ex.publishedMediaId = jo.optString("publishedMediaId", ex.publishedMediaId);
                    ex.errorMessage = jo.optString("errorMessage", ex.errorMessage);
                    ex.updatedAtMs = jUpd;
                    jobsMerged++;
                }
            }
        }

        return "Synced: +" + added + " / ~" + updated + " / -" + removed + " accts, " + postsMerged + " posts, " + cmtsMerged + " cmts, " + jobsMerged + " jobs";
    }

    private static void applyDaily(Models.IgAccount a, JSONArray dm) {
        if (dm == null || dm.length() == 0) return;
        int n = Math.min(14, dm.length());
        for (int i = 0; i < n; i++) {
            JSONObject pt = dm.optJSONObject(i);
            if (pt == null) continue;
            a.dailyDates[i] = pt.optString("date");
            a.dailyViews[i] = pt.optLong("views");
        }
    }

    public static String syncOverLan(String baseUrl, String syncCode, String encryptedOut) throws Exception {
        String cleanBase = baseUrl.trim();
        while (cleanBase.endsWith("/")) cleanBase = cleanBase.substring(0, cleanBase.length() - 1);
        byte[] body = encryptedOut.getBytes(StandardCharsets.UTF_8);
        String tsStr = String.valueOf(System.currentTimeMillis() / 1000L);
        String authHex = SyncCrypto.computeHmacHex(syncCode, tsStr, body);

        HttpURLConnection conn = (HttpURLConnection) new URL(cleanBase + "/api/sync").openConnection();
        conn.setRequestMethod("POST");
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(25000);
        conn.setDoOutput(true);
        conn.setRequestProperty("Content-Type", "application/json; charset=utf-8");
        conn.setRequestProperty("X-InstaFleet-Timestamp", tsStr);
        conn.setRequestProperty("X-InstaFleet-Auth", authHex);
        try {
            try (OutputStream os = conn.getOutputStream()) {
                os.write(body);
            }
            int code = conn.getResponseCode();
            InputStream is = (code >= 200 && code < 300) ? conn.getInputStream() : conn.getErrorStream();
            StringBuilder sb = new StringBuilder();
            if (is != null) {
                try (BufferedReader br = new BufferedReader(new InputStreamReader(is, StandardCharsets.UTF_8))) {
                    String line;
                    while ((line = br.readLine()) != null) sb.append(line);
                }
            }
            if (code < 200 || code >= 300) {
                throw new IllegalStateException("Sync server HTTP " + code + ": " + sb);
            }
            return sb.toString();
        } finally {
            conn.disconnect();
        }
    }
}
