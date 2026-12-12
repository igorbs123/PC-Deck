package com.deckpc.app;

import java.io.IOException;
import java.net.HttpURLConnection;
import java.net.URL;

/** Base dos fluxos (microfone, alto-falante, câmera): tenta conectar de novo sozinho se cair. */
abstract class Streamer implements Runnable {
    final String base, pin;
    volatile boolean stop, connected;
    volatile HttpURLConnection conn;
    private Thread th;

    Streamer(String base, String pin) { this.base = base; this.pin = pin; }

    void start() { th = new Thread(this); th.setDaemon(true); th.start(); }

    void stopNow() {
        stop = true; connected = false;
        HttpURLConnection c = conn;
        if (c != null) { try { c.disconnect(); } catch (Exception e) { } }
        if (th != null) th.interrupt();
    }

    @Override
    public void run() {
        while (!stop) {
            try { session(); } catch (Throwable e) {
                android.util.Log.w("DeckPC", getClass().getSimpleName() + ": " + e);
            }
            connected = false;
            if (stop) break;
            try { Thread.sleep(3000); } catch (InterruptedException ie) { return; }
        }
    }

    abstract void session() throws Exception;

    /** POST com corpo contínuo (chunked). */
    HttpURLConnection openPost(String path) throws IOException {
        HttpURLConnection c = (HttpURLConnection) new URL(base + path).openConnection();
        c.setRequestMethod("POST");
        c.setDoOutput(true);
        c.setChunkedStreamingMode(0);
        c.setConnectTimeout(3000);
        c.setRequestProperty("X-Pin", pin);
        conn = c;
        return c;
    }
}
