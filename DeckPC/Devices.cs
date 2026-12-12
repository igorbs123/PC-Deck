using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DeckPC
{
    /// <summary>Microfone, alto-falante e câmera do celular.</summary>
    public static class Devices
    {
        public static int MicClients, SpeakerClients;

        // registro curto em memória (também servido em /api/log) para diagnosticar falhas
        static readonly Queue<string> logBuf = new Queue<string>();
        public static void Log(string s)
        {
            lock (logBuf) { logBuf.Enqueue(DateTime.Now.ToString("HH:mm:ss ") + s); while (logBuf.Count > 300) logBuf.Dequeue(); }
        }
        public static string LogText() { lock (logBuf) return string.Join("\n", logBuf); }

        /// <summary>Tenta o dispositivo escolhido de várias formas e, se falhar, o padrão do Windows.</summary>
        static WasapiOut CreateOut(string id, IWaveProvider src, string tag)
        {
            var tries = new[]
            {
                new { Id = id, Event = true, Ms = 80 }, new { Id = id, Event = false, Ms = 200 },
                new { Id = "", Event = true, Ms = 80 }, new { Id = "", Event = false, Ms = 200 }
            };
            foreach (var t in tries)
            {
                WasapiOut wo = null;
                try
                {
                    var dev = GetRender(t.Id);
                    wo = new WasapiOut(dev, AudioClientShareMode.Shared, t.Event, t.Ms);
                    wo.Init(src);
                    Log(tag + ": saída '" + dev.FriendlyName + "' (evento=" + t.Event + ", " + t.Ms + " ms)");
                    return wo;
                }
                catch (Exception e)
                {
                    Log(tag + ": falhou com id='" + t.Id + "' evento=" + t.Event + ": " + e.Message);
                    if (wo != null) { try { wo.Dispose(); } catch { } }
                }
            }
            throw new InvalidOperationException("nenhuma saída de áudio funcionou");
        }

        // ---------- lista de dispositivos de áudio do Windows ----------
        public static List<KeyValuePair<string, string>> RenderDevices()
        {
            var list = new List<KeyValuePair<string, string>>();
            try
            {
                var en = new MMDeviceEnumerator();
                foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    list.Add(new KeyValuePair<string, string>(d.ID, d.FriendlyName));
            }
            catch { }
            return list;
        }

        /// <summary>Id da entrada do cabo virtual (VB-Cable "CABLE Input"), ou null se não estiver instalado.</summary>
        public static string FindCableInputId()
        {
            foreach (var d in RenderDevices())
                if (d.Value.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0) return d.Key;
            return null;
        }

        /// <summary>Nome do dispositivo que seria capturado (o escolhido, ou a saída padrão do Windows).</summary>
        public static string SourceName(string id)
        {
            try { return GetRender(id).FriendlyName; } catch { return ""; }
        }

        /// <summary>O microfone do celular está indo para um cabo virtual (VB-Cable)?</summary>
        public static bool MicGoesToCable(bool useCable, string outId)
        {
            if (useCable && FindCableInputId() != null) return true;
            return SourceName(outId).IndexOf("CABLE", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static MMDevice GetRender(string id)
        {
            var en = new MMDeviceEnumerator();
            if (!string.IsNullOrEmpty(id)) { try { return en.GetDevice(id); } catch { } }
            return en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }

        // ---------- microfone do celular -> saída escolhida no PC ----------
        public static async Task RunMic(Stream body, string outId, bool useCable, string speakerSourceId, CancellationToken ct)
        {
            Interlocked.Increment(ref MicClients);
            try
            {
                // Se o microfone tocar no mesmo dispositivo cujo som é enviado ao celular,
                // forma-se um ciclo (eco). Nesse caso o microfone fica mudo enquanto o som do PC está sendo enviado.
                // sem escolha manual: se o cabo virtual existir, o microfone do celular vai para ele automaticamente
                if (useCable || string.IsNullOrEmpty(outId)) outId = FindCableInputId() ?? outId ?? "";
                string outDev = GetRender(outId).ID, srcDev = GetRender(speakerSourceId).ID;
                bool sameDevice = outDev == srcDev;

                var buf = new BufferedWaveProvider(new WaveFormat(16000, 16, 1))
                { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1), ReadFully = true };
                ISampleProvider sp = new WdlResamplingSampleProvider(buf.ToSampleProvider(), 48000);
                sp = new MonoToStereoSampleProvider(sp);
                Log("microfone: celular conectado");
                using (var wo = CreateOut(outId, sp.ToWaveProvider(), "microfone"))
                {
                    wo.Play();
                    var b = new byte[4096]; int n;
                    while ((n = await body.ReadAsync(b, 0, b.Length, ct)) > 0)
                    {
                        if (sameDevice && SpeakerClients > 0) { buf.ClearBuffer(); continue; }
                        buf.AddSamples(b, 0, n);
                    }
                }
            }
            catch (Exception e) when (!(e is OperationCanceledException)) { Log("microfone: ERRO " + e); throw; }
            finally { Interlocked.Decrement(ref MicClients); Log("microfone: desconectado"); }
        }

        // ---------- som do PC -> alto-falante do celular (PCM 16 bits, 44,1 kHz, estéreo) ----------
        public static async Task RunSpeaker(Stream output, string sourceId, bool avoidCable, CancellationToken ct)
        {
            Interlocked.Increment(ref SpeakerClients);
            try
            {
                // Repete enquanto o celular estiver conectado: se a saída padrão do Windows mudar (e você não
                // fixou um dispositivo), recomeça a captura na nova saída em vez de ficar em silêncio na antiga.
                bool first = true;
                while (!ct.IsCancellationRequested)
                {
                MMDevice srcDev; bool follow = string.IsNullOrEmpty(sourceId);
                try { srcDev = GetRender(sourceId); }
                catch (Exception e) { Log("som: dispositivo escolhido indisponível (" + e.Message + "), usando o padrão"); srcDev = GetRender(""); follow = true; }
                // o microfone do celular entra no cabo virtual: capturar o cabo devolveria a própria voz (eco).
                // Então usa a saída padrão do Windows no lugar, se ela não for o cabo.
                if (avoidCable && srcDev.FriendlyName.IndexOf("CABLE", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    MMDevice def = null; try { def = GetRender(""); } catch { }
                    if (def != null && def.FriendlyName.IndexOf("CABLE", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        Log("som: '" + srcDev.FriendlyName + "' é o cabo do microfone (daria eco); usando '" + def.FriendlyName + "'");
                        srcDev = def; follow = true;
                    }
                    else Log("som: AVISO: o som do PC está no mesmo cabo do microfone; o celular vai ouvir a própria voz. Deixe a saída do Windows nas caixas ou no monitor, e não no cabo virtual.");
                }
                Log(first ? "som: celular conectado, capturando '" + srcDev.FriendlyName + "'"
                          : "som: a saída padrão do Windows mudou, capturando '" + srcDev.FriendlyName + "'");
                first = false;
                var en = new MMDeviceEnumerator(); long lastCheck = Environment.TickCount64;
                using (var cap = new WasapiLoopbackCapture(srcDev))
                {
                    var bp = new BufferedWaveProvider(cap.WaveFormat)
                    { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromMilliseconds(600), ReadFully = false };
                    cap.DataAvailable += (s, e) => bp.AddSamples(e.Buffer, 0, e.BytesRecorded);
                    cap.StartRecording();

                    ISampleProvider sp = bp.ToSampleProvider();
                    if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
                    else if (sp.WaveFormat.Channels > 2)
                    {
                        var m = new MultiplexingSampleProvider(new[] { sp }, 2);
                        m.ConnectInputToOutput(0, 0); m.ConnectInputToOutput(1, 1);
                        sp = m;
                    }
                    if (sp.WaveFormat.SampleRate != 44100) sp = new WdlResamplingSampleProvider(sp, 44100);
                    var wp = new SampleToWaveProvider16(sp);

                    // Nunca insere zeros no meio do som (isso soava como "clap"): manda só o que chegou de verdade.
                    // Quando não há som, simplesmente não envia nada; o celular fica em silêncio sozinho.
                    var buf = new byte[44100 / 10 * 4 + 4];         // até ~100 ms
                    int carry = 0;                                  // bytes sobrando de um quadro (4 bytes) incompleto
                    while (!ct.IsCancellationRequested)
                    {
                        if (follow && Environment.TickCount64 - lastCheck > 700)
                        {
                            lastCheck = Environment.TickCount64;
                            string nowId = null;
                            try { nowId = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; } catch { }
                            if (nowId != null && nowId != srcDev.ID) break;      // trocou a saída padrão: reabre na nova
                        }
                        // só se o celular ficar muito para trás (> 500 ms) descarta o atraso acumulado
                        if (bp.BufferedDuration.TotalMilliseconds > 500) { bp.ClearBuffer(); carry = 0; }
                        int got = wp.Read(buf, carry, buf.Length - 4 - carry);
                        int total = carry + got;
                        int whole = total - (total % 4);             // só quadros estéreo completos (L+R)
                        if (whole > 0)
                        {
                            await output.WriteAsync(buf, 0, whole, ct);
                            carry = total - whole;
                            if (carry > 0) Buffer.BlockCopy(buf, whole, buf, 0, carry);
                        }
                        else { carry = total; }
                        if (got == 0) await Task.Delay(4, ct);       // sem dados novos: espera um pouco
                    }
                }
                }
            }
            catch (Exception e) when (!(e is OperationCanceledException)) { Log("som: ERRO " + e); throw; }
            finally { Interlocked.Decrement(ref SpeakerClients); Log("som: desconectado"); }
        }

        // ---------- câmera do celular ----------
        static readonly object camLock = new object();
        static byte[] camFrame; static long camSeq; static DateTime camAt = DateTime.MinValue;

        public static double CameraAgeSeconds { get { lock (camLock) return (DateTime.UtcNow - camAt).TotalSeconds; } }

        public static bool TryGetFrame(out byte[] frame, out long seq)
        {
            lock (camLock) { frame = camFrame; seq = camSeq; return camFrame != null; }
        }

        public static void PushFrame(byte[] jpeg, AppConfig cfg)
        {
            int rot; bool mir; lock (cfg) { rot = cfg.CamRotation; mir = cfg.CamMirror; }
            if (rot != 0 || mir) jpeg = Transform(jpeg, rot, mir);
            lock (camLock) { camFrame = jpeg; camSeq++; camAt = DateTime.UtcNow; }
        }

        static byte[] Transform(byte[] j, int rot, bool mirror)
        {
            try
            {
                using (var ms = new MemoryStream(j))
                using (var img = Image.FromStream(ms))
                {
                    if (rot == 90) img.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    else if (rot == 180) img.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    else if (rot == 270) img.RotateFlip(RotateFlipType.Rotate270FlipNone);
                    if (mirror) img.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    using (var o = new MemoryStream()) { img.Save(o, ImageFormat.Jpeg); return o.ToArray(); }
                }
            }
            catch { return j; }
        }
    }
}
