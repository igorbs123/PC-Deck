using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DeckPC
{
    public class Btn
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Label { get; set; } = "Novo";
        public string Icon { get; set; } = "⭐";
        public string Color { get; set; } = "#3b82f6";
        // Programa | Link | Teclas
        public string Type { get; set; } = "Programa";
        public string Target { get; set; } = "";
        public string Args { get; set; } = "";
        // imagem do ícone (arquivo dentro de %APPDATA%\DeckPC\icons) e versão p/ cache do celular
        public string IconFile { get; set; } = "";
        public string IconRev { get; set; } = "";
        public override string ToString() => Icon + "  " + Label;
    }

    public class AppConfig
    {
        public int Port { get; set; } = 8765;
        public string Pin { get; set; } = "";
        // dispositivos do celular (desligados por padrão; você liga no PC)
        public bool MicEnabled { get; set; } = false;
        public bool SpeakerEnabled { get; set; } = false;
        public bool CameraEnabled { get; set; } = false;
        public bool MicUseCable { get; set; } = true;         // usar o cabo virtual (CABLE Input) automaticamente, se existir
        public string MicOutDeviceId { get; set; } = "";      // onde tocar o microfone do celular (quando não usa o cabo)
        public string SpeakerSourceId { get; set; } = "";     // de onde capturar o som enviado ao celular
        public bool ObsAuto { get; set; } = false;            // abrir o OBS (câmera virtual ligada) junto com o Deck PC
        public int CamRotation { get; set; } = 0;
        public bool CamMirror { get; set; } = false;
        public int Cols { get; set; } = 3;
        public int Rows { get; set; } = 2;
        public List<Btn> Buttons { get; set; } = new List<Btn>();

        // DECKPC_DATA permite apontar para outra pasta de dados (útil para testes)
        static string DataDir => Environment.GetEnvironmentVariable("DECKPC_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeckPC");

        public static string IconDir => Path.Combine(DataDir, "icons");

        static string PathFile => Path.Combine(DataDir, "config.json");

        static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { WriteIndented = true };

        public static AppConfig Load()
        {
            AppConfig c = null;
            try { if (File.Exists(PathFile)) c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(PathFile)); } catch { }
            if (c == null)
            {
                c = new AppConfig();
                c.Buttons.Add(new Btn { Label = "YouTube", Icon = "▶️", Color = "#dc2626", Type = "Link", Target = "https://www.youtube.com" });
                c.Buttons.Add(new Btn { Label = "Bloco de notas", Icon = "📝", Color = "#475569", Type = "Programa", Target = "notepad.exe" });
                c.Buttons.Add(new Btn { Label = "Calculadora", Icon = "🧮", Color = "#0f766e", Type = "Programa", Target = "calc.exe" });
            }
            if (string.IsNullOrEmpty(c.Pin)) { c.Pin = new Random().Next(1000, 9999).ToString(); c.Save(); }
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathFile));
            File.WriteAllText(PathFile, JsonSerializer.Serialize(this, Opt));
        }
    }
}
