using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TournoiDelom.Installer
{
    /// <summary>La seule fenêtre : l'état du mod, et un gros bouton qui fait ce qu'il y a à faire.</summary>
    internal sealed class MainForm : Form
    {
        private static readonly Color Back = Color.FromArgb(0x0B, 0x0E, 0x1A), Card = Color.FromArgb(0x16, 0x1B, 0x2E), Line = Color.FromArgb(0x32, 0x3B, 0x5C);
        private static readonly Color Bright = Color.FromArgb(0xF2, 0xF4, 0xFB), Muted = Color.FromArgb(0x98, 0xA2, 0xC4);
        private static readonly Color Fire = Color.FromArgb(0xFF, 0x5B, 0x3A), Ice = Color.FromArgb(0x3D, 0xB8, 0xFF);
        private static readonly Color Good = Color.FromArgb(0x57, 0xE3, 0x89), Warn = Color.FromArgb(0xFF, 0xC1, 0x45);

        private readonly Label _state, _detail, _message;
        private readonly PathLabel _path;
        private readonly FlatButton _main, _change, _uninstall;
        private readonly CheckBox _keep;
        private readonly bool _installNow;
        private bool _busy; // téléchargement ou attente en cours : les boutons restent bloqués
        private string _game;
        private Version _latest; // dernière version publiée, si on a pu la lire
        private Action _action;

        /// <param name="installNow">La mise à jour a déjà été demandée : l'appliquer dès que le jeu est fermé.</param>
        public MainForm(string game, bool installNow = false)
        {
            _installNow = installNow;
            _game = ModInstaller.IsGameFolder(game) ? game : null;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 440);
            Text = "TournoiDelom installer";
            BackColor = Back;
            ForeColor = Bright;
            Font = new Font("Segoe UI", 10);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);

            Controls.Add(new Planets { Bounds = new Rectangle(28, 22, 72, 60) });
            AddLabel(this, new Rectangle(112, 18, 420, 38), 18, Bright, true).Text = "TournoiDelom";
            AddLabel(this, new Rectangle(114, 56, 420, 24), 10, Muted).Text = "Multiplayer mod for " + ModInstaller.GameName;

            var card = new Panel { Bounds = new Rectangle(28, 102, 504, 152), BackColor = Card };
            Controls.Add(card);
            _state = AddLabel(card, new Rectangle(19, 14, 464, 32), 14, Bright, true);
            _detail = AddLabel(card, new Rectangle(20, 48, 464, 24), 10, Muted);
            _path = new PathLabel { Bounds = new Rectangle(20, 98, 350, 34), Font = new Font("Segoe UI", 9), ForeColor = Muted };
            card.Controls.Add(_path);
            _change = new FlatButton { Bounds = new Rectangle(384, 98, 100, 34), BackColor = Line, ForeColor = Bright, Text = "Change…" };
            _change.Click += (s, e) => ChooseFolder();
            card.Controls.Add(_change);

            _main = new FlatButton { Bounds = new Rectangle(28, 270, 504, 54), Font = new Font("Segoe UI", 13, FontStyle.Bold) };
            _main.Click += (s, e) => _action();
            Controls.Add(_main);
            _uninstall = new FlatButton { Bounds = new Rectangle(28, 338, 150, 38), BackColor = Line, ForeColor = Bright, Text = "Uninstall" };
            _uninstall.Click += (s, e) => Run(install: false);
            Controls.Add(_uninstall);
            _keep = new CheckBox { Bounds = new Rectangle(194, 338, 338, 38), Text = "Keep my settings and my mappool", Checked = true, ForeColor = Bright };
            Controls.Add(_keep);
            _message = AddLabel(this, new Rectangle(28, 386, 504, 44), 10, Good);
            ResumeLayout(true);
            ActiveControl = _main;
            Reload();
        }

        private static Label AddLabel(Control parent, Rectangle bounds, float size, Color color, bool bold = false)
        {
            var label = new Label
            {
                Bounds = bounds, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
            };
            parent.Controls.Add(label);
            return label;
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            Reload(); // le dossier a pu changer pendant que la fenêtre était derrière
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_installNow && _game != null) await InstallNow();
            else await FindLatest();
        }

        // ---- Mise à jour ----

        private static HttpClient NewClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TournoiDelom-Installer"); // exigé par GitHub
            return client;
        }

        private async Task FindLatest()
        {
            try
            {
                using (var client = NewClient()) _latest = Release.Parse(await client.GetStringAsync(Release.LatestUrl));
            }
            catch (Exception) { } // hors ligne : cet installeur contient déjà tout ce qu'il faut
            if (!IsDisposed) Reload();
        }

        /// <summary>Télécharge l'installeur de la dernière version et lui passe la main.</summary>
        private async void InstallLatest()
        {
            SetBusy(true);
            Say("Downloading version " + _latest + "…", Muted);
            try
            {
                byte[] installer;
                using (var client = NewClient()) installer = await client.GetByteArrayAsync(Release.InstallerUrl(_latest));
                Process.Start(Release.Save(Release.Folder, _latest, installer, _game));
                Close();
                return;
            }
            catch (Exception)
            {
                _latest = null; // reste la version contenue dans cet installeur
                Say("The download failed. You can still install the version of this installer.", Warn);
            }
            SetBusy(false);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            Reload();
        }

        private async Task InstallNow()
        {
            SetBusy(true);
            Say("Waiting for the game to close…", Muted);
            for (int i = 0; i < 60 && Program.IsGameRunning; i++) await Task.Delay(500);
            if (IsDisposed) return;
            SetBusy(false);
            Run(install: true);
        }

        // ---- État ----

        /// <summary>Relit le dossier du jeu et choisit ce que fait le bouton.</summary>
        private void Reload()
        {
            _uninstall.Enabled = _change.Enabled = !_busy;
            if (_busy)
            {
                _main.Enabled = false;
                return;
            }
            try { ShowState(); }
            catch (Exception e)
            {
                SetState("The folder of the game can't be read", e.Message, "Try again", Line, Reload);
                _uninstall.Visible = _keep.Visible = false;
            }
        }

        private void ShowState()
        {
            _path.Text = _game ?? "";
            _change.Visible = _game != null;
            if (_game == null)
            {
                SetState("The game was not found", "Choose the folder that contains \"" + ModInstaller.GameName + ".exe\".", "Choose the folder…", Ice, ChooseFolder);
                _uninstall.Visible = _keep.Visible = false;
                return;
            }

            var mod = new ModInstaller(_game, Program.Files);
            var installed = mod.InstalledVersion;
            var loader = mod.Loader;
            string detail = loader == ModLoader.UnityModManager ? "Unity Mod Manager is in the game: it will start the mod." : "No mod manager needed.";
            _uninstall.Visible = _keep.Visible = installed != null || loader == ModLoader.Ours;

            string state = installed == null ? "Not installed" : "Version " + installed + " is installed";
            if (loader == ModLoader.Other) SetState(state, "Another mod loader is in the game (winhttp.dll). Uninstall it first.", "Install", Line, null);
            else if (_latest > mod.Version && installed >= _latest) SetState(state, "Up to date.", "Start the game", Good, StartGame);
            else if (_latest > mod.Version) SetState(state, detail, (installed == null ? "Install version " : "Update to version ") + _latest, Fire, InstallLatest);
            else if (installed == null) SetState(state, detail, "Install version " + mod.Version, Fire, () => Run(install: true));
            else if (installed < mod.Version) SetState(state, detail, "Update to version " + mod.Version, Fire, () => Run(install: true));
            else if (installed > mod.Version) SetState(state, "It is newer than this installer.", "Go back to version " + mod.Version, Line, () => Run(install: true));
            else if (!mod.IsIntact) SetState(state, "Some files are missing or different.", "Repair", Fire, () => Run(install: true));
            else SetState(state, "Up to date. Press F8 in the menu of the game to open it.", "Start the game", Good, StartGame);
        }

        private void SetState(string state, string detail, string button, Color color, Action action)
        {
            _state.Text = state;
            _detail.Text = detail;
            _main.Text = button;
            _main.BackColor = color;
            _main.ForeColor = color == Good || color == Ice ? Back : Bright;
            _main.Enabled = action != null;
            _action = action;
        }

        // ---- Actions ----

        private void Run(bool install)
        {
            UseWaitCursor = true;
            try
            {
                Program.Run(_game, install, !_keep.Checked);
                Say(install ? "Done!" : _keep.Checked ? "Uninstalled. Your settings and your mappool are still there for next time." : "Uninstalled.", Good);
            }
            catch (Exception e) { Say(Program.Explain(e), Warn); }
            UseWaitCursor = false;
            Reload();
        }

        private void StartGame()
        {
            try
            {
                Process.Start(new ProcessStartInfo("steam://rungameid/" + SteamLibrary.AppId) { UseShellExecute = true });
                Say("Steam is starting the game…", Good);
            }
            catch (Exception) { Say("Steam didn't answer. Start the game from your Steam library.", Warn); }
        }

        private void ChooseFolder()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose \"" + ModInstaller.GameName + ".exe\"", Filter = ModInstaller.GameName + "|" + ModInstaller.GameName + ".exe",
                InitialDirectory = _game ?? ""
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string folder = System.IO.Path.GetDirectoryName(dialog.FileName);
                if (ModInstaller.IsGameFolder(folder))
                {
                    _game = folder;
                    Say("", Good);
                }
                else Say("This is not the folder of the game.", Warn);
            }
            Reload();
        }

        private void Say(string text, Color color)
        {
            _message.ForeColor = color;
            _message.Text = text;
        }

        // ---- Dessin ----

        /// <summary>Un chemin trop long est raccourci au milieu : la fin compte autant que le début.</summary>
        private sealed class PathLabel : Control
        {
            public PathLabel() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Card);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private sealed class FlatButton : Button
        {
            private bool _hover;

            public FlatButton()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent.BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var color = !Enabled ? Card : _hover ? ControlPaint.Light(BackColor, 0.25f) : BackColor;
                using (var shape = Rounded(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height * 0.18f))
                using (var fill = new SolidBrush(color))
                using (var border = new Pen(Focused && ShowFocusCues ? Bright : Color.FromArgb(Enabled ? 60 : 25, Color.White)))
                {
                    g.FillPath(fill, shape);
                    g.DrawPath(border, shape);
                }
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            private static GraphicsPath Rounded(RectangleF r, float radius)
            {
                var path = new GraphicsPath();
                float d = radius * 2;
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }

        /// <summary>Les deux planètes du jeu.</summary>
        private sealed class Planets : Control
        {
            public Planets() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Back);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float size = Height * 0.5f;
                using (var fire = new SolidBrush(Fire)) g.FillEllipse(fire, 1, Height - size - 3, size, size);
                using (var ice = new SolidBrush(Ice)) g.FillEllipse(ice, Width - size - 3, 3, size, size);
            }
        }
    }
}
