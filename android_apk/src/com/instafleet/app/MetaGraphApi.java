package com.instafleet.app;

import org.json.JSONArray;
import org.json.JSONObject;
import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Full official Meta Instagram Graph API client matching Windows InstaFleet:
 * profile/quota sync, recent media + insights (views, reach, likes, comments, shares, saves),
 * publish containers + polling, and comment moderation (fetch, reply, hide/unhide, delete).
 */
public final class MetaGraphApi {

    private MetaGraphApi() {}

    private static String host(String authProvider) {
        return "IG_LOGIN".equals(authProvider) ? "https://graph.instagram.com" : "https://graph.facebook.com";
    }

    private static String version(String configured) {
        if (configured == null || configured.trim().isEmpty()) return "v27.0";
        String v = configured.trim();
        return v.startsWith("v") ? v : "v" + v;
    }

    private static String enc(String v) throws Exception {
        return URLEncoder.encode(v == null ? "" : v, "UTF-8");
    }

    public static String testConnection(Models.IgAccount acc, String token, String apiVersion) throws Exception {
        String fields = "IG_LOGIN".equals(acc.authProvider)
                ? "user_id,username,followers_count"
                : "id,username,followers_count";
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId)
                + "?fields=" + fields + "&access_token=" + enc(token);
        JSONObject obj = request("GET", url, null, token);
        return "Connected as @" + obj.optString("username") + " (" + obj.optLong("followers_count") + " followers)";
    }

    public static int[] checkQuota(Models.IgAccount acc, String token, String apiVersion) throws Exception {
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId)
                + "/content_publishing_limit?fields=quota_usage,config&access_token=" + enc(token);
        JSONObject obj = request("GET", url, null, token);
        JSONArray data = obj.optJSONArray("data");
        if (data != null && data.length() > 0) {
            JSONObject first = data.getJSONObject(0);
            int used = first.optInt("quota_usage", 0);
            JSONObject cfg = first.optJSONObject("config");
            int total = (cfg != null && cfg.optInt("quota_total", 100) > 0) ? cfg.optInt("quota_total", 100) : 100;
            return new int[]{used, total};
        }
        return new int[]{0, 100};
    }

    public static final class SyncResult {
        public final List<Models.MediaPost> posts = new ArrayList<>();
        public final List<Models.CommentItem> comments = new ArrayList<>();
    }

    public static SyncResult syncAccountFull(Models.IgAccount acc, String token, String apiVersion) throws Exception {
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId)
                + "?fields=username,name,biography,followers_count&access_token=" + enc(token);
        JSONObject obj = request("GET", url, null, token);
        String u = obj.optString("username");
        if (!u.isEmpty()) acc.username = u;
        String n = obj.optString("name");
        if (!n.isEmpty()) acc.displayName = n;
        acc.biography = obj.optString("biography");
        acc.followers = obj.optLong("followers_count", acc.followers);

        int[] q = checkQuota(acc, token, apiVersion);
        acc.quotaUsed = q[0];
        acc.quotaTotal = q[1];

        SyncResult res = new SyncResult();
        String mediaUrl = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId)
                + "/media?fields=id,caption,media_product_type,permalink,timestamp,like_count,comments_count&limit=10&access_token=" + enc(token);
        JSONObject mObj = request("GET", mediaUrl, null, token);
        JSONArray data = mObj.optJSONArray("data");
        long sumViews = 0, sumReach = 0, sumLikes = 0, sumCmts = 0, sumShares = 0, sumSaves = 0;
        if (data != null) {
            for (int i = 0; i < data.length(); i++) {
                JSONObject item = data.getJSONObject(i);
                Models.MediaPost p = new Models.MediaPost();
                p.accountId = acc.id;
                p.accountIgUserId = acc.igUserId;
                p.accountUsername = acc.username;
                p.accountGroup = acc.group;
                p.igMediaId = item.optString("id");
                p.caption = item.optString("caption");
                p.mediaProductType = item.optString("media_product_type", "REELS");
                p.permalink = item.optString("permalink");
                p.likes = item.optLong("like_count");
                p.commentsCount = item.optLong("comments_count");
                p.timestampMs = System.currentTimeMillis();

                try {
                    String insUrl = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(p.igMediaId)
                            + "/insights?metric=views,reach,saved,shares&access_token=" + enc(token);
                    JSONObject ins = request("GET", insUrl, null, token);
                    JSONArray insArr = ins.optJSONArray("data");
                    if (insArr != null) {
                        for (int k = 0; k < insArr.length(); k++) {
                            JSONObject metric = insArr.getJSONObject(k);
                            String name = metric.optString("name");
                            JSONArray vals = metric.optJSONArray("values");
                            if (vals == null || vals.length() == 0) continue;
                            long v = vals.getJSONObject(0).optLong("value");
                            if ("views".equals(name)) p.views = v;
                            else if ("reach".equals(name)) p.reach = v;
                            else if ("saved".equals(name)) p.saves = v;
                            else if ("shares".equals(name)) p.shares = v;
                        }
                    }
                } catch (Exception ignored) {}

                long inter = p.likes + p.commentsCount + p.shares + p.saves;
                p.engagementRate = p.reach > 0 ? ((double) inter / p.reach) * 100.0 : 0.0;
                sumViews += p.views; sumReach += p.reach; sumLikes += p.likes;
                sumCmts += p.commentsCount; sumShares += p.shares; sumSaves += p.saves;
                res.posts.add(p);

                if (p.commentsCount > 0 && res.comments.size() < 60) {
                    try {
                        res.comments.addAll(fetchComments(acc, token, apiVersion, p.igMediaId));
                    } catch (Exception ignored) {}
                }
            }
        }
        if (!res.posts.isEmpty()) {
            acc.totalViews = sumViews;
            acc.totalReach = sumReach;
            acc.totalLikes = sumLikes;
            acc.totalComments = sumCmts;
            acc.totalShares = sumShares;
            acc.totalSaves = sumSaves;
        }
        acc.health = (acc.quotaTotal > 0 && acc.quotaUsed >= acc.quotaTotal * 0.9) ? "RateLimited" : "Healthy";
        acc.lastError = "";
        acc.updatedAtMs = System.currentTimeMillis();
        return res;
    }

    public static List<Models.CommentItem> fetchComments(Models.IgAccount acc, String token, String apiVersion, String igMediaId) throws Exception {
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(igMediaId)
                + "/comments?fields=id,text,username,timestamp,hidden,like_count&limit=25&access_token=" + enc(token);
        JSONObject obj = request("GET", url, null, token);
        List<Models.CommentItem> list = new ArrayList<>();
        JSONArray data = obj.optJSONArray("data");
        if (data != null) {
            for (int i = 0; i < data.length(); i++) {
                JSONObject it = data.getJSONObject(i);
                Models.CommentItem c = new Models.CommentItem();
                c.accountId = acc.id;
                c.accountIgUserId = acc.igUserId;
                c.accountUsername = acc.username;
                c.igCommentId = it.optString("id");
                c.igMediaId = igMediaId;
                c.authorUsername = it.optString("username");
                c.text = it.optString("text");
                c.isHidden = it.optBoolean("hidden");
                c.likeCount = it.optInt("like_count");
                c.timestampMs = System.currentTimeMillis();
                list.add(c);
            }
        }
        return list;
    }

    public static void replyComment(Models.IgAccount acc, String token, String apiVersion, String commentId, String message) throws Exception {
        Map<String, String> form = new LinkedHashMap<>();
        form.put("message", message);
        form.put("access_token", token);
        request("POST", host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(commentId) + "/replies", form, token);
    }

    public static void setCommentHidden(Models.IgAccount acc, String token, String apiVersion, String commentId, boolean hide) throws Exception {
        Map<String, String> form = new LinkedHashMap<>();
        form.put("hide", hide ? "true" : "false");
        form.put("access_token", token);
        request("POST", host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(commentId), form, token);
    }

    public static void deleteComment(Models.IgAccount acc, String token, String apiVersion, String commentId) throws Exception {
        request("DELETE", host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(commentId) + "?access_token=" + enc(token), null, token);
    }

    public static String createContainer(Models.IgAccount acc, String token, String apiVersion,
                                         String mediaKind, String publicHttpsUrl, String caption) throws Exception {
        Map<String, String> form = new LinkedHashMap<>();
        form.put("access_token", token);
        if ("IMAGE".equals(mediaKind)) {
            form.put("image_url", publicHttpsUrl);
        } else if ("STORY".equals(mediaKind)) {
            form.put("media_type", "STORIES");
            form.put("video_url", publicHttpsUrl);
        } else {
            form.put("media_type", "REELS");
            form.put("video_url", publicHttpsUrl);
            form.put("share_to_feed", "true");
        }
        if (!"STORY".equals(mediaKind) && caption != null && !caption.isEmpty()) {
            form.put("caption", caption);
        }
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId) + "/media";
        JSONObject obj = request("POST", url, form, token);
        String id = obj.optString("id");
        if (id.isEmpty()) throw new IllegalStateException("Meta API did not return a container ID.");
        return id;
    }

    public static String getContainerStatus(Models.IgAccount acc, String token, String apiVersion, String containerId) throws Exception {
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(containerId)
                + "?fields=status_code&access_token=" + enc(token);
        return request("GET", url, null, token).optString("status_code");
    }

    public static String publishContainer(Models.IgAccount acc, String token, String apiVersion, String containerId) throws Exception {
        Map<String, String> form = new LinkedHashMap<>();
        form.put("creation_id", containerId);
        form.put("access_token", token);
        String url = host(acc.authProvider) + "/" + version(apiVersion) + "/" + enc(acc.igUserId) + "/media_publish";
        return request("POST", url, form, token).optString("id");
    }

    private static JSONObject request(String method, String urlStr, Map<String, String> form, String secret) throws Exception {
        HttpURLConnection conn = (HttpURLConnection) new URL(urlStr).openConnection();
        conn.setRequestMethod(method);
        conn.setConnectTimeout(20000);
        conn.setReadTimeout(30000);
        conn.setRequestProperty("Accept", "application/json");
        try {
            if (form != null && "POST".equals(method)) {
                conn.setDoOutput(true);
                conn.setRequestProperty("Content-Type", "application/x-www-form-urlencoded");
                StringBuilder sb = new StringBuilder();
                boolean first = true;
                for (Map.Entry<String, String> e : form.entrySet()) {
                    if (!first) sb.append('&');
                    first = false;
                    sb.append(enc(e.getKey())).append('=').append(enc(e.getValue()));
                }
                try (OutputStream os = conn.getOutputStream()) {
                    os.write(sb.toString().getBytes(StandardCharsets.UTF_8));
                }
            }
            int code = conn.getResponseCode();
            InputStream is = (code >= 200 && code < 300) ? conn.getInputStream() : conn.getErrorStream();
            StringBuilder body = new StringBuilder();
            if (is != null) {
                try (BufferedReader br = new BufferedReader(new InputStreamReader(is, StandardCharsets.UTF_8))) {
                    String line;
                    while ((line = br.readLine()) != null) body.append(line);
                }
            }
            if (code < 200 || code >= 300) {
                String msg = "HTTP " + code;
                try {
                    JSONObject err = new JSONObject(body.toString()).optJSONObject("error");
                    if (err != null) msg = err.optString("message", msg);
                } catch (Exception ignored) {}
                throw new IllegalStateException(KeystoreVault.redact(msg, secret));
            }
            return body.length() == 0 ? new JSONObject() : new JSONObject(body.toString());
        } finally {
            conn.disconnect();
        }
    }
}
