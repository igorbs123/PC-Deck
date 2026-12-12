package com.deckpc.app;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.text.TextPaint;
import android.text.TextUtils;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.animation.DecelerateInterpolator;

import java.util.ArrayList;
import java.util.List;

/** Desenha a grade do deck inteira (fundo, botões, ícones, aba seguinte) e trata os toques. */
public class DeckView extends View {

    public static class Tile {
        String id, label, icon, rev;
        int color;
        Bitmap bmp;
    }

    public interface Listener {
        void onPress(Tile t);
        void onOpenSettings();
    }

    private Listener listener;
    private int cols = 3, rows = 2, page = 0;
    private final List<Tile> tiles = new ArrayList<Tile>();
    private String status = null;

    private final float dp;
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint stroke = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint bmpPaint = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG);
    private final TextPaint label = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint emoji = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final Paint bg = new Paint();
    private final RectF r = new RectF();
    private final RectF dst = new RectF();

    // animação de toque
    private int pressedSlot = -1, flashSlot = -1;
    private float pressAmt = 0f, flashAmt = 0f, slide = 0f;
    private float downX, downY;
    private boolean moved = false, longFired = false;
    private ValueAnimator pressAnim, flashAnim, slideAnim;

    public DeckView(Context c) {
        super(c);
        dp = c.getResources().getDisplayMetrics().density;
        setLayerType(LAYER_TYPE_SOFTWARE, null); // necessário para sombras
        stroke.setStyle(Paint.Style.STROKE);
        stroke.setStrokeWidth(dp);
        label.setColor(Color.WHITE);
        label.setTypeface(Typeface.create(Typeface.DEFAULT, Typeface.BOLD));
        label.setTextAlign(Paint.Align.CENTER);
        label.setShadowLayer(dp * 2, 0, dp, 0xAA000000);
        emoji.setTextAlign(Paint.Align.CENTER);
    }

    public void setListener(Listener l) { listener = l; }

    private String badges = "";

    /** Texto pequeno no canto (estado de microfone, som e câmera). */
    public void setBadges(String s) {
        if (s == null) s = "";
        if (s.equals(badges)) return;
        badges = s; invalidate();
    }

    public void setStatus(String s) {
        if ((s == null && status == null) || (s != null && s.equals(status))) return;
        status = s; invalidate();
    }

    public void setData(int cols, int rows, List<Tile> list) {
        this.cols = Math.max(1, cols); this.rows = Math.max(1, rows);
        tiles.clear(); tiles.addAll(list);
        if (page >= pageCount()) page = 0;
        invalidate();
    }

    private int perPage() { return Math.max(1, cols * rows - 1); }
    private int pageCount() { return Math.max(1, (tiles.size() + perPage() - 1) / perPage()); }

    // ---------- layout ----------
    private void cell(int slot, RectF out) {
        float pad = dp * 14, gap = dp * 12;
        float cw = (getWidth() - 2 * pad - (cols - 1) * gap) / cols;
        float ch = (getHeight() - 2 * pad - (rows - 1) * gap) / rows;
        int row = slot / cols, col = slot % cols;
        out.set(pad + col * (cw + gap), pad + row * (ch + gap), pad + col * (cw + gap) + cw, pad + row * (ch + gap) + ch);
    }

    private int slotAt(float x, float y) {
        for (int i = 0; i < cols * rows; i++) {
            cell(i, r);
            if (r.contains(x, y)) return i;
        }
        return -1;
    }

    private static int mix(int c, int with, float t) {
        return Color.rgb(
            (int) (Color.red(c) + (Color.red(with) - Color.red(c)) * t),
            (int) (Color.green(c) + (Color.green(with) - Color.green(c)) * t),
            (int) (Color.blue(c) + (Color.blue(with) - Color.blue(c)) * t));
    }

    // ---------- desenho ----------
    @Override
    protected void onSizeChanged(int w, int h, int ow, int oh) {
        bg.setShader(new LinearGradient(0, 0, w, h, new int[]{0xFF07090E, 0xFF121826, 0xFF0A0D14}, null, Shader.TileMode.CLAMP));
    }

    @Override
    protected void onDraw(Canvas c) {
        c.drawRect(0, 0, getWidth(), getHeight(), bg);
        int total = cols * rows, navSlot = total - 1, per = perPage(), pages = pageCount();

        c.save();
        c.translate(slide, 0);
        for (int i = 0; i < total; i++) {
            cell(i, r);
            float scale = 1f - (i == pressedSlot ? 0.09f * pressAmt : 0f);
            float flash = i == flashSlot ? flashAmt : 0f;
            c.save();
            c.scale(scale, scale, r.centerX(), r.centerY());
            if (i == navSlot) {
                drawNav(c, r, pages, flash);
            } else {
                int idx = page * per + i;
                if (idx < tiles.size()) drawTile(c, r, tiles.get(idx), flash);
                else drawEmpty(c, r);
            }
            c.restore();
        }
        c.restore();

        if (badges.length() > 0) {
            TextPaint bp = new TextPaint(Paint.ANTI_ALIAS_FLAG);
            bp.setColor(0xB3FFFFFF); bp.setTextSize(dp * 10); bp.setTextAlign(Paint.Align.RIGHT);
            c.drawText(badges, getWidth() - dp * 14, dp * 11, bp);
        }
        if (status != null) drawStatus(c);
    }

    private void drawEmpty(Canvas c, RectF b) {
        fill.setShader(null);
        fill.setColor(0x0DFFFFFF);
        fill.clearShadowLayer();
        c.drawRoundRect(b, dp * 18, dp * 18, fill);
    }

    private void drawTile(Canvas c, RectF b, Tile t, float flash) {
        float rad = dp * 18;
        // sombra
        fill.setShader(null);
        fill.setColor(mix(t.color, Color.BLACK, 0.5f));
        fill.setShadowLayer(dp * 8, 0, dp * 3, 0x88000000);
        c.drawRoundRect(b, rad, rad, fill);
        fill.clearShadowLayer();
        // corpo com degradê
        fill.setShader(new LinearGradient(b.left, b.top, b.right, b.bottom,
            mix(t.color, Color.WHITE, 0.22f), mix(t.color, Color.BLACK, 0.40f), Shader.TileMode.CLAMP));
        c.drawRoundRect(b, rad, rad, fill);
        // brilho na metade de cima
        fill.setShader(new LinearGradient(0, b.top, 0, b.bottom, new int[]{0x40FFFFFF, 0x00FFFFFF, 0x00000000},
            new float[]{0f, 0.55f, 1f}, Shader.TileMode.CLAMP));
        c.drawRoundRect(b, rad, rad, fill);
        fill.setShader(null);
        stroke.setColor(0x38FFFFFF);
        c.drawRoundRect(b, rad, rad, stroke);

        // conteúdo
        float labelSize = Math.min(b.height() * 0.15f, dp * 24);
        label.setTextSize(labelSize);
        float labelH = labelSize * 1.5f;
        float areaTop = b.top + dp * 10, areaBottom = b.bottom - labelH - dp * 6;
        float size = Math.max(dp * 16, Math.min(b.width() * 0.66f, areaBottom - areaTop));
        float cx = b.centerX(), cy = (areaTop + areaBottom) / 2f;
        if (t.bmp != null) {
            float bw = t.bmp.getWidth(), bh = t.bmp.getHeight();
            float k = Math.min(size / bw, size / bh);
            dst.set(cx - bw * k / 2, cy - bh * k / 2, cx + bw * k / 2, cy + bh * k / 2);
            c.drawBitmap(t.bmp, null, dst, bmpPaint);
        } else if (t.icon != null && t.icon.length() > 0) {
            emoji.setTextSize(size * 0.78f);
            Paint.FontMetrics fm = emoji.getFontMetrics();
            c.drawText(t.icon, cx, cy - (fm.ascent + fm.descent) / 2f, emoji);
        }
        CharSequence txt = TextUtils.ellipsize(t.label, label, b.width() - dp * 10, TextUtils.TruncateAt.END);
        c.drawText(txt, 0, txt.length(), cx, b.bottom - labelH * 0.38f, label);

        if (flash > 0f) {
            fill.setColor(Color.argb((int) (110 * flash), 255, 255, 255));
            c.drawRoundRect(b, rad, rad, fill);
        }
    }

    private void drawNav(Canvas c, RectF b, int pages, float flash) {
        float rad = dp * 18;
        fill.setShader(new LinearGradient(b.left, b.top, b.right, b.bottom, 0x40FFFFFF, 0x14FFFFFF, Shader.TileMode.CLAMP));
        c.drawRoundRect(b, rad, rad, fill);
        fill.setShader(null);
        stroke.setColor(pages > 1 ? 0x66FFFFFF : 0x22FFFFFF);
        c.drawRoundRect(b, rad, rad, stroke);

        float labelSize = Math.min(b.height() * 0.15f, dp * 20);
        label.setTextSize(labelSize);
        float labelH = labelSize * 1.5f;
        float areaTop = b.top + dp * 8, areaBottom = b.bottom - labelH - dp * 4;
        float s = Math.min(b.width() * 0.34f, (areaBottom - areaTop) * 0.5f);
        float cx = b.centerX(), cy = (areaTop + areaBottom) / 2f;
        Path p = new Path();
        p.moveTo(cx - s * 0.5f, cy - s); p.lineTo(cx + s * 0.5f, cy); p.lineTo(cx - s * 0.5f, cy + s);
        Paint ap = new Paint(Paint.ANTI_ALIAS_FLAG);
        ap.setStyle(Paint.Style.STROKE); ap.setStrokeCap(Paint.Cap.ROUND); ap.setStrokeJoin(Paint.Join.ROUND);
        ap.setStrokeWidth(dp * 4.5f); ap.setColor(pages > 1 ? Color.WHITE : 0x55FFFFFF);
        c.drawPath(p, ap);

        c.drawText("Aba " + (page + 1) + "/" + pages, cx, b.bottom - labelH * 0.38f, label);

        if (flash > 0f) {
            fill.setColor(Color.argb((int) (90 * flash), 255, 255, 255));
            c.drawRoundRect(b, rad, rad, fill);
        }
    }

    private void drawStatus(Canvas c) {
        TextPaint p = new TextPaint(Paint.ANTI_ALIAS_FLAG);
        p.setColor(Color.WHITE); p.setTextSize(dp * 13); p.setTextAlign(Paint.Align.CENTER);
        float w = p.measureText(status) + dp * 28, h = dp * 30;
        float cx = getWidth() / 2f, top = dp * 4;
        fill.setShader(null);
        fill.setColor(0xE6B91C1C);
        c.drawRoundRect(new RectF(cx - w / 2, top, cx + w / 2, top + h), h / 2, h / 2, fill);
        c.drawText(status, cx, top + h / 2 + dp * 4.5f, p);
    }

    // ---------- toque ----------
    private final Runnable longPress = new Runnable() {
        public void run() {
            if (pressedSlot == cols * rows - 1) { longFired = true; performHapticFeedback(HapticFeedbackConstants.LONG_PRESS); animatePress(false); if (listener != null) listener.onOpenSettings(); }
        }
    };

    @Override
    public boolean onTouchEvent(MotionEvent e) {
        switch (e.getAction()) {
            case MotionEvent.ACTION_DOWN:
                downX = e.getX(); downY = e.getY(); moved = false; longFired = false;
                pressedSlot = slotAt(downX, downY);
                if (pressedSlot >= 0) animatePress(true);
                postDelayed(longPress, 700);
                return true;
            case MotionEvent.ACTION_MOVE:
                if (!moved && (Math.abs(e.getX() - downX) > dp * 14 || Math.abs(e.getY() - downY) > dp * 14)) {
                    moved = true; removeCallbacks(longPress); animatePress(false);
                }
                return true;
            case MotionEvent.ACTION_UP: {
                removeCallbacks(longPress);
                float dx = e.getX() - downX;
                int slot = pressedSlot;
                animatePress(false);
                if (moved && Math.abs(dx) > dp * 70 && pageCount() > 1) {
                    changePage(dx < 0 ? 1 : -1);
                } else if (!moved && !longFired && slot >= 0 && slot == slotAt(e.getX(), e.getY())) {
                    activate(slot);
                }
                return true;
            }
            case MotionEvent.ACTION_CANCEL:
                removeCallbacks(longPress); animatePress(false);
                return true;
        }
        return super.onTouchEvent(e);
    }

    private void activate(int slot) {
        performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
        flash(slot);
        if (slot == cols * rows - 1) { changePage(1); return; }
        int idx = page * perPage() + slot;
        if (idx < tiles.size() && listener != null) listener.onPress(tiles.get(idx));
    }

    private void changePage(int d) {
        int pages = pageCount();
        page = (page + d + pages) % pages;
        if (slideAnim != null) slideAnim.cancel();
        slideAnim = ValueAnimator.ofFloat(d * getWidth() * 0.25f, 0f);
        slideAnim.setDuration(220);
        slideAnim.setInterpolator(new DecelerateInterpolator());
        slideAnim.addUpdateListener(new ValueAnimator.AnimatorUpdateListener() {
            public void onAnimationUpdate(ValueAnimator a) { slide = (Float) a.getAnimatedValue(); invalidate(); }
        });
        slideAnim.start();
    }

    private void animatePress(boolean down) {
        if (pressAnim != null) pressAnim.cancel();
        pressAnim = ValueAnimator.ofFloat(pressAmt, down ? 1f : 0f);
        pressAnim.setDuration(down ? 90 : 160);
        pressAnim.addUpdateListener(new ValueAnimator.AnimatorUpdateListener() {
            public void onAnimationUpdate(ValueAnimator a) { pressAmt = (Float) a.getAnimatedValue(); invalidate(); }
        });
        pressAnim.start();
    }

    private void flash(int slot) {
        flashSlot = slot;
        if (flashAnim != null) flashAnim.cancel();
        flashAnim = ValueAnimator.ofFloat(1f, 0f);
        flashAnim.setDuration(380);
        flashAnim.addUpdateListener(new ValueAnimator.AnimatorUpdateListener() {
            public void onAnimationUpdate(ValueAnimator a) { flashAmt = (Float) a.getAnimatedValue(); invalidate(); }
        });
        flashAnim.start();
    }
}
