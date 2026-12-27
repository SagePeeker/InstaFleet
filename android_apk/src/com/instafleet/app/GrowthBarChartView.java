package com.instafleet.app;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Shader;
import android.view.View;

public final class GrowthBarChartView extends View {
    private long[] values = new long[0];
    private final Paint barPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint gridPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF rect = new RectF();

    public GrowthBarChartView(Context context) {
        super(context);
        gridPaint.setColor(Color.parseColor("#232B38"));
        gridPaint.setStrokeWidth(2f);
    }

    public void setValues(long[] newValues) {
        this.values = (newValues == null) ? new long[0] : newValues.clone();
        invalidate();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        float w = getWidth();
        float h = getHeight();
        if (w < 20 || h < 20) return;

        // Horizontal subtle guide lines
        canvas.drawLine(0, h * 0.25f, w, h * 0.25f, gridPaint);
        canvas.drawLine(0, h * 0.55f, w, h * 0.55f, gridPaint);
        canvas.drawLine(0, h - 2f, w, h - 2f, gridPaint);

        if (values.length == 0) return;
        long max = 1;
        for (long v : values) if (v > max) max = v;

        barPaint.setShader(new LinearGradient(0, h, 0, 0,
                Color.parseColor("#833AB4"), Color.parseColor("#E1306C"), Shader.TileMode.CLAMP));

        float slotW = w / values.length;
        float barW = Math.max(6f, slotW * 0.58f);
        float padBottom = 6f;
        float usableH = h - 14f;
        for (int i = 0; i < values.length; i++) {
            float barH = Math.max(4f, ((float) values[i] / (float) max) * usableH);
            float left = i * slotW + (slotW - barW) / 2f;
            float top = h - padBottom - barH;
            rect.set(left, top, left + barW, h - padBottom);
            canvas.drawRoundRect(rect, 6f, 6f, barPaint);
        }
    }
}
