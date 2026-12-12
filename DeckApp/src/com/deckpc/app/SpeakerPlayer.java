package com.deckpc.app;

import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioTrack;

import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/** Som do PC -> alto-falante do celular (PCM 16 bits, 44,1 kHz, estéreo). */
class SpeakerPlayer extends Streamer {
    SpeakerPlayer(String base, String pin) { super(base, pin); }

    @Override
    void session() throws Exception {
        HttpURLConnection c = (HttpURLConnection) new URL(base + "/api/speaker").openConnection();
        conn = c;
        c.setConnectTimeout(3000);
        c.setReadTimeout(0);
        c.setRequestProperty("X-Pin", pin);
        if (c.getResponseCode() != 200) throw new IOException("speaker " + c.getResponseCode());
        InputStream in = c.getInputStream();

        int min = AudioTrack.getMinBufferSize(44100, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT);
        // colchão de ~200 ms (múltiplo de 4 bytes/quadro): absorve oscilação da rede sem estalos
        final int prefill = (44100 / 10) * 4;                         // começa a tocar com ~100 ms já recebidos
        AudioTrack t = new AudioTrack(AudioManager.STREAM_MUSIC, 44100, AudioFormat.CHANNEL_OUT_STEREO,
            AudioFormat.ENCODING_PCM_16BIT, Math.max(min, (44100 / 5) * 4), AudioTrack.MODE_STREAM);
        try {
            connected = true;                                         // o servidor aceitou; quando o PC está mudo nada chega
            byte[] b = new byte[4096 + 4];
            int n, got = 0, carry = 0;
            boolean playing = false;
            while (!stop && (n = in.read(b, carry, 4096)) > 0) {
                int total = carry + n;
                int whole = total - (total & 3);                      // só quadros estéreo completos
                int off = 0;
                while (off < whole && !stop) { int w = t.write(b, off, whole - off); if (w <= 0) break; off += w; }
                carry = total - whole;                                // guarda o resto para a próxima leitura
                if (carry > 0) System.arraycopy(b, whole, b, 0, carry);
                if (!playing) { got += whole; if (got >= prefill) { t.play(); playing = true; } }
            }
        } finally {
            try { t.stop(); } catch (Exception e) { }
            t.release();
            try { c.disconnect(); } catch (Exception e) { }
        }
    }
}
