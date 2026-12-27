package com.instafleet.app;

import android.content.Context;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

public final class UiHelpers {
    public static final int BG_CANVAS = Color.parseColor("#0D1117");
    public static final int BG_NAV = Color.parseColor("#090D12");
    public static final int BG_CARD = Color.parseColor("#141922");
    public static final int BG_INPUT = Color.parseColor("#0F141C");
    public static final int BORDER = Color.parseColor("#252D3A");
    public static final int TEXT_PRIMARY = Color.parseColor("#EDF2F7");
    public static final int TEXT_MUTED = Color.parseColor("#9BA6B4");
    public static final int PINK = Color.parseColor("#E1306C");
    public static final int ORANGE = Color.parseColor("#F56040");
    public static final int VIOLET = Color.parseColor("#833AB4");
    public static final int GREEN = Color.parseColor("#2EA043");
    public static final int AMBER = Color.parseColor("#D29922");
    public static final int RED = Color.parseColor("#F85149");
    public static final int BLUE = Color.parseColor("#58A6FF");
    public static final int TEAL = Color.parseColor("#2FB8A6");

    private UiHelpers() {}

    public static int dp(Context ctx, int value) {
        return Math.round(value * ctx.getResources().getDisplayMetrics().density);
    }

    public static LinearLayout card(Context ctx) {
        LinearLayout ll = new LinearLayout(ctx);
        ll.setOrientation(LinearLayout.VERTICAL);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(BG_CARD);
        bg.setCornerRadius(dp(ctx, 12));
        bg.setStroke(dp(ctx, 1), BORDER);
        ll.setBackground(bg);
        int p = dp(ctx, 14);
        ll.setPadding(p, p, p, p);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        lp.bottomMargin = dp(ctx, 10);
        ll.setLayoutParams(lp);
        return ll;
    }

    public static TextView heading(Context ctx, String text) {
        TextView tv = new TextView(ctx);
        tv.setText(text);
        tv.setTextSize(21);
        tv.setTypeface(Typeface.DEFAULT_BOLD);
        tv.setTextColor(TEXT_PRIMARY);
        return tv;
    }

    public static TextView section(Context ctx, String text) {
        TextView tv = new TextView(ctx);
        tv.setText(text);
        tv.setTextSize(14);
        tv.setTypeface(Typeface.DEFAULT_BOLD);
        tv.setTextColor(TEXT_PRIMARY);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        lp.bottomMargin = dp(ctx, 6);
        tv.setLayoutParams(lp);
        return tv;
    }

    public static TextView muted(Context ctx, String text, float sizeSp) {
        TextView tv = new TextView(ctx);
        tv.setText(text);
        tv.setTextSize(sizeSp);
        tv.setTextColor(TEXT_MUTED);
        return tv;
    }

    public static TextView pill(Context ctx, String text, int fgColor) {
        TextView tv = new TextView(ctx);
        tv.setText(text);
        tv.setTextSize(10.5f);
        tv.setTypeface(Typeface.DEFAULT_BOLD);
        tv.setTextColor(fgColor);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.argb(46, Color.red(fgColor), Color.green(fgColor), Color.blue(fgColor)));
        bg.setCornerRadius(dp(ctx, 6));
        tv.setBackground(bg);
        tv.setPadding(dp(ctx, 8), dp(ctx, 3), dp(ctx, 8), dp(ctx, 3));
        return tv;
    }

    public static EditText input(Context ctx, String hint, String value, boolean password) {
        EditText et = new EditText(ctx);
        et.setHint(hint);
        et.setHintTextColor(Color.parseColor("#6C7787"));
        et.setText(value == null ? "" : value);
        et.setTextColor(TEXT_PRIMARY);
        et.setTextSize(13.5f);
        if (password) {
            et.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        }
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(BG_INPUT);
        bg.setCornerRadius(dp(ctx, 8));
        bg.setStroke(dp(ctx, 1), BORDER);
        et.setBackground(bg);
        et.setPadding(dp(ctx, 10), dp(ctx, 9), dp(ctx, 10), dp(ctx, 9));
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        lp.bottomMargin = dp(ctx, 8);
        et.setLayoutParams(lp);
        return et;
    }

    public static Button primaryButton(Context ctx, String label) {
        Button b = new Button(ctx);
        b.setText(label);
        b.setAllCaps(false);
        b.setTextColor(Color.WHITE);
        b.setTextSize(13.5f);
        b.setTypeface(Typeface.DEFAULT_BOLD);
        GradientDrawable bg = new GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT, new int[]{PINK, ORANGE});
        bg.setCornerRadius(dp(ctx, 8));
        b.setBackground(bg);
        b.setPadding(dp(ctx, 14), dp(ctx, 9), dp(ctx, 14), dp(ctx, 9));
        return b;
    }

    public static Button secondaryButton(Context ctx, String label) {
        Button b = new Button(ctx);
        b.setText(label);
        b.setAllCaps(false);
        b.setTextColor(TEXT_PRIMARY);
        b.setTextSize(12);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.parseColor("#1A202B"));
        bg.setCornerRadius(dp(ctx, 8));
        bg.setStroke(dp(ctx, 1), Color.parseColor("#343F52"));
        b.setBackground(bg);
        b.setPadding(dp(ctx, 10), dp(ctx, 7), dp(ctx, 10), dp(ctx, 7));
        return b;
    }

    public static View spacer(Context ctx, int dpH) {
        View v = new View(ctx);
        v.setLayoutParams(new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(ctx, dpH)));
        return v;
    }

    public static LinearLayout hSpacer(Context ctx, int dpW) {
        LinearLayout v = new LinearLayout(ctx);
        v.setLayoutParams(new LinearLayout.LayoutParams(dp(ctx, dpW), 1));
        return v;
    }

    public static LinearLayout row(Context ctx) {
        LinearLayout r = new LinearLayout(ctx);
        r.setOrientation(LinearLayout.HORIZONTAL);
        r.setGravity(Gravity.CENTER_VERTICAL);
        return r;
    }
}
