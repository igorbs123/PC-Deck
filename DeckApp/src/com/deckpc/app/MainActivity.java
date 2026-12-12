package com.deckpc.app;

import android.app.Activity;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

public class MainActivity extends Activity implements DeckView.Listener {
    private SharedPreferences prefs;
    private DeckView deck;
    private boolean deckMode = false;
    private volatile int pollGen = 0;           // incrementa para parar threads antigas
    private String addr = "", pin = "";
    private final Map<String, Object[]> iconCache = new HashMap<String, Object[]>(); // id -> {rev, Bitmap}
    private float dp;

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        dp = getResources().getDisplayMetrics().density;
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        setVolumeControlStream(android.media.AudioManager.STREAM_MUSIC); // botões de volume mexem no volume de mídia
        prefs = getSharedPreferences("deck", MODE_PRIVATE);
        addr = prefs.getString("addr", "");
        pin = prefs.getString("pin", "");
        if (addr.isEmpty() || pin.isEmpty()) showSetup(null); else showDeck();
    }

    @Override protected void onResume() { super.onResume(); if (deckMode) { startPolling(); startDevices(); } }
    @Override protected void onPause() { super.onPause(); pollGen++; stopDevices(); }
    @Override protected void onDestroy() { super.onDestroy(); stopDevices(); }

    // ---------------- microfone, alto-falante e câmera ----------------
    private MicStreamer micS;
    private SpeakerPlayer spkS;
    private CameraStreamer camS;
    private boolean askedPerm = false;
    private volatile boolean devMic, devSpk, devCam; // o PC permite?

    private boolean hasPerm(String p) {
        return android.os.Build.VERSION.SDK_INT < 23 || checkSelfPermission(p) == android.content.pm.PackageManager.PERMISSION_GRANTED;
    }

    private void stopDevices() {
        if (micS != null) { micS.stopNow(); micS = null; }
        if (spkS != null) { spkS.stopNow(); spkS = null; }
        if (camS != null) { camS.stopNow(); camS = null; }
    }

    private void startDevices() {
        stopDevices();
        boolean wantMic = prefs.getBoolean("mic", false), wantSpk = prefs.getBoolean("spk", false), wantCam = prefs.getBoolean("cam", false);
        List<String> need = new ArrayList<String>();
        if (wantMic && !hasPerm(android.Manifest.permission.RECORD_AUDIO)) need.add(android.Manifest.permission.RECORD_AUDIO);
        if (wantCam && !hasPerm(android.Manifest.permission.CAMERA)) need.add(android.Manifest.permission.CAMERA);
        if (!need.isEmpty() && !askedPerm && android.os.Build.VERSION.SDK_INT >= 23) {
            askedPerm = true;
            requestPermissions(need.toArray(new String[0]), 1);
            return;
        }
        String base = "http://" + addr;
        if (wantMic && hasPerm(android.Manifest.permission.RECORD_AUDIO)) { micS = new MicStreamer(base, pin); micS.start(); }
        if (wantSpk) { spkS = new SpeakerPlayer(base, pin); spkS.start(); }
        if (wantCam && hasPerm(android.Manifest.permission.CAMERA)) {
            int deg = getWindowManager().getDefaultDisplay().getRotation() * 90;
            camS = new CameraStreamer(base, pin, prefs.getBoolean("front", false), deg);
            camS.start();
        }
    }

    @Override
    public void onRequestPermissionsResult(int code, String[] perms, int[] results) {
        super.onRequestPermissionsResult(code, perms, results);
        if (deckMode) startDevices();
    }

    private String badgeText() {
        StringBuilder sb = new StringBuilder();
        if (micS != null) sb.append(micS.connected && devMic ? "● Mic  " : "○ Mic  ");
        if (spkS != null) sb.append(spkS.connected && devSpk ? "● Som  " : "○ Som  ");
        if (camS != null) sb.append(camS.connected && devCam ? "● Câmera" : "○ Câmera");
        return sb.toString().trim();
    }

    @Override
    public void onWindowFocusChanged(boolean focus) {
        super.onWindowFocusChanged(focus);
        if (focus && deckMode) hideBars();
    }

    private void hideBars() {
        getWindow().getDecorView().setSystemUiVisibility(
            View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_FULLSCREEN
            | View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
    }

    private int px(float v) { return (int) (v * dp); }

    private GradientDrawable round(int color, float radiusDp) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(color); g.setCornerRadius(px(radiusDp));
        return g;
    }

    // ---------------- tela de conexão ----------------
    private void showSetup(String error) {
        pollGen++;
        deckMode = false;
        stopDevices();
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_VISIBLE);

        ScrollView sv = new ScrollView(this);
        GradientDrawable bgd = new GradientDrawable(GradientDrawable.Orientation.TL_BR, new int[]{0xFF07090E, 0xFF151B2B});
        sv.setBackground(bgd);
        sv.setFillViewport(true);

        LinearLayout l = new LinearLayout(this);
        l.setOrientation(LinearLayout.VERTICAL);
        l.setGravity(Gravity.CENTER);
        l.setPadding(px(40), px(24), px(40), px(24));
        sv.addView(l, new ScrollView.LayoutParams(-1, -2));

        TextView t = new TextView(this);
        t.setText("Deck PC");
        t.setTextSize(30); t.setTextColor(Color.WHITE); t.setTypeface(null, 1); t.setGravity(Gravity.CENTER);
        l.addView(t);

        TextView h = new TextView(this);
        h.setText("Digite o endereço e o PIN mostrados no programa do PC.\nCabo USB: use localhost:8765");
        h.setTextColor(0xFF9CA3AF); h.setGravity(Gravity.CENTER); h.setPadding(0, px(8), 0, px(16));
        l.addView(h);

        if (error != null) {
            TextView e = new TextView(this);
            e.setText(error); e.setTextColor(0xFFF87171); e.setGravity(Gravity.CENTER); e.setPadding(0, 0, 0, px(10));
            l.addView(e);
        }

        final EditText inAddr = field("IP:porta  (ex.: 192.168.0.10:8765)", addr, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        final EditText inPin = field("PIN", pin, InputType.TYPE_CLASS_NUMBER);
        l.addView(inAddr, lp(px(380), px(52), 0, px(6)));
        l.addView(inPin, lp(px(380), px(52), 0, px(6)));

        TextView dh = new TextView(this);
        dh.setText("Dispositivos deste celular (o PC também precisa permitir)");
        dh.setTextColor(0xFF9CA3AF); dh.setPadding(0, px(12), 0, px(2));
        l.addView(dh, lp(px(380), -2, 0, 0));
        final CheckBox cMic = check("Microfone  →  PC", prefs.getBoolean("mic", false));
        final CheckBox cSpk = check("Alto-falante  ←  som do PC", prefs.getBoolean("spk", false));
        final CheckBox cCam = check("Câmera  →  PC", prefs.getBoolean("cam", false));
        final CheckBox cFront = check("Usar a câmera frontal (desmarcado = traseira)", prefs.getBoolean("front", false));
        l.addView(cMic, lp(px(380), -2, 0, 0));
        l.addView(cSpk, lp(px(380), -2, 0, 0));
        l.addView(cCam, lp(px(380), -2, 0, 0));
        l.addView(cFront, lp(px(380), -2, 0, 0));

        Button go = new Button(this);
        go.setText("Conectar"); go.setTextColor(Color.WHITE); go.setTextSize(16); go.setAllCaps(false);
        go.setBackground(round(0xFF3B82F6, 14));
        go.setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                String a = inAddr.getText().toString().trim();
                String p = inPin.getText().toString().trim();
                if (a.isEmpty() || p.isEmpty()) return;
                if (!a.contains(":")) a = a + ":8765";
                addr = a; pin = p;
                prefs.edit().putString("addr", a).putString("pin", p)
                    .putBoolean("mic", cMic.isChecked()).putBoolean("spk", cSpk.isChecked())
                    .putBoolean("cam", cCam.isChecked()).putBoolean("front", cFront.isChecked()).apply();
                askedPerm = false;
                showDeck();
            }
        });
        l.addView(go, lp(px(380), px(52), 0, px(14)));
        setContentView(sv);
    }

    private LinearLayout.LayoutParams lp(int w, int h, int mt, int mb) {
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, h);
        p.setMargins(0, mt, 0, mb);
        return p;
    }

    private CheckBox check(String text, boolean value) {
        CheckBox c = new CheckBox(this);
        c.setText(text); c.setTextColor(Color.WHITE); c.setChecked(value);
        return c;
    }

    private EditText field(String hint, String value, int type) {
        EditText e = new EditText(this);
        e.setText(value); e.setHint(hint);
        e.setTextColor(Color.WHITE); e.setHintTextColor(0xFF6B7280);
        e.setInputType(type); e.setSingleLine(true);
        e.setBackground(round(0xFF1F2937, 12));
        e.setPadding(px(16), 0, px(16), 0);
        return e;
    }

    // ---------------- tela do deck ----------------
    private void showDeck() {
        deckMode = true;
        deck = new DeckView(this);
        deck.setListener(this);
        deck.setStatus("Conectando...");
        setContentView(deck);
        hideBars();
        startPolling();
        startDevices();
    }

    @Override
    public void onOpenSettings() { showSetup(null); }

    @Override
    public void onPress(final DeckView.Tile t) {
        final String a = addr, p = pin;
        new Thread(new Runnable() {
            public void run() {
                try { Api.post("http://" + a + "/api/press/" + t.id, p); }
                catch (Exception e) { /* o polling mostra o status de conexão */ }
            }
        }).start();
    }

    private void startPolling() {
        final int gen = ++pollGen;
        final String a = addr, p = pin;
        new Thread(new Runnable() {
            public void run() {
                while (gen == pollGen) {
                    try {
                        String json = new String(Api.get("http://" + a + "/api/buttons", p), "UTF-8");
                        JSONObject o = new JSONObject(json);
                        JSONArray arr = o.getJSONArray("buttons");
                        final List<DeckView.Tile> list = new ArrayList<DeckView.Tile>();
                        for (int i = 0; i < arr.length(); i++) {
                            JSONObject j = arr.getJSONObject(i);
                            DeckView.Tile t = new DeckView.Tile();
                            t.id = j.getString("id");
                            t.label = j.optString("label", "");
                            t.icon = j.optString("icon", "");
                            t.rev = j.optString("iconRev", "");
                            try { t.color = Color.parseColor(j.optString("color", "#3b82f6")); } catch (Exception e) { t.color = 0xFF3B82F6; }
                            t.bmp = loadIcon(a, p, t);
                            list.add(t);
                        }
                        final int cols = o.optInt("cols", 3), rows = o.optInt("rows", 2);
                        JSONObject dv = o.optJSONObject("devices");
                        if (dv != null) { devMic = dv.optBoolean("mic"); devSpk = dv.optBoolean("speaker"); devCam = dv.optBoolean("camera"); }
                        runOnUiThread(new Runnable() {
                            public void run() {
                                if (gen != pollGen || deck == null) return;
                                deck.setData(cols, rows, list);
                                deck.setBadges(badgeText());
                                deck.setStatus(null);
                            }
                        });
                    } catch (Api.AuthException e) {
                        runOnUiThread(new Runnable() { public void run() { if (gen == pollGen) showSetup("PIN incorreto."); } });
                        return;
                    } catch (Exception e) {
                        runOnUiThread(new Runnable() { public void run() { if (gen == pollGen && deck != null) deck.setStatus("Sem conexão com o PC — tentando de novo..."); } });
                    }
                    try { Thread.sleep(3000); } catch (InterruptedException ie) { return; }
                }
            }
        }).start();
    }

    /** Baixa a imagem do ícone só quando a versão mudou. */
    private Bitmap loadIcon(String a, String p, DeckView.Tile t) {
        if (t.rev == null || t.rev.isEmpty()) { synchronized (iconCache) { iconCache.remove(t.id); } return null; }
        synchronized (iconCache) {
            Object[] c = iconCache.get(t.id);
            if (c != null && t.rev.equals(c[0])) return (Bitmap) c[1];
        }
        try {
            byte[] data = Api.get("http://" + a + "/api/icon/" + t.id, p);
            Bitmap bmp = BitmapFactory.decodeByteArray(data, 0, data.length);
            synchronized (iconCache) { iconCache.put(t.id, new Object[]{t.rev, bmp}); }
            return bmp;
        } catch (Exception e) { return null; }
    }

}
