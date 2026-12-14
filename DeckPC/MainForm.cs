using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace DeckPC
{
    public class MainForm : Form
    {
        readonly AppConfig cfg;
        readonly DeckServer server;
        ListBox list;
        TextBox tLabel, tIcon, tTarget, tArgs;
        ComboBox cType;
        Button bColor;
        Label info, status;
        bool loading;

        public MainForm(AppConfig c, DeckServer s, bool hidden)
        {
            cfg = c; server = s; startHidden = hidden;
            Text = "Deck PC";
            Width = 800; Height = 670; MinimumSize = new Size(760, 630);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            info = new Label { Dock = DockStyle.Top, Height = 100, Padding = new Padding(10, 8, 10, 0), Font = new Font("Segoe UI", 10f) };
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 74, Padding = new Padding(8, 4, 0, 0) };
            var bUsb = new Button { Text = "Conectar via cabo USB (adb)", AutoSize = true };
            var bCopy = new Button { Text = "Copiar endereço", AutoSize = true };
            var bPin = new Button { Text = "Novo PIN", AutoSize = true };
            bUsb.Click += (o, e) => Usb();
            bCopy.Click += (o, e) => { Clipboard.SetText(Urls().First()); status.Text = "Endereço copiado."; };
            var bDev = new Button { Text = "Dispositivos do celular...", AutoSize = true };
            bDev.Click += (o, e) => { using (var f = new DevicesForm(cfg, () => Urls().First())) f.ShowDialog(this); };
            bPin.Click += (o, e) => { cfg.Pin = new Random().Next(1000, 9999).ToString(); cfg.Save(); RefreshInfo(); };
            var chkAuto = new CheckBox { Text = "Iniciar com o Windows (na bandeja)", AutoSize = true, Margin = new Padding(12, 8, 0, 0) };
            try { chkAuto.Checked = AutoStartOn(); } catch { }
            chkAuto.CheckedChanged += (o, e) =>
            {
                try { SetAutoStart(chkAuto.Checked); status.Text = chkAuto.Checked ? "Vai iniciar junto com o Windows." : "Início automático desligado."; }
                catch (Exception ex) { MessageBox.Show("Não consegui alterar: " + ex.Message); }
            };
            var nCols = new NumericUpDown { Minimum = 2, Maximum = 10, Value = Math.Min(10, Math.Max(2, cfg.Cols)), Width = 45 };
            var nRows = new NumericUpDown { Minimum = 1, Maximum = 6, Value = Math.Min(6, Math.Max(1, cfg.Rows)), Width = 45 };
            nCols.ValueChanged += (o, e) => { cfg.Cols = (int)nCols.Value; Persist(); };
            nRows.ValueChanged += (o, e) => { cfg.Rows = (int)nRows.Value; Persist(); };
            top.Controls.AddRange(new Control[] { bUsb, bCopy, bPin, bDev,
                new Label { Text = "Colunas", AutoSize = true, Margin = new Padding(12, 9, 0, 0) }, nCols,
                new Label { Text = "Linhas", AutoSize = true, Margin = new Padding(6, 9, 0, 0) }, nRows, chkAuto });
            InitTray();

            status = new Label { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(10, 3, 0, 0), ForeColor = Color.DimGray };

            list = new ListBox { Dock = DockStyle.Left, Width = 240, Font = new Font("Segoe UI Emoji", 11f), IntegralHeight = false };
            // Atualizar o texto de um item (list.Items[i] = b) desmarca a seleção por um instante;
            // sem o "loading", os campos seriam desativados e o cursor sairia da caixa a cada letra.
            list.SelectedIndexChanged += (o, e) => { if (!loading) LoadSel(); };

            var listBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, Width = 240 };
            var left = new Panel { Dock = DockStyle.Left, Width = 240 };
            Button Mk(string t, EventHandler h) { var b = new Button { Text = t, AutoSize = true }; b.Click += h; listBtns.Controls.Add(b); return b; }
            Mk("+ Novo", (o, e) => { var b = new Btn(); cfg.Buttons.Add(b); Rebuild(b); Persist(); });
            Mk("Remover", (o, e) => { var b = Sel(); if (b == null) return; cfg.Buttons.Remove(b); Rebuild(null); Persist(); });
            Mk("▲", (o, e) => MoveSel(-1));
            Mk("▼", (o, e) => MoveSel(1));
            left.Controls.Add(list); left.Controls.Add(listBtns);

            var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14), AutoScroll = true };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            void Row(string l, Control c) { form.RowCount++; form.Controls.Add(new Label { Text = l, AutoSize = true, Margin = new Padding(0, 8, 0, 0) }); c.Dock = DockStyle.Top; c.Margin = new Padding(3, 4, 3, 4); form.Controls.Add(c); }
            tLabel = new TextBox(); tIcon = new TextBox { Font = new Font("Segoe UI Emoji", 12f) };
            cType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            cType.Items.AddRange(new object[] { "Programa", "Link", "Teclas" });
            tTarget = new TextBox(); tArgs = new TextBox();
            bColor = new Button { Text = "Escolher cor", FlatStyle = FlatStyle.Flat };
            var bBrowse = new Button { Text = "Procurar .exe...", AutoSize = true };
            var bTest = new Button { Text = "Testar no PC", AutoSize = true };
            picIcon = new PictureBox { Width = 72, Height = 72, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(30, 30, 36), AllowDrop = true };
            var bImg = new Button { Text = "Escolher imagem...", AutoSize = true };
            var bImgDel = new Button { Text = "Remover imagem", AutoSize = true };
            var imgPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            imgPanel.Controls.AddRange(new Control[] { picIcon, bImg, bImgDel });
            bImg.Click += (o, e) =>
            {
                using (var d = new OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos|*.*" })
                    if (d.ShowDialog() == DialogResult.OK) SetImage(d.FileName);
            };
            bImgDel.Click += (o, e) => ClearImage();
            picIcon.DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            picIcon.DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) SetImage(f[0]); };
            Row("Nome", tLabel); Row("Imagem do ícone", imgPanel); Row("Emoji (reserva)", tIcon); Row("Cor", bColor); Row("Tipo", cType);
            Row("Alvo", tTarget); Row("Argumentos", tArgs);
            form.RowCount++; form.Controls.Add(new Label()); var fp = new FlowLayoutPanel { AutoSize = true }; fp.Controls.AddRange(new Control[] { bBrowse, bTest }); form.Controls.Add(fp);
            var hint = new Label
            {
                AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = Color.DimGray,
                Text = "Programa: caminho do .exe (ex.: C:\\...\\app.exe).\nLink: site ou protocolo (https://..., steam://open/main).\nTeclas: atalho no formato SendKeys (ex.: ^c = Ctrl+C, %{TAB} = Alt+Tab, {F5})."
            };
            form.RowCount++; form.Controls.Add(new Label()); form.Controls.Add(hint);

            foreach (var t in new[] { tLabel, tIcon, tTarget, tArgs }) t.TextChanged += (o, e) => Apply();
            cType.SelectedIndexChanged += (o, e) => Apply();
            bColor.Click += (o, e) =>
            {
                var b = Sel(); if (b == null) return;
                using (var d = new ColorDialog { Color = ColorTranslator.FromHtml(b.Color), FullOpen = true })
                    if (d.ShowDialog() == DialogResult.OK) { b.Color = ColorTranslator.ToHtml(d.Color); Apply(); LoadSel(); }
            };
            bBrowse.Click += (o, e) =>
            {
                using (var d = new OpenFileDialog { Filter = "Programas|*.exe;*.lnk;*.bat|Todos|*.*" })
                    if (d.ShowDialog() == DialogResult.OK) { cType.SelectedItem = "Programa"; tTarget.Text = d.FileName; }
            };
            bTest.Click += (o, e) => { var b = Sel(); if (b == null) return; try { DeckServer.Run(b); } catch (Exception ex) { MessageBox.Show(ex.Message); } };

            Controls.Add(form); Controls.Add(left); Controls.Add(status); Controls.Add(top); Controls.Add(info);
            Rebuild(null); RefreshInfo();
            status.Text = "Alterações são salvas automaticamente e aparecem no celular em até 5 segundos.";
        }

        PictureBox picIcon;

        static Bitmap LoadBitmap(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var img = Image.FromStream(fs)) return new Bitmap(img);
        }

        void SetImage(string path)
        {
            var b = Sel(); if (b == null) return;
            try
            {
                using (var src = LoadBitmap(path))
                {
                    double s = Math.Min(1.0, 256.0 / Math.Max(src.Width, src.Height));
                    int w = Math.Max(1, (int)(src.Width * s)), h = Math.Max(1, (int)(src.Height * s));
                    using (var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(dst))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(src, 0, 0, w, h);
                        }
                        Directory.CreateDirectory(AppConfig.IconDir);
                        dst.Save(Path.Combine(AppConfig.IconDir, b.Id + ".png"), ImageFormat.Png);
                    }
                }
                b.IconFile = b.Id + ".png"; b.IconRev = DateTime.UtcNow.Ticks.ToString();
                Persist(); LoadSel();
                status.Text = "Imagem aplicada. Aparece no celular em instantes.";
            }
            catch (Exception ex) { MessageBox.Show("Não consegui usar essa imagem:\n" + ex.Message); }
        }

        void ClearImage()
        {
            var b = Sel(); if (b == null) return;
            try { if (!string.IsNullOrEmpty(b.IconFile)) File.Delete(Path.Combine(AppConfig.IconDir, b.IconFile)); } catch { }
            b.IconFile = ""; b.IconRev = ""; Persist(); LoadSel();
        }

        NotifyIcon tray;
        bool exiting;

        void InitTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir Deck PC", null, (o, e) => ShowMain());
            menu.Items.Add("Sair", null, (o, e) => { exiting = true; tray.Visible = false; Close(); });
            tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "Deck PC (rodando)", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
        }

        void ShowMain() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        bool startHidden;
        protected override void SetVisibleCore(bool v)
        {
            if (startHidden) { startHidden = false; v = false; if (!IsHandleCreated) CreateHandle(); }
            base.SetVisibleCore(v);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool AutoStartOn()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("DeckPC") != null;
        }
        static void SetAutoStart(bool on)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("DeckPC", "\"" + Environment.ProcessPath + "\" --tray");
                else k.DeleteValue("DeckPC", false);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                tray.ShowBalloonTip(2000, "Deck PC", "Continua rodando na bandeja. Clique com o botão direito para sair.", ToolTipIcon.Info);
                return;
            }
            if (tray != null) tray.Visible = false;
            base.OnFormClosing(e);
        }

        Btn Sel() => list.SelectedItem as Btn;

        void Rebuild(Btn select)
        {
            loading = true;
            list.Items.Clear();
            foreach (var b in cfg.Buttons) list.Items.Add(b);
            loading = false;
            if (select != null) list.SelectedItem = select; else if (list.Items.Count > 0) list.SelectedIndex = 0;
            LoadSel();
        }

        void LoadSel()
        {
            var b = Sel(); loading = true;
            foreach (Control c in new Control[] { tLabel, tIcon, tTarget, tArgs, cType, bColor }) c.Enabled = b != null;
            if (b != null)
            {
                tLabel.Text = b.Label; tIcon.Text = b.Icon; cType.SelectedItem = b.Type; tTarget.Text = b.Target; tArgs.Text = b.Args;
                try { bColor.BackColor = ColorTranslator.FromHtml(b.Color); bColor.ForeColor = Color.White; } catch { }
                var old = picIcon.Image; picIcon.Image = null; if (old != null) old.Dispose();
                try
                {
                    var p = string.IsNullOrEmpty(b.IconFile) ? null : Path.Combine(AppConfig.IconDir, b.IconFile);
                    if (p != null && File.Exists(p)) picIcon.Image = LoadBitmap(p);
                }
                catch { }
            }
            loading = false;
        }

        void Apply()
        {
            if (loading) return; var b = Sel(); if (b == null) return;
            b.Label = tLabel.Text; b.Icon = tIcon.Text; b.Type = cType.SelectedItem as string ?? "Programa";
            b.Target = tTarget.Text; b.Args = tArgs.Text;
            int i = list.SelectedIndex; loading = true; list.Items[i] = b; loading = false;
            Persist();
        }

        void MoveSel(int d)
        {
            var b = Sel(); if (b == null) return;
            int i = cfg.Buttons.IndexOf(b), j = i + d; if (j < 0 || j >= cfg.Buttons.Count) return;
            cfg.Buttons.RemoveAt(i); cfg.Buttons.Insert(j, b); Rebuild(b); Persist();
        }

        void Persist() { lock (cfg) cfg.Save(); }

        IEnumerable<string> Urls()
        {
            var ips = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString()).ToList();
            if (ips.Count == 0) ips.Add("127.0.0.1");
            return ips.Select(ip => "http://" + ip + ":" + cfg.Port);
        }

        void RefreshInfo()
        {
            info.Text = "Servidor ativo. No app do celular, digite o endereço e o PIN:  " + cfg.Pin
                + "\nCabo USB: clique em \"Conectar via cabo USB (adb)\" e use  localhost:" + cfg.Port
                + "\nWi-Fi (mesma rede): use  " + string.Join("   |   ", Urls().Select(u => u.Replace("http://", "")));
        }

        void Usb()
        {
            try
            {
                var psi = new ProcessStartInfo("adb", "reverse tcp:" + cfg.Port + " tcp:" + cfg.Port)
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit();
                    if (p.ExitCode == 0) MessageBox.Show("Pronto! No app do celular digite:\n\nEndereço: localhost:" + cfg.Port + "\nPIN: " + cfg.Pin + "\n\nSe desconectar o cabo, clique neste botão de novo.", "Cabo USB");
                    else MessageBox.Show("Não deu para conectar pelo cabo.\n\n1. No celular, ligue a \"Depuração USB\" (toque 7 vezes em \"Número da versão\" para liberar as opções do desenvolvedor).\n2. Conecte o cabo e toque em \"Permitir\" no celular.\n3. Clique no botão de novo.\n\nResposta do adb:\n" + o, "Cabo USB");
                }
            }
            catch
            {
                var r = MessageBox.Show("Para usar o cabo falta o \"adb\", uma ferramenta gratuita do Google.\n\n1. Baixe o \"SDK Platform-Tools para Windows\".\n2. Extraia o zip.\n3. Copie adb.exe, AdbWinApi.dll e AdbWinUsbApi.dll para a mesma pasta do DeckPC.exe.\n4. Clique no botão de novo e, no celular, digite  localhost:" + cfg.Port + "\n\nAbrir a página de download agora?", "Cabo USB", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r == DialogResult.Yes)
                    try { Process.Start(new ProcessStartInfo("https://developer.android.com/tools/releases/platform-tools") { UseShellExecute = true }); } catch { }
            }
        }
    }
}


