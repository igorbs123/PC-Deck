using System;
using System.Windows.Forms;

namespace DeckPC
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            var cfg = AppConfig.Load();
            // uso interno/testes: só escreve a configuração do OBS e sai
            if (Array.IndexOf(args, "--obs-setup-only") >= 0) { ObsSetup.Configure(cfg); return; }
            var server = new DeckServer(cfg);
            try { server.StartAsync().GetAwaiter().GetResult(); }
            catch (Exception e)
            {
                MessageBox.Show("Não consegui abrir a porta " + cfg.Port + ":\n" + e.Message, "Deck PC");
                return;
            }
            // se você ligou "abrir o OBS sozinho", abre com a câmera virtual (só se o OBS ainda não estiver aberto)
            if (cfg.ObsAuto && cfg.CameraEnabled && ObsSetup.FindExe() != null && !ObsSetup.IsRunning())
                try { ObsSetup.Launch(cfg, true); } catch (Exception e) { Devices.Log("OBS: " + e.Message); }
            Application.Run(new MainForm(cfg, server, Array.IndexOf(args, "--tray") >= 0));
            server.StopAsync().GetAwaiter().GetResult();
        }
    }
}
