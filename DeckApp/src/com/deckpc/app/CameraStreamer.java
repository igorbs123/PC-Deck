package com.deckpc.app;

import android.graphics.ImageFormat;
import android.graphics.Rect;
import android.graphics.SurfaceTexture;
import android.graphics.YuvImage;
import android.hardware.Camera;

import java.io.ByteArrayOutputStream;
import java.io.OutputStream;
import java.util.List;

/** Câmera do celular -> PC: quadros JPEG com prefixo de 4 bytes (tamanho). */
class CameraStreamer extends Streamer {
    private final boolean front;
    private final int displayDegrees;
    private final Object lock = new Object();
    private byte[] frame;
    private volatile boolean camError;

    CameraStreamer(String base, String pin, boolean front, int displayDegrees) {
        super(base, pin);
        this.front = front; this.displayDegrees = displayDegrees;
    }

    private int findCamera() {
        Camera.CameraInfo ci = new Camera.CameraInfo();
        int want = front ? Camera.CameraInfo.CAMERA_FACING_FRONT : Camera.CameraInfo.CAMERA_FACING_BACK;
        for (int i = 0; i < Camera.getNumberOfCameras(); i++) {
            Camera.getCameraInfo(i, ci);
            if (ci.facing == want) return i;
        }
        return 0;
    }

    @Override
    void session() throws Exception {
        Camera cam = null;
        try {
            int id = findCamera();
            Camera.CameraInfo info = new Camera.CameraInfo();
            Camera.getCameraInfo(id, info);
            cam = Camera.open(id);

            Camera.Parameters p = cam.getParameters();
            List<Camera.Size> sizes = p.getSupportedPreviewSizes();
            Camera.Size best = sizes.get(0);
            for (Camera.Size s : sizes)
                if (Math.abs(s.width * s.height - 640 * 480) < Math.abs(best.width * best.height - 640 * 480)) best = s;
            p.setPreviewSize(best.width, best.height);
            p.setPreviewFormat(ImageFormat.NV21);
            // câmeras frontais costumam não ter foco automático: só pede se existir
            List<String> focus = p.getSupportedFocusModes();
            if (focus != null && focus.contains(Camera.Parameters.FOCUS_MODE_CONTINUOUS_VIDEO))
                p.setFocusMode(Camera.Parameters.FOCUS_MODE_CONTINUOUS_VIDEO);
            try {
                cam.setParameters(p);
            } catch (RuntimeException e) {
                // última tentativa só com o tamanho/formato
                Camera.Parameters q = cam.getParameters();
                q.setPreviewSize(best.width, best.height);
                cam.setParameters(q);
            }
            final int w = best.width, h = best.height;

            attachPreview(cam, w, h);
            // se o Android tirar a câmera de nós (outro app, servidor da câmera caiu...), recomeça sozinho
            cam.setErrorCallback(new Camera.ErrorCallback() {
                public void onError(int error, Camera c) {
                    android.util.Log.w("DeckPC", "CameraStreamer: erro da câmera " + error + ", reiniciando");
                    synchronized (lock) { camError = true; lock.notifyAll(); }
                }
            });
            camError = false;
            cam.setPreviewCallback(new Camera.PreviewCallback() {
                public void onPreviewFrame(byte[] data, Camera c) {
                    synchronized (lock) { frame = data.clone(); lock.notifyAll(); }
                }
            });
            cam.startPreview();

            int rot = front ? (info.orientation + displayDegrees) % 360
                            : (info.orientation - displayDegrees + 360) % 360;
            int nw = (rot % 180 == 0) ? w : h, nh = (rot % 180 == 0) ? h : w;

            OutputStream os = openPost("/api/camera").getOutputStream();
            ByteArrayOutputStream baos = new ByteArrayOutputStream(64 * 1024);
            boolean first = true;
            long lastFrame = System.currentTimeMillis();
            while (!stop) {
                byte[] f;
                synchronized (lock) {
                    if (frame == null && !stop && !camError) lock.wait(500);
                    f = frame; frame = null;
                }
                if (camError) throw new java.io.IOException("câmera com erro");
                if (f == null) {
                    // sem quadros por 6 s = câmera parada: reinicia a sessão (reabre a câmera e a conexão)
                    if (System.currentTimeMillis() - lastFrame > 6000) throw new java.io.IOException("câmera sem quadros");
                    continue;
                }
                lastFrame = System.currentTimeMillis();
                byte[] r = rotate(f, w, h, rot);
                baos.reset();
                new YuvImage(r, ImageFormat.NV21, nw, nh, null).compressToJpeg(new Rect(0, 0, nw, nh), 60, baos);
                byte[] j = baos.toByteArray();
                os.write(new byte[]{(byte) (j.length >>> 24), (byte) (j.length >>> 16), (byte) (j.length >>> 8), (byte) j.length});
                os.write(j);
                os.flush();
                if (first) { connected = true; first = false; }
            }
        } finally {
            if (cam != null) {
                try { cam.setPreviewCallback(null); cam.stopPreview(); } catch (Exception e) { }
                cam.release();
            }
            try { if (conn != null) conn.disconnect(); } catch (Exception e) { }
        }
    }

    private SurfaceTexture texture; // mantido vivo enquanto a câmera roda

    /** Algumas câmeras (LG) recusam certos SurfaceTexture: tenta variações até uma funcionar. */
    private void attachPreview(Camera cam, int w, int h) throws java.io.IOException {
        java.io.IOException last = null;
        for (int attempt = 0; attempt < 3; attempt++) {
            try {
                SurfaceTexture st;
                if (attempt == 0) st = new SurfaceTexture(0);
                else if (attempt == 1) st = new SurfaceTexture(10);
                else if (android.os.Build.VERSION.SDK_INT >= 26) st = new SurfaceTexture(false);
                else break;
                st.setDefaultBufferSize(w, h);
                cam.setPreviewTexture(st);
                texture = st;
                return;
            } catch (java.io.IOException e) {
                last = e;
                android.util.Log.w("DeckPC", "setPreviewTexture tentativa " + attempt + " falhou: " + e);
            }
        }
        throw last != null ? last : new java.io.IOException("sem SurfaceTexture");
    }

    /** Gira um quadro NV21 no sentido horário (0, 90, 180 ou 270 graus). */
    static byte[] rotate(byte[] in, int w, int h, int deg) {
        if (deg == 0) return in;
        byte[] out = new byte[in.length];
        int fs = w * h;
        if (deg == 180) {
            for (int i = 0; i < fs; i++) out[fs - 1 - i] = in[i];
            int cs = fs / 2;
            for (int i = 0; i < cs; i += 2) {
                out[fs + cs - 2 - i] = in[fs + i];
                out[fs + cs - 1 - i] = in[fs + i + 1];
            }
            return out;
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) {
                int d = (deg == 90) ? x * h + (h - 1 - y) : (w - 1 - x) * h + y;
                out[d] = in[y * w + x];
            }
        int cw = w / 2, ch = h / 2;
        for (int cy = 0; cy < ch; cy++)
            for (int cx = 0; cx < cw; cx++) {
                int s = fs + (cy * cw + cx) * 2;
                int d = (deg == 90) ? fs + (cx * ch + (ch - 1 - cy)) * 2 : fs + ((cw - 1 - cx) * ch + cy) * 2;
                out[d] = in[s]; out[d + 1] = in[s + 1];
            }
        return out;
    }
}
