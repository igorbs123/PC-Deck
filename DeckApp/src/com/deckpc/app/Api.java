package com.deckpc.app;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/** Chamadas HTTP simples ao servidor do PC. */
final class Api {
    static class AuthException extends IOException {
        AuthException() { super("PIN incorreto"); }
    }

    private static HttpURLConnection open(String url, String pin, String method) throws IOException {
        HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(3000);
        c.setReadTimeout(5000);
        c.setRequestMethod(method);
        c.setRequestProperty("X-Pin", pin);
        if ("POST".equals(method)) { c.setDoOutput(true); c.setFixedLengthStreamingMode(0); }
        return c;
    }

    static byte[] get(String url, String pin) throws IOException {
        HttpURLConnection c = open(url, pin, "GET");
        try {
            int code = c.getResponseCode();
            if (code == 401) throw new AuthException();
            if (code != 200) throw new IOException("HTTP " + code);
            InputStream in = c.getInputStream();
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            return out.toByteArray();
        } finally { c.disconnect(); }
    }

    static void post(String url, String pin) throws IOException {
        HttpURLConnection c = open(url, pin, "POST");
        try {
            c.getOutputStream().close();
            int code = c.getResponseCode();
            if (code == 401) throw new AuthException();
        } finally { c.disconnect(); }
    }
}
