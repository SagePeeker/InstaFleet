package com.instafleet.app;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;
import java.util.UUID;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public final class Models {

    public static final class IgAccount {
        public String id = UUID.randomUUID().toString();
        public String igUserId = "";
        public String username = "";
        public String displayName = "";
        public String group = "Brands";
        public String tags = "";
        public String authProvider = "FB_BUSINESS"; // FB_BUSINESS or IG_LOGIN
        public long tokenExpiresAtMs;
        public long followers;
        public long totalViews;
        public long totalReach;
        public long totalLikes;
        public long totalComments;
        public long totalShares;
        public long totalSaves;
        public int quotaUsed;
        public int quotaTotal = 100;
        public String health = "Unknown";
        public String biography = "";
        public String lastError = "";
        public long[] dailyViews = new long[14];
        public String[] dailyDates = new String[14];
        public boolean selected;
        public long updatedAtMs = System.currentTimeMillis();

        // Synced editable draft fields (bio, title, mentions, hashtags, polls, overlay)
        public String bioDraft = "";
        public String titleDraft = "";
        public String mentionsDraft = "";
        public String hashtagsDraft = "";
        public String pollQuestion = "";
        public String pollOptionA = "";
        public String pollOptionB = "";
        public long draftUpdatedAtMs = System.currentTimeMillis();

        public String overlayMode = "GLOBAL"; // GLOBAL, NONE, FRAMED_BORDER, FLOAT_OVER_VIDEO
        public String overlayHeading = "";
        public String overlayFollowCta = "Follow {handle}";
        public String overlayAccentHex = "#E1306C";
        public String overlayFrameBgHex = "#0D1117";

        public String handle() {
            return username.startsWith("@") ? username : "@" + username;
        }

        public double engagementRate() {
            if (totalReach <= 0) return 0.0;
            return ((double) (totalLikes + totalComments + totalShares + totalSaves) / (double) totalReach) * 100.0;
        }

        public JSONObject toJson() throws JSONException {
            JSONObject o = new JSONObject();
            o.put("id", id);
            o.put("igUserId", igUserId);
            o.put("username", username);
            o.put("displayName", displayName);
            o.put("group", group);
            o.put("tags", tags);
            o.put("authProvider", authProvider);
            o.put("tokenExpiresAtMs", tokenExpiresAtMs);
            o.put("followers", followers);
            o.put("totalViews", totalViews);
            o.put("totalReach", totalReach);
            o.put("totalLikes", totalLikes);
            o.put("totalComments", totalComments);
            o.put("totalShares", totalShares);
            o.put("totalSaves", totalSaves);
            o.put("quotaUsed", quotaUsed);
            o.put("quotaTotal", quotaTotal);
            o.put("health", health);
            o.put("biography", biography);
            o.put("lastError", lastError);
            o.put("selected", selected);
            o.put("updatedAtMs", updatedAtMs);
            o.put("bioDraft", bioDraft);
            o.put("titleDraft", titleDraft);
            o.put("mentionsDraft", mentionsDraft);
            o.put("hashtagsDraft", hashtagsDraft);
            o.put("pollQuestion", pollQuestion);
            o.put("pollOptionA", pollOptionA);
            o.put("pollOptionB", pollOptionB);
            o.put("draftUpdatedAtMs", draftUpdatedAtMs);
            o.put("overlayMode", overlayMode);
            o.put("overlayHeading", overlayHeading);
            o.put("overlayFollowCta", overlayFollowCta);
            o.put("overlayAccentHex", overlayAccentHex);
            o.put("overlayFrameBgHex", overlayFrameBgHex);
            JSONArray va = new JSONArray();
            JSONArray da = new JSONArray();
            for (int i = 0; i < 14; i++) {
                va.put(dailyViews[i]);
                da.put(dailyDates[i] == null ? "" : dailyDates[i]);
            }
            o.put("dailyViews", va);
            o.put("dailyDates", da);
            return o;
        }

        public static IgAccount fromJson(JSONObject o) {
            IgAccount a = new IgAccount();
            a.id = o.optString("id", a.id);
            a.igUserId = o.optString("igUserId");
            a.username = o.optString("username");
            a.displayName = o.optString("displayName");
            a.group = o.optString("group", "Brands");
            a.tags = o.optString("tags");
            a.authProvider = o.optString("authProvider", "FB_BUSINESS");
            a.tokenExpiresAtMs = o.optLong("tokenExpiresAtMs");
            a.followers = o.optLong("followers");
            a.totalViews = o.optLong("totalViews");
            a.totalReach = o.optLong("totalReach");
            a.totalLikes = o.optLong("totalLikes");
            a.totalComments = o.optLong("totalComments");
            a.totalShares = o.optLong("totalShares");
            a.totalSaves = o.optLong("totalSaves");
            a.quotaUsed = o.optInt("quotaUsed");
            a.quotaTotal = Math.max(1, o.optInt("quotaTotal", 100));
            a.health = o.optString("health", "Unknown");
            a.biography = o.optString("biography");
            a.lastError = o.optString("lastError");
            a.selected = o.optBoolean("selected");
            a.updatedAtMs = o.optLong("updatedAtMs", System.currentTimeMillis());
            a.bioDraft = o.optString("bioDraft");
            a.titleDraft = o.optString("titleDraft");
            a.mentionsDraft = o.optString("mentionsDraft");
            a.hashtagsDraft = o.optString("hashtagsDraft");
            a.pollQuestion = o.optString("pollQuestion");
            a.pollOptionA = o.optString("pollOptionA");
            a.pollOptionB = o.optString("pollOptionB");
            a.draftUpdatedAtMs = o.optLong("draftUpdatedAtMs", System.currentTimeMillis());
            a.overlayMode = o.optString("overlayMode", "GLOBAL");
            a.overlayHeading = o.optString("overlayHeading");
            a.overlayFollowCta = o.optString("overlayFollowCta", "Follow {handle}");
            a.overlayAccentHex = o.optString("overlayAccentHex", "#E1306C");
            a.overlayFrameBgHex = o.optString("overlayFrameBgHex", "#0D1117");
            JSONArray va = o.optJSONArray("dailyViews");
            JSONArray da = o.optJSONArray("dailyDates");
            if (va != null) for (int i = 0; i < Math.min(14, va.length()); i++) a.dailyViews[i] = va.optLong(i);
            if (da != null) for (int i = 0; i < Math.min(14, da.length()); i++) a.dailyDates[i] = da.optString(i);
            return a;
        }
    }

    public static final class MediaPost {
        public String accountId = "";
        public String accountIgUserId = "";
        public String accountUsername = "";
        public String accountGroup = "";
        public String igMediaId = "";
        public String caption = "";
        public String mediaProductType = "REELS";
        public String permalink = "";
        public long timestampMs;
        public long views;
        public long reach;
        public long likes;
        public long commentsCount;
        public long shares;
        public long saves;
        public double engagementRate;

        public JSONObject toJson() throws JSONException {
            JSONObject o = new JSONObject();
            o.put("accountId", accountId);
            o.put("accountIgUserId", accountIgUserId);
            o.put("accountUsername", accountUsername);
            o.put("accountGroup", accountGroup);
            o.put("igMediaId", igMediaId);
            o.put("caption", caption);
            o.put("mediaProductType", mediaProductType);
            o.put("permalink", permalink);
            o.put("timestampMs", timestampMs);
            o.put("views", views);
            o.put("reach", reach);
            o.put("likes", likes);
            o.put("commentsCount", commentsCount);
            o.put("shares", shares);
            o.put("saves", saves);
            o.put("engagementRate", engagementRate);
            return o;
        }

        public static MediaPost fromJson(JSONObject o) {
            MediaPost p = new MediaPost();
            p.accountId = o.optString("accountId");
            p.accountIgUserId = o.optString("accountIgUserId");
            p.accountUsername = o.optString("accountUsername");
            p.accountGroup = o.optString("accountGroup");
            p.igMediaId = o.optString("igMediaId");
            p.caption = o.optString("caption");
            p.mediaProductType = o.optString("mediaProductType", "REELS");
            p.permalink = o.optString("permalink");
            p.timestampMs = o.optLong("timestampMs");
            p.views = o.optLong("views");
            p.reach = o.optLong("reach");
            p.likes = o.optLong("likes");
            p.commentsCount = o.optLong("commentsCount");
            p.shares = o.optLong("shares");
            p.saves = o.optLong("saves");
            p.engagementRate = o.optDouble("engagementRate");
            return p;
        }
    }

    public static final class CommentItem {
        public String accountId = "";
        public String accountIgUserId = "";
        public String accountUsername = "";
        public String igCommentId = "";
        public String igMediaId = "";
        public String authorUsername = "";
        public String text = "";
        public long timestampMs;
        public boolean isHidden;
        public boolean isDeleted;
        public int likeCount;
        public boolean hasOwnerReply;
        public String lastActionStatus = "";

        public JSONObject toJson() throws JSONException {
            JSONObject o = new JSONObject();
            o.put("accountId", accountId);
            o.put("accountIgUserId", accountIgUserId);
            o.put("accountUsername", accountUsername);
            o.put("igCommentId", igCommentId);
            o.put("igMediaId", igMediaId);
            o.put("authorUsername", authorUsername);
            o.put("text", text);
            o.put("timestampMs", timestampMs);
            o.put("isHidden", isHidden);
            o.put("isDeleted", isDeleted);
            o.put("likeCount", likeCount);
            o.put("hasOwnerReply", hasOwnerReply);
            o.put("lastActionStatus", lastActionStatus);
            return o;
        }

        public static CommentItem fromJson(JSONObject o) {
            CommentItem c = new CommentItem();
            c.accountId = o.optString("accountId");
            c.accountIgUserId = o.optString("accountIgUserId");
            c.accountUsername = o.optString("accountUsername");
            c.igCommentId = o.optString("igCommentId");
            c.igMediaId = o.optString("igMediaId");
            c.authorUsername = o.optString("authorUsername");
            c.text = o.optString("text");
            c.timestampMs = o.optLong("timestampMs");
            c.isHidden = o.optBoolean("isHidden");
            c.isDeleted = o.optBoolean("isDeleted");
            c.likeCount = o.optInt("likeCount");
            c.hasOwnerReply = o.optBoolean("hasOwnerReply");
            c.lastActionStatus = o.optString("lastActionStatus");
            return c;
        }
    }

    public static final class PublishJob {
        public String id = UUID.randomUUID().toString();
        public String campaignId = UUID.randomUUID().toString();
        public String campaignName = "Mobile Campaign";
        public String accountId = "";
        public String accountIgUserId = "";
        public String accountUsername = "";
        public String mediaKind = "REELS";
        public String caption = "";
        public String status = "PENDING";
        public String containerId = "";
        public String publishedMediaId = "";
        public String permalink = "";
        public String errorMessage = "";
        public boolean overlayPlanned;
        public long updatedAtMs = System.currentTimeMillis();

        public JSONObject toJson() throws JSONException {
            JSONObject o = new JSONObject();
            o.put("id", id);
            o.put("campaignId", campaignId);
            o.put("campaignName", campaignName);
            o.put("accountId", accountId);
            o.put("accountIgUserId", accountIgUserId);
            o.put("accountUsername", accountUsername);
            o.put("mediaKind", mediaKind);
            o.put("caption", caption);
            o.put("status", status);
            o.put("containerId", containerId);
            o.put("publishedMediaId", publishedMediaId);
            o.put("permalink", permalink);
            o.put("errorMessage", errorMessage);
            o.put("overlayPlanned", overlayPlanned);
            o.put("updatedAtMs", updatedAtMs);
            return o;
        }

        public static PublishJob fromJson(JSONObject o) {
            PublishJob j = new PublishJob();
            j.id = o.optString("id", j.id);
            j.campaignId = o.optString("campaignId", j.campaignId);
            j.campaignName = o.optString("campaignName", "Mobile Campaign");
            j.accountId = o.optString("accountId");
            j.accountIgUserId = o.optString("accountIgUserId");
            j.accountUsername = o.optString("accountUsername");
            j.mediaKind = o.optString("mediaKind", "REELS");
            j.caption = o.optString("caption");
            j.status = o.optString("status", "PENDING");
            j.containerId = o.optString("containerId");
            j.publishedMediaId = o.optString("publishedMediaId");
            j.permalink = o.optString("permalink");
            j.errorMessage = o.optString("errorMessage");
            j.overlayPlanned = o.optBoolean("overlayPlanned");
            j.updatedAtMs = o.optLong("updatedAtMs", System.currentTimeMillis());
            return j;
        }
    }

    public static final class AppSettings {
        public String graphApiVersion = "v27.0";
        public int defaultStaggerSeconds = 15;
        public boolean respectDailyQuota = true;
        public boolean dryRunByDefault = false;
        public String syncServerUrl = "http://192.168.1.10:47821";
        public boolean syncIncludeTokens = true;
        public long lastSyncedWithPcMs;
        public String instagramAppId = "";
        public String metaAppId = "";
        public String unifiedLoginConfigId = "";
        public String oauthRedirectUri = "https://localhost/instafleet-callback";

        public JSONObject toJson() throws JSONException {
            JSONObject o = new JSONObject();
            o.put("graphApiVersion", graphApiVersion);
            o.put("defaultStaggerSeconds", defaultStaggerSeconds);
            o.put("respectDailyQuota", respectDailyQuota);
            o.put("dryRunByDefault", dryRunByDefault);
            o.put("syncServerUrl", syncServerUrl);
            o.put("syncIncludeTokens", syncIncludeTokens);
            o.put("lastSyncedWithPcMs", lastSyncedWithPcMs);
            o.put("instagramAppId", instagramAppId);
            o.put("metaAppId", metaAppId);
            o.put("unifiedLoginConfigId", unifiedLoginConfigId);
            o.put("oauthRedirectUri", oauthRedirectUri);
            return o;
        }

        public static AppSettings fromJson(JSONObject o) {
            AppSettings s = new AppSettings();
            if (o == null) return s;
            s.graphApiVersion = o.optString("graphApiVersion", "v27.0");
            s.defaultStaggerSeconds = Math.max(0, o.optInt("defaultStaggerSeconds", 15));
            s.respectDailyQuota = o.optBoolean("respectDailyQuota", true);
            s.dryRunByDefault = o.optBoolean("dryRunByDefault", false);
            s.syncServerUrl = o.optString("syncServerUrl", "http://192.168.1.10:47821");
            s.syncIncludeTokens = o.optBoolean("syncIncludeTokens", true);
            s.lastSyncedWithPcMs = o.optLong("lastSyncedWithPcMs");
            s.instagramAppId = o.optString("instagramAppId");
            s.metaAppId = o.optString("metaAppId");
            s.unifiedLoginConfigId = o.optString("unifiedLoginConfigId");
            s.oauthRedirectUri = o.optString("oauthRedirectUri", "https://localhost/instafleet-callback");
            return s;
        }
    }

    private static final Pattern CHOICE_PATTERN = Pattern.compile("\\{choice:([^{}]+)\\}", Pattern.CASE_INSENSITIVE);

    public static String renderTokens(String template, IgAccount acc, int index) {
        if (template == null) return "";
        Matcher m = CHOICE_PATTERN.matcher(template);
        StringBuffer sb = new StringBuffer();
        while (m.find()) {
            String[] opts = m.group(1).split("\\|");
            String pick = "";
            if (opts.length > 0) {
                int idx = Math.abs((acc.id.hashCode() ^ index)) % opts.length;
                pick = opts[idx].trim();
            }
            m.appendReplacement(sb, Matcher.quoteReplacement(pick));
        }
        m.appendTail(sb);
        String name = (acc.displayName == null || acc.displayName.isEmpty()) ? acc.username : acc.displayName;
        return sb.toString()
            .replace("{username}", acc.username)
            .replace("{handle}", acc.handle())
            .replace("{name}", name)
            .replace("{group}", acc.group)
            .trim();
    }

    public static String formatCompact(long value) {
        if (value >= 1_000_000_000L) return String.format(java.util.Locale.US, "%.1fB", value / 1_000_000_000.0);
        if (value >= 1_000_000L) return String.format(java.util.Locale.US, "%.1fM", value / 1_000_000.0);
        if (value >= 1_000L) return String.format(java.util.Locale.US, "%.1fK", value / 1_000.0);
        return String.valueOf(value);
    }
}
