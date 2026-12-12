using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeckPC
{
    public class DeckServer
    {
        readonly AppConfig cfg;
        WebApplication app;
        public DeckServer(AppConfig c) { cfg = c; }

        public async Task StartAsync()
        {
            var b = WebApplication.CreateBuilder();
            b.Logging.ClearProviders();
            b.WebHost.UseUrls("http://0.0.0.0:" + cfg.Port);
            app = b.Build();

            string html;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("deck.html"))
            using (var r = new StreamReader(s)) html = r.ReadToEnd();

            app.MapGet("/", () => Results.Content(html, "text/html; charset=utf-8"));

            app.MapGet("/api/buttons", (HttpContext ctx) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                Btn[] list; lock (cfg) list = cfg.Buttons.ToArray();
                return Results.Json(new
                {
                    cols = Math.Max(1, cfg.Cols), rows = Math.Max(1, cfg.Rows),
                    devices = new { mic = cfg.MicEnabled, speaker = cfg.SpeakerEnabled, camera = cfg.CameraEnabled },
                    buttons = list.Select(x => new { x.Id, x.Label, x.Icon, x.Color, IconRev = string.IsNullOrEmpty(x.IconFile) ? "" : x.IconRev })
                });
            });

            app.MapGet("/api/icon/{id}", (HttpContext ctx, string id) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                Btn btn; lock (cfg) btn = cfg.Buttons.FirstOrDefault(x => x.Id == id);
                if (btn == null || string.IsNullOrEmpty(btn.IconFile)) return Results.NotFound();
                var p = Path.Combine(AppConfig.IconDir, Path.GetFileName(btn.IconFile));
                if (!File.Exists(p)) return Results.NotFound();
                return Results.File(p, "image/png");
            });

            app.MapPost("/api/press/{id}", (HttpContext ctx, string id) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                Btn btn; lock (cfg) btn = cfg.Buttons.FirstOrDefault(x => x.Id == id);
                if (btn == null) return Results.NotFound();
                try { Run(btn); return Results.Ok(); }
                catch (Exception e) { return Results.Problem(e.Message); }
            });

            // ---------- dispositivos do celular ----------
            app.MapPost("/api/mic", async (HttpContext ctx) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                if (!cfg.MicEnabled) return Results.StatusCode(403);
                OpenStream(ctx);
                try { await Devices.RunMic(ctx.Request.Body, cfg.MicOutDeviceId, cfg.MicUseCable, cfg.SpeakerSourceId, ctx.RequestAborted); }
                catch (OperationCanceledException) { }
                catch (Exception) { }
                return Results.Ok();
            });

            app.MapGet("/api/speaker", async (HttpContext ctx) =>
            {
                if (!Ok(ctx)) { ctx.Response.StatusCode = 401; return; }
                if (!cfg.SpeakerEnabled) { ctx.Response.StatusCode = 403; return; }
                OpenStream(ctx);
                ctx.Response.ContentType = "application/octet-stream";
                try { await Devices.RunSpeaker(ctx.Response.Body, cfg.SpeakerSourceId, cfg.MicEnabled && Devices.MicGoesToCable(cfg.MicUseCable, cfg.MicOutDeviceId), ctx.RequestAborted); }
                catch (OperationCanceledException) { }
                catch (Exception) { }
            });

            app.MapPost("/api/camera", async (HttpContext ctx) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                if (!cfg.CameraEnabled) return Results.StatusCode(403);
                OpenStream(ctx);
                var s = ctx.Request.Body; var ct = ctx.RequestAborted; var hdr = new byte[4];
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        if (!await ReadExact(s, hdr, 4, ct)) break;
                        int len = (hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
                        if (len <= 0 || len > 8000000) break;
                        var f = new byte[len];
                        if (!await ReadExact(s, f, len, ct)) break;
                        Devices.PushFrame(f, cfg);
                    }
                }
                catch (Exception) { }
                return Results.Ok();
            });

            app.MapGet("/api/log", (HttpContext ctx) =>
                Ok(ctx) ? Results.Text(Devices.LogText(), "text/plain; charset=utf-8") : Results.Unauthorized());

            // página só com a imagem da câmera, para usar como "Fonte de navegador" no OBS
            app.MapGet("/camera", (HttpContext ctx) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                var pin = System.Net.WebUtility.HtmlEncode(Uri.EscapeDataString(ctx.Request.Query["pin"].ToString()));
                var page = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Câmera</title></head>" +
                    "<body style=\"margin:0;background:#000;overflow:hidden\">" +
                    "<img src=\"/camera.mjpg?pin=" + pin + "\" style=\"width:100vw;height:100vh;object-fit:contain\"></body></html>";
                return Results.Content(page, "text/html; charset=utf-8");
            });

            app.MapGet("/camera.jpg", (HttpContext ctx) =>
            {
                if (!Ok(ctx)) return Results.Unauthorized();
                byte[] f; long q;
                if (!Devices.TryGetFrame(out f, out q)) return Results.NotFound();
                return Results.File(f, "image/jpeg");
            });

            app.MapGet("/camera.mjpg", async (HttpContext ctx) =>
            {
                if (!Ok(ctx)) { ctx.Response.StatusCode = 401; return; }
                ctx.Response.ContentType = "multipart/x-mixed-replace; boundary=frame";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                OpenStream(ctx);
                long seen = -1; var ct = ctx.RequestAborted;
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        byte[] f; long q;
                        if (Devices.TryGetFrame(out f, out q) && q != seen)
                        {
                            seen = q;
                            var head = System.Text.Encoding.ASCII.GetBytes("--frame\r\nContent-Type: image/jpeg\r\nContent-Length: " + f.Length + "\r\n\r\n");
                            await ctx.Response.Body.WriteAsync(head, 0, head.Length, ct);
                            await ctx.Response.Body.WriteAsync(f, 0, f.Length, ct);
                            await ctx.Response.Body.WriteAsync(new byte[] { 13, 10 }, 0, 2, ct);
                            await ctx.Response.Body.FlushAsync(ct);
                        }
                        await Task.Delay(30, ct);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception) { }
            });

            await app.StartAsync();
        }

        // fluxos longos: sem limite de tamanho e sem corte por taxa mínima de dados
        static void OpenStream(HttpContext ctx)
        {
            var mx = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (mx != null && !mx.IsReadOnly) mx.MaxRequestBodySize = null;
            var rq = ctx.Features.Get<IHttpMinRequestBodyDataRateFeature>();
            if (rq != null) rq.MinDataRate = null;
            var rs = ctx.Features.Get<IHttpMinResponseDataRateFeature>();
            if (rs != null) rs.MinDataRate = null;
        }

        static async Task<bool> ReadExact(Stream s, byte[] buf, int count, System.Threading.CancellationToken ct)
        {
            int got = 0;
            while (got < count)
            {
                int n = await s.ReadAsync(buf, got, count - got, ct);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        bool Ok(HttpContext ctx) =>
            ctx.Request.Headers["X-Pin"].ToString() == cfg.Pin || ctx.Request.Query["pin"].ToString() == cfg.Pin;

        public static void Run(Btn b)
        {
            if (string.IsNullOrWhiteSpace(b.Target)) return;
            if (b.Type == "Teclas")
            {
                // SendKeys precisa rodar numa thread de UI
                var t = new System.Threading.Thread(() => SendKeys.SendWait(b.Target));
                t.SetApartmentState(System.Threading.ApartmentState.STA);
                t.Start(); t.Join();
                return;
            }
            var psi = new ProcessStartInfo(b.Target) { UseShellExecute = true };
            if (!string.IsNullOrWhiteSpace(b.Args)) psi.Arguments = b.Args;
            Process.Start(psi);
        }

        public async Task StopAsync() { if (app != null) await app.StopAsync(); }
    }
}
