using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace DeckPC
{
    /// <summary>
    /// Configura o OBS Studio sozinho: cria um perfil e uma coleção de cenas chamados "DeckPC"
    /// (não mexe nos seus) com a câmera do celular como "Fonte de navegador", e abre o OBS
    /// já com a câmera virtual ligada.
    /// </summary>
    public static class ObsSetup
    {
        public const string Name = "DeckPC";
        const string SourceName = "Câmera do celular";

        public static string FindExe()
        {
            foreach (var pf in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                var p = Path.Combine(Environment.GetFolderPath(pf), "obs-studio", "bin", "64bit", "obs64.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        // DECKPC_OBSDIR permite apontar para outra pasta (útil para testes)
        static string ObsDir => Environment.GetEnvironmentVariable("DECKPC_OBSDIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");

        public static bool IsRunning() => Process.GetProcessesByName("obs64").Length > 0;

        /// <summary>Fecha o OBS com educação (como se você clicasse no X) e espera até <paramref name="ms"/>.</summary>
        public static async Task<bool> CloseAsync(int ms = 20000)
        {
            foreach (var p in Process.GetProcessesByName("obs64"))
                try { p.CloseMainWindow(); } catch { }
            var t0 = Environment.TickCount64;
            while (IsRunning() && Environment.TickCount64 - t0 < ms) await Task.Delay(300);
            return !IsRunning();
        }

        static string CameraUrl(AppConfig cfg) =>
            "http://127.0.0.1:" + cfg.Port + "/camera?pin=" + Uri.EscapeDataString(cfg.Pin ?? "");

        /// <summary>Escreve o perfil e a coleção de cenas. O OBS precisa estar fechado.</summary>
        public static void Configure(AppConfig cfg)
        {
            var root = ObsDir;
            var profDir = Path.Combine(root, "basic", "profiles", Name);
            var scenesDir = Path.Combine(root, "basic", "scenes");
            Directory.CreateDirectory(profDir);
            Directory.CreateDirectory(scenesDir);

            // perfil: tela de 1280x720 a 30 fps (é o tamanho da câmera virtual)
            var ini = new StringBuilder();
            ini.AppendLine("[General]");
            ini.AppendLine("Name=" + Name);
            ini.AppendLine();
            ini.AppendLine("[Output]");
            ini.AppendLine("Mode=Simple");
            ini.AppendLine();
            ini.AppendLine("[Video]");
            ini.AppendLine("BaseCX=1280");
            ini.AppendLine("BaseCY=720");
            ini.AppendLine("OutputCX=1280");
            ini.AppendLine("OutputCY=720");
            ini.AppendLine("FPSType=0");
            ini.AppendLine("FPSCommon=30");
            ini.AppendLine("FPSInt=30");
            ini.AppendLine("FPSNum=30");
            ini.AppendLine("FPSDen=1");
            ini.AppendLine("ScaleType=bicubic");
            ini.AppendLine("ColorFormat=NV12");
            ini.AppendLine("ColorSpace=709");
            ini.AppendLine("ColorRange=Partial");
            ini.AppendLine();
            ini.AppendLine("[Audio]");
            ini.AppendLine("SampleRate=48000");
            ini.AppendLine("ChannelSetup=Stereo");
            File.WriteAllText(Path.Combine(profDir, "basic.ini"), ini.ToString(), new UTF8Encoding(false));

            // coleção de cenas: uma cena com a câmera ocupando a tela toda
            var srcUuid = Guid.NewGuid().ToString();
            var sceneUuid = Guid.NewGuid().ToString();

            Dictionary<string, object> Common(string name, string uuid, string id, Dictionary<string, object> settings) => new Dictionary<string, object>
            {
                ["name"] = name, ["uuid"] = uuid, ["id"] = id, ["versioned_id"] = id, ["settings"] = settings,
                ["mixers"] = 255, ["sync"] = 0, ["flags"] = 0, ["volume"] = 1.0, ["balance"] = 0.5,
                ["enabled"] = true, ["muted"] = false, ["push-to-mute"] = false, ["push-to-mute-delay"] = 0,
                ["push-to-talk"] = false, ["push-to-talk-delay"] = 0, ["hotkeys"] = new Dictionary<string, object>(),
                ["deinterlace_mode"] = 0, ["deinterlace_field_order"] = 0, ["monitoring_type"] = 0,
                ["private_settings"] = new Dictionary<string, object>()
            };

            var browser = Common(SourceName, srcUuid, "browser_source", new Dictionary<string, object>
            {
                ["url"] = CameraUrl(cfg), ["width"] = 1280, ["height"] = 720, ["fps"] = 30,
                ["css"] = "body { background-color: rgba(0, 0, 0, 1); margin: 0px auto; overflow: hidden; }",
                ["reroute_audio"] = false, ["shutdown"] = false, ["restart_when_active"] = false, ["is_local_file"] = false
            });

            var item = new Dictionary<string, object>
            {
                ["name"] = SourceName, ["source_uuid"] = srcUuid, ["visible"] = true, ["locked"] = false,
                ["rot"] = 0.0, ["pos"] = new Dictionary<string, object> { ["x"] = 0.0, ["y"] = 0.0 },
                ["scale"] = new Dictionary<string, object> { ["x"] = 1.0, ["y"] = 1.0 }, ["align"] = 5,
                ["bounds_type"] = 0, ["bounds_align"] = 0, ["bounds"] = new Dictionary<string, object> { ["x"] = 0.0, ["y"] = 0.0 },
                ["crop_left"] = 0, ["crop_top"] = 0, ["crop_right"] = 0, ["crop_bottom"] = 0,
                ["id"] = 1, ["group_item_backup"] = false, ["scale_filter"] = "disable", ["blend_method"] = "default", ["blend_type"] = "normal",
                ["show_transition"] = new Dictionary<string, object> { ["duration"] = 0 },
                ["hide_transition"] = new Dictionary<string, object> { ["duration"] = 0 },
                ["private_settings"] = new Dictionary<string, object>()
            };

            var scene = Common(Name, sceneUuid, "scene", new Dictionary<string, object>
            {
                ["id_counter"] = 1, ["custom_size"] = false, ["items"] = new List<object> { item }
            });

            var coll = new Dictionary<string, object>
            {
                ["current_scene"] = Name, ["current_program_scene"] = Name,
                ["scene_order"] = new List<object> { new Dictionary<string, object> { ["name"] = Name } },
                ["name"] = Name,
                ["sources"] = new List<object> { browser, scene },
                ["groups"] = new List<object>(), ["quick_transitions"] = new List<object>(), ["transitions"] = new List<object>(),
                ["saved_projectors"] = new List<object>(), ["current_transition"] = "Fade", ["transition_duration"] = 300,
                ["preview_locked"] = false, ["scaling_enabled"] = false, ["scaling_level"] = 0,
                ["scaling_off_x"] = 0.0, ["scaling_off_y"] = 0.0, ["modules"] = new Dictionary<string, object>(), ["version"] = 2
            };
            File.WriteAllText(Path.Combine(scenesDir, Name + ".json"),
                JsonSerializer.Serialize(coll, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

            // mesmo que o OBS seja aberto por um atalho comum: usa o perfil/cena DeckPC e liga a câmera virtual sozinho
            var userIni = Path.Combine(root, "user.ini");
            SetIni(userIni, "Basic", "Profile", Name);
            SetIni(userIni, "Basic", "ProfileDir", Name);
            SetIni(userIni, "Basic", "SceneCollection", Name);
            SetIni(userIni, "Basic", "SceneCollectionFile", Name + ".json");
            SetIni(userIni, "BasicWindow", "VirtualCamActive", "true");
        }

        /// <summary>Grava uma chave num .ini do OBS (cria a seção/arquivo se faltar). O OBS precisa estar fechado.</summary>
        static void SetIni(string file, string section, string key, string value)
        {
            var lines = File.Exists(file) ? new List<string>(File.ReadAllLines(file)) : new List<string>();
            int s = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (s < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                lines.Add("[" + section + "]"); lines.Add(key + "=" + value);
            }
            else
            {
                int end = lines.Count;
                for (int i = s + 1; i < lines.Count; i++) if (lines[i].TrimStart().StartsWith("[")) { end = i; break; }
                int k = -1;
                for (int i = s + 1; i < end; i++)
                    if (lines[i].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { k = i; break; }
                if (k >= 0) lines[k] = key + "=" + value;
                else
                {
                    int at = end; while (at > s + 1 && lines[at - 1].Trim().Length == 0) at--;
                    lines.Insert(at, key + "=" + value);
                }
            }
            File.WriteAllLines(file, lines, new UTF8Encoding(false));
        }

        /// <summary>Se o OBS não estiver aberto: configura e abre já com a câmera virtual ligada.</summary>
        public static void Launch(AppConfig cfg, bool toTray = false)
        {
            var exe = FindExe();
            if (exe == null) throw new FileNotFoundException("OBS Studio não encontrado.");
            if (IsRunning()) throw new InvalidOperationException("O OBS já está aberto.");
            Configure(cfg);
            var psi = new ProcessStartInfo(exe)
            {
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false,
                Arguments = "--profile \"" + Name + "\" --collection \"" + Name + "\" --startvirtualcam" + (toTray ? " --minimize-to-tray" : "") + " --disable-shutdown-check"
            };
            Process.Start(psi);
            Devices.Log("OBS: aberto com a câmera virtual (perfil/cena '" + Name + "')");
        }
    }
}
