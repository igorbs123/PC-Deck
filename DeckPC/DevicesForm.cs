using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeckPC
{
    public class DevicesForm : Form
    {
        class Item
        {
            public string Id, Name;
            public override string ToString() => Name;
        }

        readonly AppConfig cfg;
        readonly Func<string> baseUrl;
        Label stMic, stSpk, stCam;
        Timer timer;
        PreviewForm preview;

        public DevicesForm(AppConfig c, Func<string> baseUrlProvider)
        {
            cfg = c; baseUrl = baseUrlProvider;
            Text = "Dispositivos do celular";
            Width = 640; Height = 600; MinimumSize = new Size(620, 560);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.5f);

            var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16), AutoScroll = true };
            Controls.Add(p);

            Label Head(string t) { var l = new Label { Text = t, AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(0, 12, 0, 4) }; p.Controls.Add(l); return l; }
            Label Note(string t) { var l = new Label { Text = t, AutoSize = true, MaximumSize = new Size(580, 0), ForeColor = Color.DimGray, Margin = new Padding(0, 0, 0, 4) }; p.Controls.Add(l); return l; }
            CheckBox Chk(string t, bool v, Action<bool> set) { var k = new CheckBox { Text = t, AutoSize = true, Checked = v }; k.CheckedChanged += (o, e) => { set(k.Checked); Save(); }; p.Controls.Add(k); return k; }
            ComboBox Combo(string current, bool withDefault, Action<string> set)
            {
                var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 560 };
                cb.Items.Add(new Item { Id = "", Name = "(padrão do Windows)" });
                int sel = 0;
                foreach (var d in Devices.RenderDevices())
                {
                    cb.Items.Add(new Item { Id = d.Key, Name = d.Value });
                    if (d.Key == current) sel = cb.Items.Count - 1;
                }
                cb.SelectedIndex = sel;
                cb.SelectedIndexChanged += (o, e) => { set(((Item)cb.SelectedItem).Id); Save(); };
                p.Controls.Add(cb); return cb;
            }

            Head("Microfone do celular  →  PC");
            Note("O áudio do microfone do celular toca na saída que você escolher. Para ele aparecer como microfone nos programas, escolha a entrada de um cabo de áudio virtual (por exemplo, VB-Cable).");
            Chk("Permitir o microfone do celular", cfg.MicEnabled, v => cfg.MicEnabled = v);
            ComboBox micCombo = null;
            var chkCable = Chk("Usar o cabo virtual automaticamente (recomendado)", cfg.MicUseCable, v => { cfg.MicUseCable = v; if (micCombo != null) micCombo.Enabled = !v; });
            p.Controls.Add(new Label { Text = "Ou escolha manualmente onde tocar:", AutoSize = true });
            micCombo = Combo(cfg.MicOutDeviceId, true, id => cfg.MicOutDeviceId = id);
            micCombo.Enabled = !cfg.MicUseCable;

            // microfone virtual: o Windows só mostra um "microfone" se existir um cabo de áudio virtual instalado
            var cableLabel = new Label { AutoSize = true, MaximumSize = new Size(580, 0), Margin = new Padding(0, 6, 0, 2) };
            var cableRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var bCableSite = new Button { Text = "Baixar o cabo virtual (abre o site oficial)", AutoSize = true };
            var bCableRescan = new Button { Text = "Procurar de novo", AutoSize = true };
            bCableSite.Click += (o, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://vb-audio.com/Cable/") { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show("Abra no navegador: https://vb-audio.com/Cable/\n" + ex.Message); }
            };
            Action refreshCable = () =>
            {
                var id = Devices.FindCableInputId();
                if (id != null)
                {
                    cableLabel.ForeColor = Color.ForestGreen;
                    cableLabel.Text = "Cabo virtual encontrado. O microfone do celular vai para ele automaticamente. Nos sites e programas, escolha \"CABLE Output\" como microfone.";
                    if (string.IsNullOrEmpty(cfg.MicOutDeviceId))
                        for (int i = 0; i < micCombo.Items.Count; i++)
                            if (((Item)micCombo.Items[i]).Id == id) { micCombo.SelectedIndex = i; break; }
                }
                else
                {
                    cableLabel.ForeColor = Color.Firebrick;
                    cableLabel.Text = "Cabo virtual não encontrado. Sem ele o Windows não mostra o celular como microfone (os sites dizem \"sem microfone\"). Instale o VB-Cable, reinicie o PC e clique em \"Procurar de novo\".";
                }
            };
            bCableRescan.Click += (o, e) => refreshCable();
            cableRow.Controls.Add(bCableSite); cableRow.Controls.Add(bCableRescan);
            p.Controls.Add(cableLabel); p.Controls.Add(cableRow);
            refreshCable();
            stMic = new Label { AutoSize = true, ForeColor = Color.DimGray }; p.Controls.Add(stMic);

            Head("Alto-falante do celular  ←  PC");
            Note("O som que está tocando no PC é enviado ao alto-falante do celular (o mesmo que você ouviria na saída escolhida abaixo).");
            Chk("Permitir enviar o som do PC ao celular", cfg.SpeakerEnabled, v => cfg.SpeakerEnabled = v);
            p.Controls.Add(new Label { Text = "Capturar o som de:", AutoSize = true });
            Combo(cfg.SpeakerSourceId, true, id => cfg.SpeakerSourceId = id);
            stSpk = new Label { AutoSize = true, ForeColor = Color.DimGray }; p.Controls.Add(stSpk);

            Head("Câmera do celular  →  PC");
            Note("A imagem aparece na prévia e fica disponível como vídeo MJPEG no endereço abaixo (use no OBS como fonte de navegador ou de mídia). Aparecer como webcam nos programas do Windows exige um driver de câmera virtual.");
            Chk("Permitir a câmera do celular", cfg.CameraEnabled, v => cfg.CameraEnabled = v);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.Add(new Label { Text = "Girar:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            var rot = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
            rot.Items.AddRange(new object[] { "0°", "90°", "180°", "270°" });
            rot.SelectedIndex = Math.Max(0, Math.Min(3, cfg.CamRotation / 90));
            rot.SelectedIndexChanged += (o, e) => { cfg.CamRotation = rot.SelectedIndex * 90; Save(); };
            row.Controls.Add(rot);
            var mir = new CheckBox { Text = "Espelhar", AutoSize = true, Checked = cfg.CamMirror, Margin = new Padding(12, 4, 0, 0) };
            mir.CheckedChanged += (o, e) => { cfg.CamMirror = mir.Checked; Save(); };
            row.Controls.Add(mir);
            var bPrev = new Button { Text = "Abrir prévia", AutoSize = true, Margin = new Padding(16, 0, 0, 0) };
            bPrev.Click += (o, e) => ShowPreview();
            row.Controls.Add(bPrev);
            p.Controls.Add(row);

            var urlRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var tUrl = new TextBox { ReadOnly = true, Width = 450 };
            tUrl.Text = SafeUrl();
            var bCopy = new Button { Text = "Copiar", AutoSize = true };
            bCopy.Click += (o, e) => { Clipboard.SetText(tUrl.Text); };
            urlRow.Controls.Add(tUrl); urlRow.Controls.Add(bCopy);
            p.Controls.Add(urlRow);
            stCam = new Label { AutoSize = true, ForeColor = Color.DimGray }; p.Controls.Add(stCam);

            // webcam virtual: o Windows só mostra uma "webcam" se existir uma câmera virtual (a do OBS Studio)
            var obsExe = ObsSetup.FindExe();
            var obsLabel = new Label { AutoSize = true, MaximumSize = new Size(580, 0), Margin = new Padding(0, 8, 0, 2) };
            var obsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var obsStatus = new Label { AutoSize = true, MaximumSize = new Size(580, 0), ForeColor = Color.DimGray };
            if (obsExe != null)
            {
                obsLabel.ForeColor = Color.ForestGreen;
                obsLabel.Text = "OBS Studio encontrado. O botão abaixo configura o OBS sozinho (cena com a câmera do celular + câmera virtual ligada). Depois, nos sites, escolha \"OBS Virtual Camera\".";
                var bObsAuto = new Button { Text = "Configurar o OBS automaticamente", AutoSize = true };
                bObsAuto.Click += async (o, e) =>
                {
                    bObsAuto.Enabled = false;
                    try
                    {
                        if (!cfg.CameraEnabled) { cfg.CameraEnabled = true; Save(); obsStatus.Text = "Liguei \"Permitir a câmera do celular\" para você. "; }
                        if (ObsSetup.IsRunning())
                        {
                            var r = MessageBox.Show(this, "Preciso fechar o OBS para configurá-lo e abri-lo de novo. Salve o que estiver fazendo nele.\n\nFechar o OBS agora?", "Configurar o OBS", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            if (r != DialogResult.Yes) { obsStatus.Text = "Cancelado."; return; }
                            obsStatus.Text = "Fechando o OBS...";
                            if (!await ObsSetup.CloseAsync()) { obsStatus.Text = "O OBS não fechou sozinho. Feche-o (X ou Arquivo > Sair) e clique de novo."; return; }
                        }
                        ObsSetup.Launch(cfg);
                        obsStatus.Text += "Pronto. O OBS abriu com a câmera virtual ligada (a cena \"DeckPC\" já tem a câmera do celular). Se não aparecer imagem, confira se o app do celular está com \"Câmera\" marcada.";
                        obsStatus.ForeColor = Color.ForestGreen;
                    }
                    catch (Exception ex) { obsStatus.ForeColor = Color.Firebrick; obsStatus.Text = "Não deu: " + ex.Message; }
                    finally { bObsAuto.Enabled = true; }
                };
                obsRow.Controls.Add(bObsAuto);
                var bObsOpen = new Button { Text = "Abrir o OBS", AutoSize = true };
                bObsOpen.Click += (o, e) =>
                {
                    if (ObsSetup.IsRunning()) { MessageBox.Show(this, "O OBS já está aberto. Se você não vê a janela, procure o ícone dele na bandeja (perto do relógio, na setinha ^) e dê dois cliques. Abrir outro OBS atrapalha a câmera virtual.", "Abrir o OBS"); return; }
                    try { if (!cfg.CameraEnabled) { cfg.CameraEnabled = true; Save(); } ObsSetup.Launch(cfg); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                };
                obsRow.Controls.Add(bObsOpen);
            }
            else
            {
                obsLabel.ForeColor = Color.Firebrick;
                obsLabel.Text = "OBS Studio não encontrado. Sem uma câmera virtual o Windows não mostra o celular como webcam (os sites dizem \"sem câmera\"). Instale o OBS Studio, feche e abra este programa, e use o botão de configurar.";
                var bObsSite = new Button { Text = "Baixar o OBS Studio (abre o site oficial)", AutoSize = true };
                bObsSite.Click += (o, e) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://obsproject.com/") { UseShellExecute = true }); }
                    catch (Exception ex) { MessageBox.Show("Abra no navegador: https://obsproject.com/\n" + ex.Message); }
                };
                obsRow.Controls.Add(bObsSite);
            }
            p.Controls.Add(obsLabel); p.Controls.Add(obsRow);
            if (obsExe != null) Chk("Abrir o OBS sozinho (câmera virtual ligada) quando o Deck PC iniciar", cfg.ObsAuto, v => cfg.ObsAuto = v);
            p.Controls.Add(obsStatus);

            timer = new Timer { Interval = 1000 };
            timer.Tick += (o, e) => UpdateStatus();
            timer.Start(); UpdateStatus();
        }

        string SafeUrl()
        {
            try { return baseUrl() + "/camera?pin=" + cfg.Pin; } catch { return "http://IP-DO-PC:" + cfg.Port + "/camera?pin=" + cfg.Pin; }
        }

        void Save() { lock (cfg) cfg.Save(); }

        void UpdateStatus()
        {
            stMic.Text = "Estado: " + (!cfg.MicEnabled ? "desligado" : Devices.MicClients > 0 ? "celular conectado" : "aguardando o celular");
            stSpk.Text = "Estado: " + (!cfg.SpeakerEnabled ? "desligado" : Devices.SpeakerClients > 0 ? "celular conectado" : "aguardando o celular");
            stCam.Text = "Estado: " + (!cfg.CameraEnabled ? "desligado" : Devices.CameraAgeSeconds < 2 ? "recebendo imagem" : "aguardando o celular");

            // aviso de eco: microfone e som do PC no mesmo cabo virtual = o celular ouve a própria voz
            bool echo = cfg.MicEnabled && cfg.SpeakerEnabled && Devices.MicGoesToCable(cfg.MicUseCable, cfg.MicOutDeviceId)
                        && Devices.SourceName(cfg.SpeakerSourceId).IndexOf("CABLE", StringComparison.OrdinalIgnoreCase) >= 0;
            if (echo)
            {
                stSpk.ForeColor = Color.Firebrick;
                stSpk.Text += "\nATENÇÃO: o som do PC está sendo capturado do cabo virtual, o mesmo do microfone. O celular vai ouvir a própria voz (eco). Deixe a saída padrão do Windows nas caixas ou no monitor (e não no cabo virtual) ou escolha outro dispositivo acima.";
            }
            else stSpk.ForeColor = Color.DimGray;
        }

        void ShowPreview()
        {
            if (preview == null || preview.IsDisposed) preview = new PreviewForm();
            preview.Show(); preview.Activate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop(); timer.Dispose();
            base.OnFormClosed(e);
        }
    }

    public class PreviewForm : Form
    {
        readonly PictureBox pb;
        readonly Timer t;
        long seen = -1;

        public PreviewForm()
        {
            Text = "Câmera do celular";
            Width = 720; Height = 560;
            StartPosition = FormStartPosition.CenterScreen;
            pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
            Controls.Add(pb);
            t = new Timer { Interval = 66 };
            t.Tick += (o, e) =>
            {
                byte[] f; long s;
                if (!Devices.TryGetFrame(out f, out s) || s == seen) return;
                seen = s;
                try
                {
                    using (var ms = new MemoryStream(f))
                    using (var img = Image.FromStream(ms))
                    {
                        var bmp = new Bitmap(img);
                        var old = pb.Image; pb.Image = bmp; if (old != null) old.Dispose();
                    }
                }
                catch { }
            };
            t.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            t.Stop(); t.Dispose();
            var old = pb.Image; pb.Image = null; if (old != null) old.Dispose();
            base.OnFormClosed(e);
        }
    }
}
