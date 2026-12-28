package com.instafleet.app;

import android.app.Activity;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Date;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Random;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

public final class MainActivity extends Activity {

    private static final int TAB_DASHBOARD = 0;
    private static final int TAB_POST = 1;
    private static final int TAB_EDIT = 2;
    private static final int TAB_SETTINGS = 3;

    private static final int REQ_PICK_MEDIA = 401;
    private static final int REQ_EXPORT_SYNC = 402;
    private static final int REQ_IMPORT_SYNC = 403;

    private final ExecutorService executor = Executors.newSingleThreadExecutor();
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private KeystoreVault vault;

    private Models.AppSettings settings = new Models.AppSettings();
    private List<Models.IgAccount> accounts = new ArrayList<>();
    private List<String> deletedIgUserIds = new ArrayList<>();
    private List<Models.MediaPost> mediaPosts = new ArrayList<>();
    private List<Models.CommentItem> comments = new ArrayList<>();
    private List<Models.PublishJob> jobs = new ArrayList<>();

    private int activeTab = TAB_DASHBOARD;
    private boolean isWorking;
    private String pickedMediaLabel = "No local media picked";

    // Sync code kept only in memory / encrypted Keystore if entered
    private String syncCodeInput = "";
    private String lastSyncStatus = "Not synced yet.";

    // Post tab draft state
    private String postMediaKind = "REELS";
    private String postPublicUrl = "";
    private String postTitle = "";
    private String postCaption = "{choice:Fresh drop on|Watch this on} {name}!";
    private String postMentions = "";
    private String postHashtags = "#reels #update";
    private String postPoll = "";
    private String postOverlayMode = "GLOBAL";
    private String postOverlayHeading = "WATCH TILL END";
    private String postOverlayFollow = "Follow {handle}";
    private String postStagger = "15";
    private boolean postPreFlightOnly;
    private boolean postVariationsEnabled;
    private String postCaptionVariants = "";
    private boolean postShuffleHashtags;
    private String postStaggerMax = "0";

    // Edit tab draft state
    private String editBio = "";
    private String editTitle = "";
    private String editMentions = "";
    private String editHashtags = "";
    private String editPollQ = "";
    private String editPollA = "";
    private String editPollB = "";
    private String editOverlayMode = "GLOBAL";
    private String editOverlayHeading = "";
    private String editOverlayFollow = "";
    private boolean editOnlyNonBlank = true;
    private String bulkReplyText = "Thanks for commenting, {author}!";

    private String linkProvider = "FB_BUSINESS";
    private String bulkDefaultGroup = "Brands";
    private String bulkTokensInput = "";
    private String bulkImportStatus = "";

    private ScrollView contentScroll;
    private LinearLayout contentContainer;
    private TextView topBadge;
    private final TextView[] navLabels = new TextView[4];
    private final View[] navBars = new View[4];

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        vault = new KeystoreVault(this);
        loadState();
        postStagger = String.valueOf(settings.defaultStaggerSeconds);
        postPreFlightOnly = settings.dryRunByDefault;
        try {
            String savedCode = vault.getToken("__sync_code");
            if (!savedCode.isEmpty()) syncCodeInput = savedCode;
        } catch (Exception ignored) {}
        if (settings.lastSyncedWithPcMs > 0) {
            lastSyncStatus = "Last sync: " + formatTime(settings.lastSyncedWithPcMs);
        }

        setContentView(buildRootLayout());
        renderActiveTab();
    }

    @Override
    protected void onDestroy() {
        executor.shutdownNow();
        super.onDestroy();
    }

    private View buildRootLayout() {
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(UiHelpers.BG_CANVAS);

        LinearLayout topBar = UiHelpers.row(this);
        topBar.setBackgroundColor(UiHelpers.BG_NAV);
        topBar.setPadding(UiHelpers.dp(this, 16), UiHelpers.dp(this, 12), UiHelpers.dp(this, 16), UiHelpers.dp(this, 10));

        TextView logo = new TextView(this);
        logo.setText("IF");
        logo.setTextColor(Color.WHITE);
        logo.setTextSize(13);
        logo.setTypeface(Typeface.DEFAULT_BOLD);
        logo.setGravity(Gravity.CENTER);
        GradientDrawable lgBg = new GradientDrawable(
                GradientDrawable.Orientation.TL_BR,
                new int[]{UiHelpers.VIOLET, UiHelpers.PINK, UiHelpers.ORANGE});
        lgBg.setCornerRadius(UiHelpers.dp(this, 8));
        logo.setBackground(lgBg);
        topBar.addView(logo, new LinearLayout.LayoutParams(UiHelpers.dp(this, 32), UiHelpers.dp(this, 32)));
        topBar.addView(UiHelpers.hSpacer(this, 10));

        LinearLayout titleCol = new LinearLayout(this);
        titleCol.setOrientation(LinearLayout.VERTICAL);
        TextView appTitle = new TextView(this);
        appTitle.setText("InstaFleet");
        appTitle.setTextSize(16);
        appTitle.setTypeface(Typeface.DEFAULT_BOLD);
        appTitle.setTextColor(UiHelpers.TEXT_PRIMARY);
        titleCol.addView(appTitle);
        titleCol.addView(UiHelpers.muted(this, "Official Graph API " + settings.graphApiVersion, 10.5f));
        topBar.addView(titleCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        topBadge = UiHelpers.pill(this, "NO ACCOUNTS", UiHelpers.TEXT_MUTED);
        topBar.addView(topBadge);
        root.addView(topBar);

        contentScroll = new ScrollView(this);
        contentScroll.setFillViewport(true);
        contentContainer = new LinearLayout(this);
        contentContainer.setOrientation(LinearLayout.VERTICAL);
        int pad = UiHelpers.dp(this, 14);
        contentContainer.setPadding(pad, pad, pad, UiHelpers.dp(this, 22));
        contentScroll.addView(contentContainer);
        root.addView(contentScroll, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f));

        View divider = new View(this);
        divider.setBackgroundColor(UiHelpers.BORDER);
        root.addView(divider, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, UiHelpers.dp(this, 1)));

        LinearLayout nav = UiHelpers.row(this);
        nav.setBackgroundColor(UiHelpers.BG_NAV);
        nav.setPadding(UiHelpers.dp(this, 4), UiHelpers.dp(this, 6), UiHelpers.dp(this, 4), UiHelpers.dp(this, 8));
        String[] titles = {"Dashboard", "Post", "Edit", "Settings"};
        String[] icons = {"◈", "⊕", "✎", "⚙"};
        for (int i = 0; i < 4; i++) {
            final int tabIdx = i;
            LinearLayout item = new LinearLayout(this);
            item.setOrientation(LinearLayout.VERTICAL);
            item.setGravity(Gravity.CENTER);
            item.setPadding(0, UiHelpers.dp(this, 4), 0, UiHelpers.dp(this, 4));

            View bar = new View(this);
            bar.setBackgroundColor(UiHelpers.PINK);
            LinearLayout.LayoutParams barLp = new LinearLayout.LayoutParams(UiHelpers.dp(this, 28), UiHelpers.dp(this, 3));
            barLp.bottomMargin = UiHelpers.dp(this, 4);
            item.addView(bar, barLp);
            navBars[i] = bar;

            TextView tv = new TextView(this);
            tv.setText(icons[i] + "\n" + titles[i]);
            tv.setGravity(Gravity.CENTER);
            tv.setTextSize(11.5f);
            tv.setTypeface(Typeface.DEFAULT_BOLD);
            item.addView(tv);
            navLabels[i] = tv;

            item.setOnClickListener(v -> { activeTab = tabIdx; renderActiveTab(); });
            nav.addView(item, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        }
        root.addView(nav);
        return root;
    }

    private void updateHeaderBadge() {
        if (accounts.isEmpty()) {
            topBadge.setText("NO ACCOUNTS");
            topBadge.setTextColor(UiHelpers.TEXT_MUTED);
        } else {
            topBadge.setText("LIVE (" + accounts.size() + ")");
            topBadge.setTextColor(UiHelpers.GREEN);
        }
    }

    private void renderActiveTab() {
        updateHeaderBadge();
        for (int i = 0; i < 4; i++) {
            boolean sel = (i == activeTab);
            navLabels[i].setTextColor(sel ? UiHelpers.PINK : UiHelpers.TEXT_MUTED);
            navBars[i].setVisibility(sel ? View.VISIBLE : View.INVISIBLE);
        }
        contentContainer.removeAllViews();
        switch (activeTab) {
            case TAB_DASHBOARD: renderDashboard(); break;
            case TAB_POST: renderPostTab(); break;
            case TAB_EDIT: renderEditTab(); break;
            case TAB_SETTINGS: renderSettingsTab(); break;
        }
    }

    // ==================== TAB 1: DASHBOARD ====================
    private void renderDashboard() {
        long views = 0, reach = 0, followers = 0, eng = 0;
        int healthy = 0, attention = 0, quotaUsed = 0, quotaTotal = 0;
        long[] daily = new long[14];
        for (Models.IgAccount a : accounts) {
            views += a.totalViews;
            reach += a.totalReach;
            followers += a.followers;
            eng += (a.totalLikes + a.totalComments + a.totalShares + a.totalSaves);
            quotaUsed += a.quotaUsed;
            quotaTotal += a.quotaTotal;
            if ("Healthy".equals(a.health)) healthy++; else attention++;
            for (int d = 0; d < 14; d++) daily[d] += a.dailyViews[d];
        }
        double engPct = reach > 0 ? ((double) eng / (double) reach) * 100.0 : 0.0;
        int pubJobs = 0, failJobs = 0;
        for (Models.PublishJob j : jobs) {
            if ("PUBLISHED".equals(j.status)) pubJobs++;
            else if ("FAILED".equals(j.status)) failJobs++;
        }

        LinearLayout hdr = UiHelpers.row(this);
        LinearLayout hLeft = new LinearLayout(this);
        hLeft.setOrientation(LinearLayout.VERTICAL);
        hLeft.addView(UiHelpers.heading(this, "Dashboard"));
        hLeft.addView(UiHelpers.muted(this, accounts.size() + " live profiles • " + healthy + " healthy • " + attention + " attention", 12));
        hdr.addView(hLeft, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        Button syncBtn = UiHelpers.primaryButton(this, isWorking ? "Syncing..." : "Sync IG");
        syncBtn.setEnabled(!isWorking && !accounts.isEmpty());
        syncBtn.setOnClickListener(v -> runSyncAllIg());
        hdr.addView(syncBtn);
        contentContainer.addView(hdr);
        contentContainer.addView(UiHelpers.spacer(this, 10));

        if (accounts.isEmpty()) {
            LinearLayout empty = UiHelpers.card(this);
            empty.addView(UiHelpers.section(this, "No Instagram Accounts Connected Yet"));
            empty.addView(UiHelpers.muted(this, "Go to the Settings tab to:\n• Link an authorized Business/Creator account directly, OR\n• Sync all accounts, tokens, posts & drafts from Windows InstaFleet over Wi-Fi or .ifsync file.", 12));
            empty.addView(UiHelpers.spacer(this, 10));
            Button goSettings = UiHelpers.primaryButton(this, "Open Settings & Sync");
            goSettings.setOnClickListener(v -> { activeTab = TAB_SETTINGS; renderActiveTab(); });
            empty.addView(goSettings);
            contentContainer.addView(empty);
            return;
        }

        contentContainer.addView(kpiRow(
                "TOTAL VIEWS", Models.formatCompact(views), "Reach " + Models.formatCompact(reach), UiHelpers.PINK,
                "FOLLOWERS", Models.formatCompact(followers), String.format(Locale.US, "Avg eng %.1f%%", engPct), UiHelpers.TEAL));
        contentContainer.addView(kpiRow(
                "PUBLISHED", String.valueOf(pubJobs), failJobs + " failed jobs", UiHelpers.GREEN,
                "24H QUOTA", String.valueOf(quotaUsed), "of " + quotaTotal + " slots", UiHelpers.BLUE));

        LinearLayout chartCard = UiHelpers.card(this);
        chartCard.addView(UiHelpers.section(this, "14-Day Combined Views Growth"));
        GrowthBarChartView chart = new GrowthBarChartView(this);
        chart.setValues(daily);
        chartCard.addView(chart, new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, UiHelpers.dp(this, 145)));
        contentContainer.addView(chartCard);

        List<Models.IgAccount> alerts = new ArrayList<>();
        for (Models.IgAccount a : accounts) if (!"Healthy".equals(a.health)) alerts.add(a);
        if (!alerts.isEmpty()) {
            contentContainer.addView(UiHelpers.section(this, "Attention Needed (" + alerts.size() + ")"));
            for (int i = 0; i < Math.min(5, alerts.size()); i++) {
                Models.IgAccount a = alerts.get(i);
                LinearLayout c = UiHelpers.card(this);
                LinearLayout r = UiHelpers.row(this);
                LinearLayout col = new LinearLayout(this);
                col.setOrientation(LinearLayout.VERTICAL);
                TextView h = new TextView(this);
                h.setText(a.handle());
                h.setTextColor(UiHelpers.TEXT_PRIMARY);
                h.setTypeface(Typeface.DEFAULT_BOLD);
                h.setTextSize(13);
                col.addView(h);
                col.addView(UiHelpers.muted(this, a.lastError.isEmpty() ? (a.health + " • Quota " + a.quotaUsed + "/" + a.quotaTotal) : a.lastError, 11));
                r.addView(col, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
                r.addView(UiHelpers.pill(this, a.health, "RateLimited".equals(a.health) ? UiHelpers.AMBER : UiHelpers.RED));
                c.addView(r);
                contentContainer.addView(c);
            }
        }

        List<Models.IgAccount> sorted = new ArrayList<>(accounts);
        Collections.sort(sorted, (x, y) -> Long.compare(y.totalViews, x.totalViews));
        contentContainer.addView(UiHelpers.section(this, "Top Accounts by Views"));
        for (int i = 0; i < Math.min(10, sorted.size()); i++) {
            Models.IgAccount a = sorted.get(i);
            LinearLayout c = UiHelpers.card(this);
            LinearLayout r = UiHelpers.row(this);
            LinearLayout col = new LinearLayout(this);
            col.setOrientation(LinearLayout.VERTICAL);
            TextView h = new TextView(this);
            h.setText((i + 1) + ". " + a.handle() + " (" + a.group + ")");
            h.setTextColor(UiHelpers.TEXT_PRIMARY);
            h.setTypeface(Typeface.DEFAULT_BOLD);
            h.setTextSize(13);
            col.addView(h);
            col.addView(UiHelpers.muted(this, Models.formatCompact(a.followers) + " followers • " + String.format(Locale.US, "%.1f%%", a.engagementRate()) + " eng. • Quota " + a.quotaUsed + "/" + a.quotaTotal, 11));
            r.addView(col, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
            TextView vTxt = new TextView(this);
            vTxt.setText(Models.formatCompact(a.totalViews) + "\nviews");
            vTxt.setGravity(Gravity.END);
            vTxt.setTextColor(UiHelpers.PINK);
            vTxt.setTypeface(Typeface.DEFAULT_BOLD);
            vTxt.setTextSize(13);
            r.addView(vTxt);
            c.addView(r);
            contentContainer.addView(c);
        }

        if (!mediaPosts.isEmpty()) {
            contentContainer.addView(UiHelpers.section(this, "Recent Posts (" + mediaPosts.size() + ")"));
            for (int i = 0; i < Math.min(8, mediaPosts.size()); i++) {
                Models.MediaPost p = mediaPosts.get(i);
                LinearLayout pc = UiHelpers.card(this);
                TextView pt = new TextView(this);
                pt.setText("@" + p.accountUsername + " • " + p.mediaProductType);
                pt.setTextColor(UiHelpers.TEXT_PRIMARY);
                pt.setTypeface(Typeface.DEFAULT_BOLD);
                pt.setTextSize(12.5f);
                pc.addView(pt);
                pc.addView(UiHelpers.muted(this, Models.formatCompact(p.views) + " views • " + Models.formatCompact(p.reach) + " reach • " + p.likes + " likes • " + p.commentsCount + " cmts", 11));
                contentContainer.addView(pc);
            }
        }
    }

    private LinearLayout kpiRow(String l1, String v1, String s1, int c1, String l2, String v2, String s2, int c2) {
        LinearLayout r = UiHelpers.row(this);
        LinearLayout.LayoutParams rowLp = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        rowLp.bottomMargin = UiHelpers.dp(this, 8);
        r.setLayoutParams(rowLp);
        r.addView(kpiCard(l1, v1, s1, c1), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        r.addView(UiHelpers.hSpacer(this, 8));
        r.addView(kpiCard(l2, v2, s2, c2), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        return r;
    }

    private LinearLayout kpiCard(String label, String val, String sub, int accent) {
        LinearLayout c = new LinearLayout(this);
        c.setOrientation(LinearLayout.VERTICAL);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(UiHelpers.BG_CARD);
        bg.setCornerRadius(UiHelpers.dp(this, 12));
        bg.setStroke(UiHelpers.dp(this, 1), UiHelpers.BORDER);
        c.setBackground(bg);
        int p = UiHelpers.dp(this, 12);
        c.setPadding(p, p, p, p);
        c.addView(UiHelpers.muted(this, label, 10));
        TextView v = new TextView(this);
        v.setText(val);
        v.setTextColor(UiHelpers.TEXT_PRIMARY);
        v.setTextSize(21);
        v.setTypeface(Typeface.DEFAULT_BOLD);
        c.addView(v);
        TextView s = new TextView(this);
        s.setText(sub);
        s.setTextColor(accent);
        s.setTextSize(11);
        c.addView(s);
        return c;
    }

    // ==================== TAB 2: POST ====================
    private void renderPostTab() {
        int selCount = countSelected();
        contentContainer.addView(UiHelpers.heading(this, "Post"));
        contentContainer.addView(UiHelpers.muted(this, "Target " + selCount + " selected account(s) • tokens: {handle}, {name}, {choice:a|b}", 12));
        contentContainer.addView(UiHelpers.spacer(this, 10));

        LinearLayout form = UiHelpers.card(this);
        form.addView(UiHelpers.section(this, "Media & Content"));
        form.addView(chipRow(new String[]{"REELS", "VIDEO", "IMAGE", "STORY"}, postMediaKind, v -> { postMediaKind = v; renderActiveTab(); }));
        form.addView(UiHelpers.spacer(this, 8));

        LinearLayout pickRow = UiHelpers.row(this);
        Button pickBtn = UiHelpers.secondaryButton(this, "Pick Media");
        pickBtn.setOnClickListener(v -> openMediaPicker());
        pickRow.addView(pickBtn);
        pickRow.addView(UiHelpers.hSpacer(this, 10));
        pickRow.addView(UiHelpers.muted(this, pickedMediaLabel, 11));
        form.addView(pickRow);
        form.addView(UiHelpers.spacer(this, 8));

        EditText urlBox = UiHelpers.input(this, "Public HTTPS media URL (required for Live API)", postPublicUrl, false);
        watch(urlBox, s -> postPublicUrl = s);
        form.addView(urlBox);

        EditText titleBox = UiHelpers.input(this, "Title / Hook", postTitle, false);
        watch(titleBox, s -> postTitle = s);
        form.addView(titleBox);

        EditText capBox = UiHelpers.input(this, "Caption template ({handle}, {name}, {choice:a|b})", postCaption, false);
        capBox.setMinLines(2);
        watch(capBox, s -> postCaption = s);
        form.addView(capBox);

        EditText menBox = UiHelpers.input(this, "@Mentions", postMentions, false);
        watch(menBox, s -> postMentions = s);
        form.addView(menBox);

        EditText hashBox = UiHelpers.input(this, "#Hashtags", postHashtags, false);
        watch(hashBox, s -> postHashtags = s);
        form.addView(hashBox);

        EditText pollBox = UiHelpers.input(this, "Poll question draft (copy into IG app)", postPoll, false);
        watch(pollBox, s -> postPoll = s);
        form.addView(pollBox);

        TextView pollWarn = UiHelpers.muted(this, "Meta's official API blocks native interactive poll stickers. Tap Copy Poll to add it in the IG app.", 10.5f);
        pollWarn.setTextColor(UiHelpers.AMBER);
        form.addView(pollWarn);
        if (!postPoll.trim().isEmpty()) {
            Button copyPoll = UiHelpers.secondaryButton(this, "Copy Poll Prompt");
            copyPoll.setOnClickListener(v -> copyToClipboard("Poll", postPoll));
            form.addView(copyPoll);
        }
        contentContainer.addView(form);

        LinearLayout ovCard = UiHelpers.card(this);
        ovCard.addView(UiHelpers.section(this, "Video Frame / Overlay Plan (Synced with Windows)"));
        ovCard.addView(chipRow(new String[]{"GLOBAL", "NONE", "FRAMED_BORDER", "FLOAT_OVER_VIDEO"}, postOverlayMode, v -> { postOverlayMode = v; renderActiveTab(); }));
        if ("FRAMED_BORDER".equals(postOverlayMode) || "FLOAT_OVER_VIDEO".equals(postOverlayMode)) {
            ovCard.addView(UiHelpers.spacer(this, 8));
            EditText ovH = UiHelpers.input(this, "Overlay Heading", postOverlayHeading, false);
            watch(ovH, s -> postOverlayHeading = s);
            ovCard.addView(ovH);
            EditText ovF = UiHelpers.input(this, "Follow Me CTA", postOverlayFollow, false);
            watch(ovF, s -> postOverlayFollow = s);
            ovCard.addView(ovF);
        }
        contentContainer.addView(ovCard);

        LinearLayout varCard = UiHelpers.card(this);
        varCard.addView(UiHelpers.section(this, "Variations (Unique Posts)"));
        CheckBox varChk = new CheckBox(this);
        varChk.setText("Enable unique variations per account");
        varChk.setTextColor(UiHelpers.TEXT_PRIMARY);
        varChk.setChecked(postVariationsEnabled);
        varChk.setOnCheckedChangeListener((b, chk) -> postVariationsEnabled = chk);
        varCard.addView(varChk);

        EditText varCapBox = UiHelpers.input(this, "Caption variants (separate with --- on its own line)", postCaptionVariants, false);
        varCapBox.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE);
        varCapBox.setSingleLine(false);
        varCapBox.setMinLines(3);
        varCapBox.setMaxLines(7);
        varCapBox.setGravity(Gravity.TOP | Gravity.START);
        varCapBox.setVerticalScrollBarEnabled(true);
        watch(varCapBox, s -> postCaptionVariants = s);
        varCard.addView(varCapBox);

        CheckBox shufTagsChk = new CheckBox(this);
        shufTagsChk.setText("Shuffle hashtag order per account");
        shufTagsChk.setTextColor(UiHelpers.TEXT_PRIMARY);
        shufTagsChk.setChecked(postShuffleHashtags);
        shufTagsChk.setOnCheckedChangeListener((b, chk) -> postShuffleHashtags = chk);
        varCard.addView(shufTagsChk);

        EditText stagMaxBox = UiHelpers.input(this, "Stagger Max (s, 0 = fixed)", postStaggerMax, false);
        stagMaxBox.setInputType(InputType.TYPE_CLASS_NUMBER);
        watch(stagMaxBox, s -> postStaggerMax = s);
        varCard.addView(stagMaxBox);
        varCard.addView(UiHelpers.muted(this, "Deterministic per account ID + index. Supports {handle}, {name}, {choice:a|b}.", 10.5f));
        contentContainer.addView(varCard);

        LinearLayout qCard = UiHelpers.card(this);
        LinearLayout opts = UiHelpers.row(this);
        CheckBox pfChk = new CheckBox(this);
        pfChk.setText("Pre-Flight Check (no live post)");
        pfChk.setTextColor(UiHelpers.TEAL);
        pfChk.setChecked(postPreFlightOnly);
        pfChk.setOnCheckedChangeListener((b, chk) -> postPreFlightOnly = chk);
        opts.addView(pfChk, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        EditText stagBox = UiHelpers.input(this, "Stagger (s)", postStagger, false);
        stagBox.setInputType(InputType.TYPE_CLASS_NUMBER);
        watch(stagBox, s -> postStagger = s);
        opts.addView(stagBox, new LinearLayout.LayoutParams(UiHelpers.dp(this, 100), ViewGroup.LayoutParams.WRAP_CONTENT));
        qCard.addView(opts);

        LinearLayout selRow = UiHelpers.row(this);
        selRow.addView(smallBtn("All", v -> setSelectionAll(true)));
        selRow.addView(UiHelpers.hSpacer(this, 6));
        selRow.addView(smallBtn("Brands", v -> setSelectionGroup("Brands")));
        selRow.addView(UiHelpers.hSpacer(this, 6));
        selRow.addView(smallBtn("Creators", v -> setSelectionGroup("Creators")));
        selRow.addView(UiHelpers.hSpacer(this, 6));
        selRow.addView(smallBtn("Clear", v -> setSelectionAll(false)));
        qCard.addView(selRow);
        qCard.addView(UiHelpers.spacer(this, 8));

        Button launch = UiHelpers.primaryButton(this, "Publish to " + selCount + " Profile(s)");
        launch.setEnabled(!isWorking && selCount > 0);
        launch.setOnClickListener(v -> launchBulkPost());
        qCard.addView(launch, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        contentContainer.addView(qCard);

        if (!jobs.isEmpty()) {
            contentContainer.addView(UiHelpers.section(this, "Recent Queue (" + jobs.size() + ")"));
            for (int i = 0; i < Math.min(20, jobs.size()); i++) {
                Models.PublishJob j = jobs.get(i);
                LinearLayout jc = UiHelpers.card(this);
                LinearLayout jr = UiHelpers.row(this);
                LinearLayout col = new LinearLayout(this);
                col.setOrientation(LinearLayout.VERTICAL);
                TextView jt = new TextView(this);
                jt.setText("@" + j.accountUsername + " • " + j.mediaKind + (j.overlayPlanned ? " • Ovl" : ""));
                jt.setTextColor(UiHelpers.TEXT_PRIMARY);
                jt.setTypeface(Typeface.DEFAULT_BOLD);
                jt.setTextSize(12.5f);
                col.addView(jt);
                if (!j.errorMessage.isEmpty()) {
                    TextView err = UiHelpers.muted(this, j.errorMessage, 10.5f);
                    err.setTextColor(UiHelpers.RED);
                    col.addView(err);
                }
                jr.addView(col, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
                int sc = "PUBLISHED".equals(j.status) ? UiHelpers.GREEN : ("FAILED".equals(j.status) ? UiHelpers.RED : ("SKIPPED".equals(j.status) ? UiHelpers.AMBER : UiHelpers.BLUE));
                jr.addView(UiHelpers.pill(this, j.status, sc));
                jc.addView(jr);
                contentContainer.addView(jc);
            }
        }

        contentContainer.addView(UiHelpers.section(this, "Target Profiles"));
        for (Models.IgAccount a : accounts) {
            LinearLayout ac = UiHelpers.card(this);
            LinearLayout ar = UiHelpers.row(this);
            CheckBox cb = new CheckBox(this);
            cb.setChecked(a.selected);
            cb.setText(a.handle() + " (" + a.group + ")");
            cb.setTextColor(UiHelpers.TEXT_PRIMARY);
            cb.setOnCheckedChangeListener((b, chk) -> { a.selected = chk; saveState(); });
            ar.addView(cb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
            ar.addView(UiHelpers.muted(this, a.quotaUsed + "/" + a.quotaTotal, 10.5f));
            ac.addView(ar);
            contentContainer.addView(ac);
        }
    }

    // ==================== TAB 3: EDIT (DRAFTS + COMMENTS) ====================
    private void renderEditTab() {
        int selCount = countSelected();
        contentContainer.addView(UiHelpers.heading(this, "Edit & Comments"));
        contentContainer.addView(UiHelpers.muted(this, "Synced 1:1 with Windows Edit & Drafts + Views & Comments.", 12));
        contentContainer.addView(UiHelpers.spacer(this, 8));

        LinearLayout notice = UiHelpers.card(this);
        TextView nt = UiHelpers.muted(this, "Official Meta API Note: Live profile bios, already-published titles/captions, and native poll stickers are read-only via Instagram's API. Draft edits sync across Windows & Android with 1-tap Copy Bio and Open IG.", 11f);
        nt.setTextColor(UiHelpers.AMBER);
        notice.addView(nt);
        contentContainer.addView(notice);

        LinearLayout form = UiHelpers.card(this);
        form.addView(UiHelpers.section(this, "Bulk Edit Draft Data"));
        EditText bioBox = UiHelpers.input(this, "Bio draft (max 150 chars)", editBio, false);
        watch(bioBox, s -> editBio = s.length() > 150 ? s.substring(0, 150) : s);
        form.addView(bioBox);

        EditText titleBox = UiHelpers.input(this, "Default post title / hook", editTitle, false);
        watch(titleBox, s -> editTitle = s);
        form.addView(titleBox);

        EditText menBox = UiHelpers.input(this, "Default @mentions", editMentions, false);
        watch(menBox, s -> editMentions = s);
        form.addView(menBox);

        EditText hashBox = UiHelpers.input(this, "Default #hashtags", editHashtags, false);
        watch(hashBox, s -> editHashtags = s);
        form.addView(hashBox);

        EditText pq = UiHelpers.input(this, "Poll question draft", editPollQ, false);
        watch(pq, s -> editPollQ = s);
        form.addView(pq);

        LinearLayout opts = UiHelpers.row(this);
        EditText pa = UiHelpers.input(this, "Option A", editPollA, false);
        watch(pa, s -> editPollA = s);
        EditText pb = UiHelpers.input(this, "Option B", editPollB, false);
        watch(pb, s -> editPollB = s);
        opts.addView(pa, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        opts.addView(UiHelpers.hSpacer(this, 8));
        opts.addView(pb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        form.addView(opts);

        form.addView(chipRow(new String[]{"GLOBAL", "NONE", "FRAMED_BORDER", "FLOAT_OVER_VIDEO"}, editOverlayMode, v -> { editOverlayMode = v; renderActiveTab(); }));
        form.addView(UiHelpers.spacer(this, 6));
        EditText oh = UiHelpers.input(this, "Overlay heading ({handle}, {name})", editOverlayHeading, false);
        watch(oh, s -> editOverlayHeading = s);
        form.addView(oh);
        EditText of = UiHelpers.input(this, "Follow Me CTA", editOverlayFollow, false);
        watch(of, s -> editOverlayFollow = s);
        form.addView(of);

        CheckBox keepBlank = new CheckBox(this);
        keepBlank.setText("Only overwrite non-empty fields");
        keepBlank.setTextColor(UiHelpers.TEXT_PRIMARY);
        keepBlank.setChecked(editOnlyNonBlank);
        keepBlank.setOnCheckedChangeListener((b, chk) -> editOnlyNonBlank = chk);
        form.addView(keepBlank);

        LinearLayout srow = UiHelpers.row(this);
        srow.addView(smallBtn("Select All", v -> setSelectionAll(true)));
        srow.addView(UiHelpers.hSpacer(this, 8));
        srow.addView(smallBtn("Clear", v -> setSelectionAll(false)));
        form.addView(srow);
        form.addView(UiHelpers.spacer(this, 8));

        Button apply = UiHelpers.primaryButton(this, "Apply to " + selCount + " Selected Account(s)");
        apply.setEnabled(selCount > 0);
        apply.setOnClickListener(v -> applyBulkEdits());
        form.addView(apply, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        contentContainer.addView(form);

        // Live Comments Moderation (parity with Windows Views & Comments)
        if (!comments.isEmpty()) {
            contentContainer.addView(UiHelpers.section(this, "Comments Moderation (" + comments.size() + ")"));
            EditText repBox = UiHelpers.input(this, "Reply template ({author})", bulkReplyText, false);
            watch(repBox, s -> bulkReplyText = s);
            contentContainer.addView(repBox);
            for (int i = 0; i < Math.min(20, comments.size()); i++) {
                Models.CommentItem c = comments.get(i);
                if (c.isDeleted) continue;
                LinearLayout cc = UiHelpers.card(this);
                TextView ch = new TextView(this);
                ch.setText("@" + c.authorUsername + " → @" + c.accountUsername + (c.isHidden ? " [HIDDEN]" : ""));
                ch.setTextColor(UiHelpers.TEXT_PRIMARY);
                ch.setTypeface(Typeface.DEFAULT_BOLD);
                ch.setTextSize(12);
                cc.addView(ch);
                cc.addView(UiHelpers.muted(this, c.text, 11.5f));
                LinearLayout ar = UiHelpers.row(this);
                ar.addView(smallBtn("Reply", v -> moderateComment(c, "REPLY")));
                ar.addView(UiHelpers.hSpacer(this, 6));
                ar.addView(smallBtn(c.isHidden ? "Unhide" : "Hide", v -> moderateComment(c, c.isHidden ? "UNHIDE" : "HIDE")));
                ar.addView(UiHelpers.hSpacer(this, 6));
                ar.addView(smallBtn("Delete", v -> moderateComment(c, "DELETE")));
                cc.addView(UiHelpers.spacer(this, 6));
                cc.addView(ar);
                contentContainer.addView(cc);
            }
        }

        contentContainer.addView(UiHelpers.section(this, "Saved Drafts per Account"));
        for (Models.IgAccount a : accounts) {
            LinearLayout c = UiHelpers.card(this);
            LinearLayout r = UiHelpers.row(this);
            CheckBox cb = new CheckBox(this);
            cb.setChecked(a.selected);
            cb.setText(a.handle());
            cb.setTextColor(UiHelpers.TEXT_PRIMARY);
            cb.setOnCheckedChangeListener((b, chk) -> { a.selected = chk; saveState(); });
            r.addView(cb, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
            if (!a.bioDraft.isEmpty()) {
                r.addView(smallBtn("Copy Bio", v -> copyToClipboard("Bio", a.bioDraft)));
                r.addView(UiHelpers.hSpacer(this, 6));
            }
            r.addView(smallBtn("Open IG", v -> openInstagram(a.username)));
            c.addView(r);
            if (!a.bioDraft.isEmpty()) c.addView(UiHelpers.muted(this, "Bio: " + a.bioDraft, 11));
            if (!a.titleDraft.isEmpty()) c.addView(UiHelpers.muted(this, "Title: " + a.titleDraft, 11));
            if (!a.hashtagsDraft.isEmpty()) c.addView(UiHelpers.muted(this, "Tags: " + a.hashtagsDraft, 11));
            if (!a.pollQuestion.isEmpty()) c.addView(UiHelpers.muted(this, "Poll: " + a.pollQuestion + " (" + a.pollOptionA + "/" + a.pollOptionB + ")", 11));
            contentContainer.addView(c);
        }
    }

    // ==================== TAB 4: SETTINGS, LINKED & SYNC ====================
    private void renderSettingsTab() {
        contentContainer.addView(UiHelpers.heading(this, "Settings, Linked & Sync"));
        contentContainer.addView(UiHelpers.muted(this, "v2.3.0 • Accounts & Keystore tokens preserved safely on upgrade (.bak recovery).", 11.5f));
        contentContainer.addView(UiHelpers.spacer(this, 10));

        // Windows <-> Android Encrypted Sync Card
        LinearLayout syncCard = UiHelpers.card(this);
        syncCard.addView(UiHelpers.section(this, "Sync with Windows InstaFleet (AES-256-GCM)"));
        syncCard.addView(UiHelpers.muted(this, "Two-way encrypted sync for accounts, OAuth tokens, metrics, posts, comments, jobs, drafts & overlays.", 11));
        syncCard.addView(UiHelpers.spacer(this, 6));

        EditText hostBox = UiHelpers.input(this, "Windows LAN Sync URL (e.g. http://192.168.1.5:47821)", settings.syncServerUrl, false);
        watch(hostBox, s -> settings.syncServerUrl = s);
        syncCard.addView(hostBox);

        EditText codeBox = UiHelpers.input(this, "Pairing Sync Code (XXXX-XXXX-XXXX)", syncCodeInput, true);
        watch(codeBox, s -> syncCodeInput = s);
        syncCard.addView(codeBox);

        CheckBox incTok = new CheckBox(this);
        incTok.setText("Include encrypted OAuth tokens in sync");
        incTok.setTextColor(UiHelpers.TEXT_PRIMARY);
        incTok.setChecked(settings.syncIncludeTokens);
        incTok.setOnCheckedChangeListener((b, chk) -> settings.syncIncludeTokens = chk);
        syncCard.addView(incTok);

        Button lanSyncBtn = UiHelpers.primaryButton(this, isWorking ? "Syncing..." : "Sync Now (Wi-Fi)");
        lanSyncBtn.setEnabled(!isWorking);
        lanSyncBtn.setOnClickListener(v -> runLanSync());
        syncCard.addView(lanSyncBtn, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        syncCard.addView(UiHelpers.spacer(this, 6));

        LinearLayout fRow = UiHelpers.row(this);
        fRow.addView(smallBtn("Export .ifsync", v -> startExportSyncFile()));
        fRow.addView(UiHelpers.hSpacer(this, 8));
        fRow.addView(smallBtn("Import .ifsync", v -> startImportSyncFile()));
        syncCard.addView(fRow);
        syncCard.addView(UiHelpers.spacer(this, 4));
        syncCard.addView(UiHelpers.muted(this, lastSyncStatus, 10.5f));
        contentContainer.addView(syncCard);

        // Link Official Account (Simple Browser Sign-In + Auto-Fetch ID from Token!)
        LinearLayout linkCard = UiHelpers.card(this);
        linkCard.addView(UiHelpers.section(this, "Connect Instagram Account"));
        TextView secNote = UiHelpers.muted(this, "Never enter your Instagram password or 2FA inside third-party apps. Tap Sign in with Instagram to log in on Instagram's official page, OR paste a token to auto-fill your ID.", 10.5f);
        secNote.setTextColor(UiHelpers.TEAL);
        linkCard.addView(secNote);
        linkCard.addView(UiHelpers.spacer(this, 6));
        linkCard.addView(chipRow(new String[]{"FB_BUSINESS", "IG_LOGIN"}, linkProvider, v -> { linkProvider = v; renderActiveTab(); }));
        linkCard.addView(UiHelpers.spacer(this, 6));

        EditText grpBox = UiHelpers.input(this, "Group (optional)", "Brands", false);
        EditText tokBox = UiHelpers.input(this, "Access Token (auto-fetches ID & username!)", "", true);
        EditText idBox = UiHelpers.input(this, "Numeric IG User ID (leave blank to auto-fill)", "", false);
        idBox.setInputType(InputType.TYPE_CLASS_NUMBER);
        EditText userBox = UiHelpers.input(this, "Username (leave blank to auto-fill)", "", false);

        Button browserSignInBtn = UiHelpers.primaryButton(this, "Sign in with Instagram (Browser + 2FA)");
        browserSignInBtn.setOnClickListener(v -> {
            String appId = "IG_LOGIN".equals(linkProvider) ? settings.instagramAppId : settings.metaAppId;
            if (appId == null || appId.trim().isEmpty()) {
                toast("Add your App ID under Meta App Config below first, or paste a token & tap Auto-Fetch ID.");
                return;
            }
            try {
                String url = MetaGraphApi.buildOAuthUrl(linkProvider, appId, settings.oauthRedirectUri, settings.graphApiVersion, settings.unifiedLoginConfigId);
                startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
                toast("Sign in on Instagram, then copy the redirected URL (with ?code=...) below.");
            } catch (Exception ex) {
                toast("OAuth error: " + ex.getMessage());
            }
        });
        linkCard.addView(browserSignInBtn, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        linkCard.addView(UiHelpers.spacer(this, 6));

        EditText codeUrlBox = UiHelpers.input(this, "Paste redirected URL / code (from browser sign-in)", "", false);
        Button finishOAuthBtn = UiHelpers.secondaryButton(this, "Complete Browser Sign-In");
        finishOAuthBtn.setOnClickListener(v -> completeAndroidOAuth(codeUrlBox.getText().toString().trim(), grpBox.getText().toString().trim()));
        linkCard.addView(codeUrlBox);
        linkCard.addView(finishOAuthBtn);
        linkCard.addView(UiHelpers.spacer(this, 10));

        linkCard.addView(UiHelpers.muted(this, "OR paste a token directly (ID fills automatically):", 11));
        linkCard.addView(grpBox);
        linkCard.addView(tokBox);
        Button autoFetchBtn = UiHelpers.secondaryButton(this, "Auto-Fetch ID from Token");
        autoFetchBtn.setOnClickListener(v -> autoFetchAndroidId(tokBox.getText().toString().trim(), idBox, userBox));
        linkCard.addView(autoFetchBtn);
        linkCard.addView(UiHelpers.spacer(this, 6));
        linkCard.addView(idBox);
        linkCard.addView(userBox);

        Button addBtn = UiHelpers.primaryButton(this, "Connect & Encrypt Account");
        addBtn.setOnClickListener(v -> addLiveAccountAuto(
                idBox.getText().toString().trim(),
                userBox.getText().toString().trim(),
                grpBox.getText().toString().trim(),
                tokBox.getText().toString().trim()));
        linkCard.addView(addBtn, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        linkCard.addView(UiHelpers.spacer(this, 12));

        View bulkDiv = new View(this);
        bulkDiv.setBackgroundColor(UiHelpers.BORDER);
        linkCard.addView(bulkDiv, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, UiHelpers.dp(this, 1)));
        linkCard.addView(UiHelpers.spacer(this, 10));

        linkCard.addView(UiHelpers.section(this, "Bulk Paste Tokens (10–500)"));
        linkCard.addView(UiHelpers.muted(this, "One token per line, optional Group:token. Follows pagination automatically and encrypts every token in Keystore.", 10.5f));
        linkCard.addView(UiHelpers.spacer(this, 6));

        EditText bulkDefGroupBox = UiHelpers.input(this, "Default Group", bulkDefaultGroup, false);
        watch(bulkDefGroupBox, s -> bulkDefaultGroup = s);
        linkCard.addView(bulkDefGroupBox);

        EditText bulkTokBox = UiHelpers.input(this, "Paste tokens (one per line, or Group:token)", bulkTokensInput, false);
        bulkTokBox.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        bulkTokBox.setSingleLine(false);
        bulkTokBox.setMinLines(4);
        bulkTokBox.setMaxLines(8);
        bulkTokBox.setGravity(Gravity.TOP | Gravity.START);
        bulkTokBox.setVerticalScrollBarEnabled(true);
        watch(bulkTokBox, s -> bulkTokensInput = s);
        linkCard.addView(bulkTokBox);

        Button bulkFetchBtn = UiHelpers.primaryButton(this, isWorking ? "Importing..." : "Fetch & Connect All");
        bulkFetchBtn.setEnabled(!isWorking);
        bulkFetchBtn.setOnClickListener(v -> runBulkTokenImport(
                bulkTokBox.getText().toString(),
                bulkDefGroupBox.getText().toString().trim(),
                bulkTokBox));
        linkCard.addView(bulkFetchBtn, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        if (!bulkImportStatus.isEmpty()) {
            linkCard.addView(UiHelpers.spacer(this, 4));
            linkCard.addView(UiHelpers.muted(this, bulkImportStatus, 10.5f));
        }
        contentContainer.addView(linkCard);

        // One-time Meta App OAuth Config
        LinearLayout cfg = UiHelpers.card(this);
        cfg.addView(UiHelpers.section(this, "Meta Graph API & One-Time App Setup"));
        EditText verBox = UiHelpers.input(this, "Graph API Version (e.g. v27.0)", settings.graphApiVersion, false);
        EditText igAppIdBox = UiHelpers.input(this, "Instagram App ID (for Browser Login)", settings.instagramAppId, false);
        EditText igSecretBox = UiHelpers.input(this, "Instagram App Secret (encrypted, optional)", "", true);
        EditText fbAppIdBox = UiHelpers.input(this, "Facebook App ID (Unified / FB Business)", settings.metaAppId, false);
        EditText fbSecretBox = UiHelpers.input(this, "Facebook App Secret (encrypted, optional)", "", true);
        EditText configIdBox = UiHelpers.input(this, "Unified Login Config ID (optional)", settings.unifiedLoginConfigId, false);
        EditText redirBox = UiHelpers.input(this, "OAuth Redirect URI", settings.oauthRedirectUri, false);
        EditText stBox = UiHelpers.input(this, "Default Stagger (seconds)", String.valueOf(settings.defaultStaggerSeconds), false);
        stBox.setInputType(InputType.TYPE_CLASS_NUMBER);
        CheckBox qChk = new CheckBox(this);
        qChk.setText("Check 24h publish quota before posting");
        qChk.setTextColor(UiHelpers.TEXT_PRIMARY);
        qChk.setChecked(settings.respectDailyQuota);
        CheckBox dChk = new CheckBox(this);
        dChk.setText("Default Post tab to Pre-Flight Check");
        dChk.setTextColor(UiHelpers.TEXT_PRIMARY);
        dChk.setChecked(settings.dryRunByDefault);
        cfg.addView(verBox);
        cfg.addView(igAppIdBox);
        cfg.addView(igSecretBox);
        cfg.addView(fbAppIdBox);
        cfg.addView(fbSecretBox);
        cfg.addView(configIdBox);
        cfg.addView(redirBox);
        cfg.addView(stBox);
        cfg.addView(qChk);
        cfg.addView(dChk);

        Button saveCfg = UiHelpers.secondaryButton(this, "Save Settings");
        saveCfg.setOnClickListener(v -> {
            String rawVer = verBox.getText().toString().trim();
            try {
                settings.graphApiVersion = MetaGraphApi.normalizeVersion(rawVer, true);
                verBox.setText(settings.graphApiVersion);
            } catch (Exception ex) {
                toast(ex.getMessage());
                return;
            }
            settings.instagramAppId = igAppIdBox.getText().toString().trim();
            settings.metaAppId = fbAppIdBox.getText().toString().trim();
            settings.unifiedLoginConfigId = configIdBox.getText().toString().trim();
            settings.oauthRedirectUri = redirBox.getText().toString().trim().isEmpty() ? "https://localhost/instafleet-callback" : redirBox.getText().toString().trim();
            try {
                if (!igSecretBox.getText().toString().trim().isEmpty()) vault.saveToken("__ig_app_secret", igSecretBox.getText().toString().trim());
                if (!fbSecretBox.getText().toString().trim().isEmpty()) vault.saveToken("__fb_app_secret", fbSecretBox.getText().toString().trim());
            } catch (Exception ignored) {}
            try { settings.defaultStaggerSeconds = Math.max(0, Integer.parseInt(stBox.getText().toString().trim())); } catch (Exception ignored) {}
            settings.respectDailyQuota = qChk.isChecked();
            settings.dryRunByDefault = dChk.isChecked();
            postStagger = String.valueOf(settings.defaultStaggerSeconds);
            postPreFlightOnly = settings.dryRunByDefault;
            saveState();
            toast("Settings saved securely.");
        });
        cfg.addView(saveCfg);
        contentContainer.addView(cfg);

        // Official API Matrix
        LinearLayout capCard = UiHelpers.card(this);
        capCard.addView(UiHelpers.section(this, "Official Instagram API Boundaries"));
        TextView ok = UiHelpers.muted(this, "✓ Publish Reels/Videos/Images/Stories via HTTPS URL\n✓ Check 24h quota, insights & comments (reply/hide/delete)\n✓ Encrypted two-way sync with Windows InstaFleet", 11);
        ok.setTextColor(UiHelpers.GREEN);
        capCard.addView(ok);
        TextView no = UiHelpers.muted(this, "✕ Edit live bio, avatar, or published captions/titles\n✕ Publish native interactive poll stickers", 11);
        no.setTextColor(UiHelpers.RED);
        capCard.addView(no);
        contentContainer.addView(capCard);

        contentContainer.addView(UiHelpers.section(this, "Linked Accounts (" + accounts.size() + ")"));
        for (Models.IgAccount a : accounts) {
            LinearLayout c = UiHelpers.card(this);
            LinearLayout r = UiHelpers.row(this);
            LinearLayout col = new LinearLayout(this);
            col.setOrientation(LinearLayout.VERTICAL);
            TextView t = new TextView(this);
            t.setText(a.handle() + " • " + a.group);
            t.setTextColor(UiHelpers.TEXT_PRIMARY);
            t.setTypeface(Typeface.DEFAULT_BOLD);
            t.setTextSize(13);
            col.addView(t);
            col.addView(UiHelpers.muted(this, a.authProvider + " • Quota " + a.quotaUsed + "/" + a.quotaTotal, 10.5f));
            r.addView(col, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
            r.addView(smallBtn("Test", v -> testSingleAccount(a)));
            r.addView(UiHelpers.hSpacer(this, 6));
            r.addView(smallBtn("Del", v -> {
                if (!a.igUserId.isEmpty() && !deletedIgUserIds.contains(a.igUserId))
                    deletedIgUserIds.add(a.igUserId);
                vault.deleteToken(a.id);
                accounts.remove(a);
                saveState();
                renderActiveTab();
                toast("Disconnected " + a.handle());
            }));
            c.addView(r);
            contentContainer.addView(c);
        }
    }

    // ==================== SYNC & API ACTIONS ====================
    private void runLanSync() {
        String code = syncCodeInput.trim();
        if (SyncCrypto.normalizeCode(code).length() < 6) {
            toast("Enter the Sync Code shown on Windows InstaFleet.");
            return;
        }
        String url = settings.syncServerUrl.trim();
        if (url.isEmpty() || (!url.startsWith("http://") && !url.startsWith("https://"))) {
            toast("Enter the Windows LAN URL (e.g. http://192.168.1.5:47821).");
            return;
        }
        try { vault.saveToken("__sync_code", code); } catch (Exception ignored) {}
        saveState();
        isWorking = true;
        renderActiveTab();
        executor.execute(() -> {
            String msg;
            try {
                String outJson = SyncClient.buildBundleJson(settings, accounts, deletedIgUserIds, mediaPosts, comments, jobs, vault, settings.syncIncludeTokens);
                String envOut = SyncCrypto.encryptJson(outJson, code);
                String envIn = SyncClient.syncOverLan(url, code, envOut);
                String inJson = SyncCrypto.decryptJson(envIn, code);
                String summary = SyncClient.mergeBundleJson(inJson, settings, accounts, deletedIgUserIds, mediaPosts, comments, jobs, vault);
                settings.lastSyncedWithPcMs = System.currentTimeMillis();
                lastSyncStatus = "Last sync: " + formatTime(settings.lastSyncedWithPcMs) + " • " + summary;
                saveState();
                msg = summary;
            } catch (Exception ex) {
                msg = "Sync failed: " + ex.getMessage();
            }
            final String out = msg;
            mainHandler.post(() -> {
                isWorking = false;
                renderActiveTab();
                toast(out);
            });
        });
    }

    private void startExportSyncFile() {
        if (SyncCrypto.normalizeCode(syncCodeInput).length() < 6) {
            toast("Enter a Sync Code (6+ chars) first to encrypt the file.");
            return;
        }
        Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("application/octet-stream");
        i.putExtra(Intent.EXTRA_TITLE, "instafleet_sync.ifsync");
        startActivityForResult(i, REQ_EXPORT_SYNC);
    }

    private void startImportSyncFile() {
        if (SyncCrypto.normalizeCode(syncCodeInput).length() < 6) {
            toast("Enter the matching Sync Code first to decrypt the file.");
            return;
        }
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("*/*");
        startActivityForResult(i, REQ_IMPORT_SYNC);
    }

    private void autoFetchAndroidId(String token, EditText idBox, EditText userBox) {
        if (token.length() < 10) { toast("Paste a valid access token first."); return; }
        executor.execute(() -> {
            String msg;
            MetaGraphApi.ResolvedAccount first = null;
            try {
                List<MetaGraphApi.ResolvedAccount> found = MetaGraphApi.resolveAccountsFromToken(linkProvider, token, settings.graphApiVersion);
                first = found.get(0);
                msg = found.size() == 1
                        ? "Found @" + first.username + " (ID " + first.igUserId + ")!"
                        : "Found " + found.size() + " linked accounts — filled @" + first.username + ".";
            } catch (Exception ex) {
                msg = "Lookup error: " + ex.getMessage();
            }
            final MetaGraphApi.ResolvedAccount f = first;
            final String out = msg;
            mainHandler.post(() -> {
                if (f != null) {
                    idBox.setText(f.igUserId);
                    userBox.setText(f.username);
                }
                toast(out);
            });
        });
    }

    private static final class BulkTokenEntry {
        final String group;
        final String token;
        BulkTokenEntry(String group, String token) {
            this.group = group;
            this.token = token;
        }
    }

    private static final class BulkTokenResult {
        final String group;
        final List<MetaGraphApi.ResolvedAccount> accounts;
        final boolean ok;
        BulkTokenResult(String group, List<MetaGraphApi.ResolvedAccount> accounts, boolean ok) {
            this.group = group;
            this.accounts = accounts;
            this.ok = ok;
        }
    }

    private void runBulkTokenImport(String rawLines, String defaultGroup, EditText bulkTokBox) {
        final String fallbackGroup = (defaultGroup == null || defaultGroup.trim().isEmpty()) ? "Brands" : defaultGroup.trim();
        final List<BulkTokenEntry> entries = new ArrayList<>();
        String[] split = (rawLines == null ? "" : rawLines).split("\\r?\\n");
        for (String raw : split) {
            String line = raw == null ? "" : raw.trim();
            if (line.isEmpty() || line.startsWith("#")) continue;
            String lineGroup = fallbackGroup;
            String tok = line;
            int colon = line.indexOf(':');
            if (colon > 0 && colon < line.length() - 1) {
                String prefix = line.substring(0, colon).trim();
                String rest = line.substring(colon + 1).trim();
                if (!prefix.isEmpty() && !rest.isEmpty()
                        && !prefix.equalsIgnoreCase("http") && !prefix.equalsIgnoreCase("https")) {
                    lineGroup = prefix;
                    tok = rest;
                }
            }
            entries.add(new BulkTokenEntry(lineGroup, tok));
        }
        if (entries.isEmpty()) {
            toast("Paste at least one token (one per line).");
            return;
        }

        final String provider = linkProvider;
        final String apiVer = settings.graphApiVersion;
        // Clear sensitive tokens from the box immediately once queued for import.
        bulkTokensInput = "";
        bulkTokBox.setText("");
        bulkImportStatus = "Importing " + entries.size() + " token line(s)...";
        isWorking = true;
        renderActiveTab();

        executor.execute(() -> {
            int upserted = 0;
            int failed = 0;
            Set<String> seenIgIds = new HashSet<>();
            List<BulkTokenEntry> valid = new ArrayList<>();
            for (BulkTokenEntry e : entries) {
                if (e.token.length() < 10) {
                    failed++;
                } else {
                    valid.add(e);
                }
            }

            if (!valid.isEmpty()) {
                ExecutorService pool = Executors.newFixedThreadPool(Math.min(4, valid.size()));
                try {
                    List<Future<BulkTokenResult>> futures = new ArrayList<>();
                    for (BulkTokenEntry e : valid) {
                        futures.add(pool.submit(() -> {
                            try {
                                List<MetaGraphApi.ResolvedAccount> found =
                                        MetaGraphApi.resolveAccountsFromToken(provider, e.token, apiVer);
                                return new BulkTokenResult(e.group, found, found != null && !found.isEmpty());
                            } catch (Exception ignored) {
                                return new BulkTokenResult(e.group, null, false);
                            }
                        }));
                    }
                    for (Future<BulkTokenResult> f : futures) {
                        try {
                            BulkTokenResult res = f.get();
                            if (!res.ok || res.accounts == null || res.accounts.isEmpty()) {
                                failed++;
                                continue;
                            }
                            for (MetaGraphApi.ResolvedAccount r : res.accounts) {
                                if (r == null || r.igUserId == null || r.igUserId.isEmpty()) continue;
                                String key = r.igUserId.toLowerCase(Locale.US);
                                if (!seenIgIds.add(key)) continue;
                                upsertResolvedAccount(r, res.group, provider);
                                upserted++;
                            }
                        } catch (Exception ignored) {
                            failed++;
                        }
                    }
                } finally {
                    pool.shutdownNow();
                }
            }

            saveState();
            final String summary = "Bulk import: connected/updated " + upserted + ", failed " + failed;
            mainHandler.post(() -> {
                bulkTokensInput = "";
                bulkImportStatus = summary;
                isWorking = false;
                renderActiveTab();
                Toast.makeText(this, summary, Toast.LENGTH_LONG).show();
            });
        });
    }

    private void completeAndroidOAuth(String codeOrUrl, String group) {
        if (codeOrUrl.isEmpty()) { toast("Paste the redirected URL containing ?code=..."); return; }
        final String provider = linkProvider;
        final String apiVer = settings.graphApiVersion;
        final String appId = "IG_LOGIN".equals(provider) ? settings.instagramAppId : settings.metaAppId;
        final String secretKey = "IG_LOGIN".equals(provider) ? "__ig_app_secret" : "__fb_app_secret";
        executor.execute(() -> {
            String msg;
            try {
                String secret = vault.getToken(secretKey);
                if (appId.isEmpty() || secret.isEmpty()) throw new IllegalStateException("Save App ID and App Secret under Settings first.");
                List<MetaGraphApi.ResolvedAccount> found = MetaGraphApi.exchangeOAuthCode(
                        provider, appId, secret, settings.oauthRedirectUri, codeOrUrl, apiVer);
                for (MetaGraphApi.ResolvedAccount r : found) {
                    upsertResolvedAccount(r, group, provider);
                }
                saveState();
                msg = "Connected " + found.size() + " account(s) via official login!";
            } catch (Exception ex) {
                msg = "OAuth error: " + ex.getMessage();
            }
            final String out = msg;
            mainHandler.post(() -> { renderActiveTab(); toast(out); });
        });
    }

    private void addLiveAccountAuto(String igId, String username, String group, String token) {
        if (token.length() < 10) { toast("Paste a valid OAuth token first."); return; }
        if (!igId.isEmpty() && igId.matches("\\d+") && !username.isEmpty()) {
            addLiveAccount(igId, username, group, token);
            return;
        }
        final String provider = linkProvider;
        final String apiVer = settings.graphApiVersion;
        executor.execute(() -> {
            String msg;
            try {
                List<MetaGraphApi.ResolvedAccount> found = MetaGraphApi.resolveAccountsFromToken(provider, token, apiVer);
                for (MetaGraphApi.ResolvedAccount r : found) {
                    upsertResolvedAccount(r, group, provider);
                }
                saveState();
                msg = "Connected " + found.size() + " account(s) automatically (encrypted in Keystore)!";
            } catch (Exception ex) {
                msg = "Auto-lookup failed: " + ex.getMessage();
            }
            final String out = msg;
            mainHandler.post(() -> { renderActiveTab(); toast(out); });
        });
    }

    private synchronized void upsertResolvedAccount(MetaGraphApi.ResolvedAccount r, String group, String provider) throws Exception {
        Models.IgAccount existing = null;
        for (Models.IgAccount a : accounts) {
            if (r.igUserId.equalsIgnoreCase(a.igUserId)) { existing = a; break; }
        }
        if (existing == null) {
            Models.IgAccount a = new Models.IgAccount();
            a.igUserId = r.igUserId;
            a.username = r.username;
            a.displayName = r.displayName;
            a.followers = r.followers;
            a.group = (group == null || group.isEmpty()) ? "Brands" : group;
            a.authProvider = provider;
            a.health = "Healthy";
            a.updatedAtMs = System.currentTimeMillis();
            deletedIgUserIds.remove(r.igUserId);
            vault.saveToken(a.id, r.accessToken);
            accounts.add(0, a);
        } else {
            existing.username = r.username;
            if (r.displayName != null && !r.displayName.isEmpty()) existing.displayName = r.displayName;
            existing.followers = r.followers;
            existing.authProvider = provider;
            if ((existing.group == null || existing.group.isEmpty()) && group != null && !group.isEmpty()) {
                existing.group = group;
            }
            existing.health = "Healthy";
            existing.lastError = "";
            existing.updatedAtMs = System.currentTimeMillis();
            vault.saveToken(existing.id, r.accessToken);
        }
    }

    private void addLiveAccount(String igId, String username, String group, String token) {
        if (igId.isEmpty() || !igId.matches("\\d+")) {
            toast("IG User ID must be numeric.");
            return;
        }
        if (username.isEmpty() || token.length() < 10) {
            toast("Enter username and a valid OAuth token.");
            return;
        }
        try {
            MetaGraphApi.ResolvedAccount r = new MetaGraphApi.ResolvedAccount();
            r.igUserId = igId;
            r.username = username.replace("@", "").trim();
            r.displayName = r.username;
            r.accessToken = token;
            upsertResolvedAccount(r, group.isEmpty() ? "Brands" : group, linkProvider);
            saveState();
            renderActiveTab();
            toast("Connected @" + r.username + " (encrypted in Android Keystore).");
        } catch (Exception ex) {
            toast("Keystore error: " + ex.getMessage());
        }
    }

    private void testSingleAccount(Models.IgAccount a) {
        executor.execute(() -> {
            String msg;
            try {
                msg = MetaGraphApi.testConnection(a, vault.getToken(a.id), settings.graphApiVersion);
            } catch (Exception ex) {
                msg = "Error: " + ex.getMessage();
            }
            final String out = msg;
            mainHandler.post(() -> toast(out));
        });
    }

    private void runSyncAllIg() {
        if (accounts.isEmpty()) { toast("Link or sync accounts first."); return; }
        isWorking = true;
        renderActiveTab();
        executor.execute(() -> {
            int ok = 0, fail = 0;
            for (Models.IgAccount a : new ArrayList<>(accounts)) {
                try {
                    MetaGraphApi.SyncResult res = MetaGraphApi.syncAccountFull(a, vault.getToken(a.id), settings.graphApiVersion);
                    for (Models.MediaPost p : res.posts) {
                        boolean found = false;
                        for (Models.MediaPost ex : mediaPosts) {
                            if (ex.accountId.equals(p.accountId) && ex.igMediaId.equals(p.igMediaId)) {
                                ex.views = p.views; ex.reach = p.reach; ex.likes = p.likes;
                                ex.commentsCount = p.commentsCount; ex.shares = p.shares; ex.saves = p.saves;
                                ex.engagementRate = p.engagementRate;
                                found = true; break;
                            }
                        }
                        if (!found) mediaPosts.add(0, p);
                    }
                    for (Models.CommentItem c : res.comments) {
                        boolean found = false;
                        for (Models.CommentItem ex : comments) {
                            if (ex.accountId.equals(c.accountId) && ex.igCommentId.equals(c.igCommentId)) {
                                ex.isHidden = c.isHidden; ex.likeCount = c.likeCount;
                                found = true; break;
                            }
                        }
                        if (!found) comments.add(0, c);
                    }
                    ok++;
                } catch (Exception ex) {
                    a.health = "Error";
                    a.lastError = ex.getMessage();
                    fail++;
                }
            }
            saveState();
            final String summary = "Synced " + ok + " account(s)" + (fail > 0 ? ", " + fail + " failed." : ".");
            mainHandler.post(() -> {
                isWorking = false;
                renderActiveTab();
                toast(summary);
            });
        });
    }

    private void moderateComment(Models.CommentItem c, String action) {
        Models.IgAccount acc = findAccount(c.accountId);
        if (acc == null) { toast("Account not found."); return; }
        executor.execute(() -> {
            String msg;
            try {
                String tok = vault.getToken(acc.id);
                if ("REPLY".equals(action)) {
                    String text = bulkReplyText.replace("{author}", "@" + c.authorUsername).trim();
                    MetaGraphApi.replyComment(acc, tok, settings.graphApiVersion, c.igCommentId, text);
                    c.hasOwnerReply = true;
                    c.lastActionStatus = "Replied";
                    msg = "Replied to @" + c.authorUsername;
                } else if ("HIDE".equals(action)) {
                    MetaGraphApi.setCommentHidden(acc, tok, settings.graphApiVersion, c.igCommentId, true);
                    c.isHidden = true;
                    c.lastActionStatus = "Hidden";
                    msg = "Comment hidden.";
                } else if ("UNHIDE".equals(action)) {
                    MetaGraphApi.setCommentHidden(acc, tok, settings.graphApiVersion, c.igCommentId, false);
                    c.isHidden = false;
                    c.lastActionStatus = "Visible";
                    msg = "Comment unhidden.";
                } else {
                    MetaGraphApi.deleteComment(acc, tok, settings.graphApiVersion, c.igCommentId);
                    c.isDeleted = true;
                    c.lastActionStatus = "Deleted";
                    msg = "Comment deleted.";
                }
                saveState();
            } catch (Exception ex) {
                msg = "Error: " + ex.getMessage();
            }
            final String out = msg;
            mainHandler.post(() -> { renderActiveTab(); toast(out); });
        });
    }

    private void applyBulkEdits() {
        int count = 0;
        long now = System.currentTimeMillis();
        for (Models.IgAccount a : accounts) {
            if (!a.selected) continue;
            if (!editOnlyNonBlank || !editBio.isEmpty()) a.bioDraft = editBio;
            if (!editOnlyNonBlank || !editTitle.isEmpty()) a.titleDraft = editTitle;
            if (!editOnlyNonBlank || !editMentions.isEmpty()) a.mentionsDraft = editMentions;
            if (!editOnlyNonBlank || !editHashtags.isEmpty()) a.hashtagsDraft = editHashtags;
            if (!editOnlyNonBlank || !editPollQ.isEmpty()) a.pollQuestion = editPollQ;
            if (!editOnlyNonBlank || !editPollA.isEmpty()) a.pollOptionA = editPollA;
            if (!editOnlyNonBlank || !editPollB.isEmpty()) a.pollOptionB = editPollB;
            if (!editOnlyNonBlank || !"GLOBAL".equals(editOverlayMode)) a.overlayMode = editOverlayMode;
            if (!editOnlyNonBlank || !editOverlayHeading.isEmpty()) a.overlayHeading = editOverlayHeading;
            if (!editOnlyNonBlank || !editOverlayFollow.isEmpty()) a.overlayFollowCta = editOverlayFollow;
            a.draftUpdatedAtMs = now;
            a.updatedAtMs = now;
            count++;
        }
        saveState();
        renderActiveTab();
        toast("Updated drafts on " + count + " account(s). Tap Sync in Settings to push to Windows.");
    }

    private void launchBulkPost() {
        List<Models.IgAccount> targets = new ArrayList<>();
        for (Models.IgAccount a : accounts) if (a.selected) targets.add(a);
        if (targets.isEmpty()) { toast("Select at least one account."); return; }
        if (!postPreFlightOnly && !postPublicUrl.trim().toLowerCase(Locale.US).startsWith("https://")) {
            toast("Live publishing from Android requires a public https:// media URL.");
            return;
        }

        int staggerSec = 15;
        try { staggerSec = Math.max(0, Integer.parseInt(postStagger.trim())); } catch (Exception ignored) {}
        int staggerMaxSec = 0;
        try { staggerMaxSec = Math.max(0, Integer.parseInt(postStaggerMax.trim())); } catch (Exception ignored) {}
        final int delayMinSec = Math.min(staggerSec, 300);
        final int delayMaxSec = (staggerMaxSec > delayMinSec) ? Math.min(staggerMaxSec, 300) : delayMinSec;
        final boolean useVariations = postVariationsEnabled;
        final boolean shuffleTags = postShuffleHashtags;
        final List<String> captionVariants = parseCaptionVariants(postCaptionVariants);
        final String campId = UUID.randomUUID().toString();
        final String campName = postTitle.isEmpty() ? ("Mobile " + postMediaKind + " " + formatTime(System.currentTimeMillis())) : postTitle;
        final List<Models.PublishJob> batch = new ArrayList<>();

        for (int i = 0; i < targets.size(); i++) {
            Models.IgAccount a = targets.get(i);
            Models.PublishJob j = new Models.PublishJob();
            j.campaignId = campId;
            j.campaignName = campName;
            j.accountId = a.id;
            j.accountIgUserId = a.igUserId;
            j.accountUsername = a.username;
            j.mediaKind = postMediaKind;
            j.overlayPlanned = !"GLOBAL".equals(postOverlayMode) && !"NONE".equals(postOverlayMode);

            long seed = deterministicSeed(a.id, i);
            String captionTemplate = postCaption;
            if (useVariations && !captionVariants.isEmpty()) {
                int vIdx = new Random(seed).nextInt(captionVariants.size());
                captionTemplate = captionVariants.get(vIdx);
            }

            StringBuilder cap = new StringBuilder();
            String t = postTitle.isEmpty() ? a.titleDraft : postTitle;
            if (!t.isEmpty()) cap.append(t).append("\n\n");
            String body = Models.renderTokens(captionTemplate, a, i);
            if (!body.isEmpty()) cap.append(body).append("\n\n");
            String poll = postPoll.isEmpty() ? a.pollQuestion : postPoll;
            if (!poll.isEmpty()) cap.append("Poll: ").append(poll).append("\n\n");
            String men = postMentions.isEmpty() ? a.mentionsDraft : postMentions;
            if (!men.isEmpty()) cap.append(men).append("\n");
            String tags = postHashtags.isEmpty() ? a.hashtagsDraft : postHashtags;
            if (!tags.isEmpty()) {
                if (useVariations && shuffleTags) {
                    tags = shuffleHashtags(tags, seed ^ 0x517cc1b727220a95L);
                }
                cap.append(tags);
            }
            String full = cap.toString().trim();
            j.caption = full.length() > 2200 ? full.substring(0, 2200) : full;
            batch.add(j);
        }

        jobs.addAll(0, batch);
        isWorking = true;
        saveState();
        renderActiveTab();
        toast("Queued " + batch.size() + " job(s)" + (postPreFlightOnly ? " [PRE-FLIGHT]" : ""));

        executor.execute(() -> {
            for (int i = 0; i < batch.size(); i++) {
                Models.PublishJob j = batch.get(i);
                Models.IgAccount acc = findAccount(j.accountId);
                if (acc == null) { j.status = "FAILED"; j.errorMessage = "Account removed."; continue; }
                try {
                    j.status = "QUOTA";
                    if (postPreFlightOnly) {
                        j.status = "PUBLISHED";
                        j.containerId = "preflight_" + j.id.substring(0, 8);
                        j.publishedMediaId = "preflight_ok";
                    } else {
                        String tok = vault.getToken(acc.id);
                        if (settings.respectDailyQuota) {
                            int[] q = MetaGraphApi.checkQuota(acc, tok, settings.graphApiVersion);
                            acc.quotaUsed = q[0];
                            acc.quotaTotal = q[1];
                            if (q[0] >= q[1]) {
                                j.status = "SKIPPED";
                                j.errorMessage = "Quota reached (" + q[0] + "/" + q[1] + ")";
                                j.updatedAtMs = System.currentTimeMillis();
                                saveState();
                                continue;
                            }
                        }
                        j.status = "INIT";
                        String cnt = MetaGraphApi.createContainer(acc, tok, settings.graphApiVersion, j.mediaKind, postPublicUrl.trim(), j.caption);
                        j.containerId = cnt;
                        j.status = "PROCESSING";
                        boolean ready = false;
                        for (int p = 0; p < 24; p++) {
                            String st = MetaGraphApi.getContainerStatus(acc, tok, settings.graphApiVersion, cnt);
                            if ("FINISHED".equalsIgnoreCase(st)) { ready = true; break; }
                            if ("ERROR".equalsIgnoreCase(st) || "EXPIRED".equalsIgnoreCase(st)) {
                                throw new IllegalStateException("Container " + st);
                            }
                            Thread.sleep(4000);
                        }
                        if (!ready) throw new IllegalStateException("Processing timed out.");
                        j.status = "PUBLISHING";
                        j.publishedMediaId = MetaGraphApi.publishContainer(acc, tok, settings.graphApiVersion, cnt);
                        j.status = "PUBLISHED";
                        acc.quotaUsed = Math.min(acc.quotaTotal, acc.quotaUsed + 1);
                    }
                } catch (Exception ex) {
                    j.status = "FAILED";
                    j.errorMessage = ex.getMessage();
                }
                j.updatedAtMs = System.currentTimeMillis();
                saveState();
                mainHandler.post(() -> { if (activeTab == TAB_POST) renderActiveTab(); });
                if (!postPreFlightOnly && i < batch.size() - 1) {
                    int actualDelaySec = pickStaggerDelaySec(delayMinSec, delayMaxSec, j.accountId, i);
                    if (actualDelaySec > 0) {
                        try { Thread.sleep(actualDelaySec * 1000L); } catch (InterruptedException ignored) { break; }
                    }
                }
            }
            mainHandler.post(() -> { isWorking = false; renderActiveTab(); toast("Publish run finished."); });
        });
    }

    private void openMediaPicker() {
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("IMAGE".equals(postMediaKind) ? "image/*" : "video/*");
        startActivityForResult(intent, REQ_PICK_MEDIA);
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (resultCode != RESULT_OK || data == null || data.getData() == null) return;
        Uri uri = data.getData();
        if (requestCode == REQ_PICK_MEDIA) {
            pickedMediaLabel = uri.getLastPathSegment() == null ? uri.toString() : uri.getLastPathSegment();
            renderActiveTab();
        } else if (requestCode == REQ_EXPORT_SYNC) {
            executor.execute(() -> {
                String msg;
                try {
                    String json = SyncClient.buildBundleJson(settings, accounts, deletedIgUserIds, mediaPosts, comments, jobs, vault, settings.syncIncludeTokens);
                    String env = SyncCrypto.encryptJson(json, syncCodeInput);
                    try (OutputStream os = getContentResolver().openOutputStream(uri)) {
                        if (os != null) os.write(env.getBytes(StandardCharsets.UTF_8));
                    }
                    msg = "Exported encrypted .ifsync file.";
                } catch (Exception ex) {
                    msg = "Export error: " + ex.getMessage();
                }
                final String out = msg;
                mainHandler.post(() -> toast(out));
            });
        } else if (requestCode == REQ_IMPORT_SYNC) {
            executor.execute(() -> {
                String msg;
                try {
                    StringBuilder sb = new StringBuilder();
                    try (InputStream is = getContentResolver().openInputStream(uri);
                         BufferedReader br = new BufferedReader(new InputStreamReader(is, StandardCharsets.UTF_8))) {
                        String line;
                        while ((line = br.readLine()) != null) sb.append(line);
                    }
                    String plain = SyncCrypto.decryptJson(sb.toString(), syncCodeInput);
                    String summary = SyncClient.mergeBundleJson(plain, settings, accounts, deletedIgUserIds, mediaPosts, comments, jobs, vault);
                    settings.lastSyncedWithPcMs = System.currentTimeMillis();
                    lastSyncStatus = "Last sync: " + formatTime(settings.lastSyncedWithPcMs) + " • " + summary;
                    saveState();
                    msg = summary;
                } catch (Exception ex) {
                    msg = "Import error: " + ex.getMessage();
                }
                final String out = msg;
                mainHandler.post(() -> { renderActiveTab(); toast(out); });
            });
        }
    }

    // ==================== HELPERS ====================
    private interface StrCb { void call(String value); }

    private LinearLayout chipRow(String[] options, String selected, StrCb onSelect) {
        LinearLayout r = UiHelpers.row(this);
        for (String opt : options) {
            boolean isSel = opt.equals(selected);
            Button b = new Button(this);
            b.setText(opt.replace("_", " "));
            b.setAllCaps(false);
            b.setTextSize(10f);
            b.setTextColor(isSel ? Color.WHITE : UiHelpers.TEXT_MUTED);
            GradientDrawable bg = new GradientDrawable();
            bg.setColor(isSel ? UiHelpers.PINK : UiHelpers.BG_INPUT);
            bg.setCornerRadius(UiHelpers.dp(this, 6));
            bg.setStroke(UiHelpers.dp(this, 1), isSel ? UiHelpers.PINK : UiHelpers.BORDER);
            b.setBackground(bg);
            b.setPadding(UiHelpers.dp(this, 8), UiHelpers.dp(this, 5), UiHelpers.dp(this, 8), UiHelpers.dp(this, 5));
            b.setOnClickListener(v -> onSelect.call(opt));
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            lp.rightMargin = UiHelpers.dp(this, 5);
            r.addView(b, lp);
        }
        return r;
    }

    private Button smallBtn(String label, View.OnClickListener onClick) {
        Button b = UiHelpers.secondaryButton(this, label);
        b.setTextSize(11);
        b.setPadding(UiHelpers.dp(this, 9), UiHelpers.dp(this, 5), UiHelpers.dp(this, 9), UiHelpers.dp(this, 5));
        b.setOnClickListener(onClick);
        return b;
    }

    private void watch(EditText et, StrCb cb) {
        et.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) {}
            @Override public void afterTextChanged(Editable s) { cb.call(s.toString()); }
        });
    }

    private void setSelectionAll(boolean val) {
        for (Models.IgAccount a : accounts) a.selected = val;
        saveState();
        renderActiveTab();
    }

    private void setSelectionGroup(String grp) {
        for (Models.IgAccount a : accounts) a.selected = grp.equalsIgnoreCase(a.group);
        saveState();
        renderActiveTab();
    }

    private int countSelected() {
        int c = 0;
        for (Models.IgAccount a : accounts) if (a.selected) c++;
        return c;
    }

    private Models.IgAccount findAccount(String id) {
        for (Models.IgAccount a : accounts) if (id.equals(a.id)) return a;
        return null;
    }

    private void copyToClipboard(String label, String text) {
        ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (cm != null) cm.setPrimaryClip(ClipData.newPlainText(label, text));
        toast("Copied " + label + ".");
    }

    private void openInstagram(String username) {
        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://www.instagram.com/" + username + "/"))); }
        catch (Exception ex) { toast("Unable to open Instagram."); }
    }

    private void toast(String msg) {
        Toast.makeText(this, msg, Toast.LENGTH_SHORT).show();
    }

    private static List<String> parseCaptionVariants(String raw) {
        List<String> out = new ArrayList<>();
        if (raw == null || raw.trim().isEmpty()) return out;
        String[] parts = raw.split("(?m)^\\s*---\\s*$");
        for (String p : parts) {
            String trimmed = p.trim();
            if (!trimmed.isEmpty()) out.add(trimmed);
        }
        return out;
    }

    private static long deterministicSeed(String accountId, int index) {
        long h = 0xcbf29ce484222325L;
        if (accountId != null) {
            for (int i = 0; i < accountId.length(); i++) {
                h ^= accountId.charAt(i);
                h *= 0x100000001b3L;
            }
        }
        h ^= (index + 1L) * 0x9e3779b97f4a7c15L;
        h *= 0x100000001b3L;
        return h;
    }

    private static String shuffleHashtags(String tags, long seed) {
        if (tags == null || tags.trim().isEmpty()) return "";
        String[] tokens = tags.trim().split("\\s+");
        if (tokens.length <= 1) return tags.trim();
        Random rng = new Random(seed);
        for (int k = tokens.length - 1; k > 0; k--) {
            int swap = rng.nextInt(k + 1);
            String tmp = tokens[k];
            tokens[k] = tokens[swap];
            tokens[swap] = tmp;
        }
        StringBuilder sb = new StringBuilder();
        for (int k = 0; k < tokens.length; k++) {
            if (k > 0) sb.append(' ');
            sb.append(tokens[k]);
        }
        return sb.toString();
    }

    private static int pickStaggerDelaySec(int minSec, int maxSec, String accountId, int index) {
        int lo = Math.max(0, minSec);
        int hi = Math.max(lo, maxSec);
        if (hi == lo) return lo;
        Random rng = new Random(deterministicSeed(accountId, index) ^ 0x94d049bb133111ebL);
        return lo + rng.nextInt(hi - lo + 1);
    }

    private static String formatTime(long ms) {
        return new SimpleDateFormat("MMM dd HH:mm", Locale.US).format(new Date(ms));
    }

    private File stateFile() { return new File(getFilesDir(), "instafleet_state_v2.json"); }

    private synchronized void saveState() {
        try {
            JSONObject root = new JSONObject();
            root.put("settings", settings.toJson());
            JSONArray delArr = new JSONArray();
            for (String d : deletedIgUserIds) delArr.put(d);
            root.put("deletedIgUserIds", delArr);
            JSONArray aArr = new JSONArray();
            for (Models.IgAccount a : accounts) aArr.put(a.toJson());
            root.put("accounts", aArr);
            JSONArray pArr = new JSONArray();
            for (int i = 0; i < Math.min(250, mediaPosts.size()); i++) pArr.put(mediaPosts.get(i).toJson());
            root.put("mediaPosts", pArr);
            JSONArray cArr = new JSONArray();
            for (int i = 0; i < Math.min(300, comments.size()); i++) cArr.put(comments.get(i).toJson());
            root.put("comments", cArr);
            JSONArray jArr = new JSONArray();
            for (int i = 0; i < Math.min(200, jobs.size()); i++) jArr.put(jobs.get(i).toJson());
            root.put("jobs", jArr);

            File f = stateFile();
            File bak = new File(getFilesDir(), "instafleet_state_v2.json.bak");
            File tmp = new File(getFilesDir(), "instafleet_state_v2.json.tmp");
            try (FileOutputStream fos = new FileOutputStream(tmp)) {
                fos.write(root.toString().getBytes(StandardCharsets.UTF_8));
                fos.getFD().sync();
            }
            if (f.exists() && f.length() > 2) {
                try (FileInputStream fis = new FileInputStream(f); FileOutputStream fos = new FileOutputStream(bak)) {
                    byte[] copyBuf = new byte[8192];
                    int n;
                    while ((n = fis.read(copyBuf)) > 0) fos.write(copyBuf, 0, n);
                    fos.getFD().sync();
                } catch (Exception ignored) {}
            }
            if (!tmp.renameTo(f)) {
                try (FileOutputStream fos = new FileOutputStream(f)) {
                    fos.write(root.toString().getBytes(StandardCharsets.UTF_8));
                    fos.getFD().sync();
                }
                tmp.delete();
            }
        } catch (Exception ignored) {}
    }

    private void loadState() {
        File primary = stateFile();
        File bak = new File(getFilesDir(), "instafleet_state_v2.json.bak");
        if (tryLoadStateFile(primary)) return;
        tryLoadStateFile(bak);
    }

    private boolean tryLoadStateFile(File f) {
        if (!f.exists() || f.length() == 0) return false;
        try {
            byte[] buf = new byte[(int) f.length()];
            try (FileInputStream fis = new FileInputStream(f)) {
                int off = 0;
                while (off < buf.length) {
                    int r = fis.read(buf, off, buf.length - off);
                    if (r < 0) break;
                    off += r;
                }
            }
            JSONObject root = new JSONObject(new String(buf, StandardCharsets.UTF_8));
            settings = Models.AppSettings.fromJson(root.optJSONObject("settings"));
            // Auto-heal accidental Graph API version typos (e.g. kv27.0 -> v27.0)
            settings.graphApiVersion = MetaGraphApi.normalizeVersion(settings.graphApiVersion, false);
            deletedIgUserIds = new ArrayList<>();
            JSONArray delArr = root.optJSONArray("deletedIgUserIds");
            if (delArr != null) for (int i = 0; i < delArr.length(); i++) deletedIgUserIds.add(delArr.optString(i));
            accounts = new ArrayList<>();
            JSONArray aArr = root.optJSONArray("accounts");
            if (aArr != null) for (int i = 0; i < aArr.length(); i++) accounts.add(Models.IgAccount.fromJson(aArr.getJSONObject(i)));
            mediaPosts = new ArrayList<>();
            JSONArray pArr = root.optJSONArray("mediaPosts");
            if (pArr != null) for (int i = 0; i < pArr.length(); i++) mediaPosts.add(Models.MediaPost.fromJson(pArr.getJSONObject(i)));
            comments = new ArrayList<>();
            JSONArray cArr = root.optJSONArray("comments");
            if (cArr != null) for (int i = 0; i < cArr.length(); i++) comments.add(Models.CommentItem.fromJson(cArr.getJSONObject(i)));
            jobs = new ArrayList<>();
            JSONArray jArr = root.optJSONArray("jobs");
            if (jArr != null) for (int i = 0; i < jArr.length(); i++) jobs.add(Models.PublishJob.fromJson(jArr.getJSONObject(i)));
            return true;
        } catch (Exception ignored) {
            return false;
        }
    }
}
