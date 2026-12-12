package com.deckpc.app;

import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;

import java.io.IOException;
import java.io.OutputStream;

/** Microfone do celular -> PC (PCM 16 bits, 16 kHz, mono). */
class MicStreamer extends Streamer {
    MicStreamer(String base, String pin) { super(base, pin); }

    @Override
    void session() throws Exception {
        int min = AudioRecord.getMinBufferSize(16000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
        // VOICE_COMMUNICATION liga o cancelamento de eco do Android (evita captar o próprio alto-falante)
        AudioRecord rec = new AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION, 16000,
            AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, Math.max(min, 3200) * 2);
        try {
            if (rec.getState() != AudioRecord.STATE_INITIALIZED) throw new IOException("mic");
            try {
                if (android.media.audiofx.AcousticEchoCanceler.isAvailable())
                    android.media.audiofx.AcousticEchoCanceler.create(rec.getAudioSessionId()).setEnabled(true);
                if (android.media.audiofx.NoiseSuppressor.isAvailable())
                    android.media.audiofx.NoiseSuppressor.create(rec.getAudioSessionId()).setEnabled(true);
            } catch (Throwable t) { }
            OutputStream os = openPost("/api/mic").getOutputStream();
            rec.startRecording();
            byte[] b = new byte[3200]; // 100 ms
            boolean first = true;
            while (!stop) {
                int n = rec.read(b, 0, b.length);
                if (n <= 0) break;
                os.write(b, 0, n);
                os.flush();
                if (first) { connected = true; first = false; }
            }
        } finally {
            try { rec.stop(); } catch (Exception e) { }
            rec.release();
            try { if (conn != null) conn.disconnect(); } catch (Exception e) { }
        }
    }
}
