using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace NuitDeGardeLauncher
{
    /// <summary>
    /// Launcher de Nuit de Garde :
    ///  - cherche la dernière version du jeu dans les Releases GitHub (tags "v1.0", "v1.1"...)
    ///  - télécharge le .zip, l'installe dans %LOCALAPPDATA%\NuitDeGarde\Jeu
    ///  - met à jour quand une nouvelle version sort, puis lance le jeu.
    /// </summary>
    public class LauncherForm : Form
    {
        // ---- À modifier si le dépôt change de nom ----
        private const string Repo = "arthor20146/nuit-de-garde";

        private static readonly string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NuitDeGarde");
        private static readonly string GameDir = Path.Combine(Root, "Jeu");
        private static readonly string VersionFile = Path.Combine(Root, "version.txt");
        private static readonly string SettingsFile = Path.Combine(Root, "launcher.txt");

        private static readonly Color Red = Color.FromArgb(200, 25, 18);
        private static readonly Color DarkRed = Color.FromArgb(110, 12, 8);

        private readonly HttpClient http;
        private readonly Image background;
        private readonly Label lblStatus;
        private readonly Label lblVersion;
        private readonly Button btnPlay;
        private readonly Button btnFolder;
        private readonly Button btnCheck;
        private readonly ProgressBar bar;
        private readonly TextBox news;
        private readonly CheckBox chkClose;

        private string latestTag;
        private string latestKey;   // tag + identifiant du .zip : change aussi si le .zip est remplacé
        private string latestUrl;
        private long latestSize;
        private bool busy;
        private bool offline;

        public LauncherForm()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("NuitDeGardeLauncher/1.0");

            Text = "Nuit de Garde - Launcher";
            ClientSize = new Size(960, 540);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.Black;
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 10f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("background.png"))
            {
                if (s != null) background = Image.FromStream(s);
            }

            lblVersion = new Label
            {
                Location = new Point(48, 150), Size = new Size(560, 24),
                ForeColor = Color.FromArgb(170, 170, 170), BackColor = Color.Transparent
            };
            Controls.Add(lblVersion);

            btnPlay = MakeButton("...", new Point(48, 190), new Size(260, 62), 18f, true);
            btnPlay.Click += async (o, e) => await OnPlayClick();
            Controls.Add(btnPlay);

            btnFolder = MakeButton("Dossier du jeu", new Point(48, 266), new Size(126, 34), 9.5f, false);
            btnFolder.Click += (o, e) => { Directory.CreateDirectory(Root); Process.Start("explorer.exe", Root); };
            Controls.Add(btnFolder);

            btnCheck = MakeButton("Vérifier", new Point(182, 266), new Size(126, 34), 9.5f, false);
            btnCheck.Click += async (o, e) => await CheckForUpdates();
            Controls.Add(btnCheck);

            chkClose = new CheckBox
            {
                Text = "Fermer le launcher quand le jeu démarre",
                Location = new Point(48, 312), Size = new Size(330, 24),
                ForeColor = Color.FromArgb(160, 160, 160), BackColor = Color.Transparent,
                Checked = LoadSetting("close", "1") == "1"
            };
            chkClose.CheckedChanged += (o, e) => SaveSetting("close", chkClose.Checked ? "1" : "0");
            Controls.Add(chkClose);

            var lblNews = new Label
            {
                Text = "NOUVEAUTÉS", Location = new Point(48, 352), Size = new Size(300, 22),
                ForeColor = Red, BackColor = Color.Transparent, Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            Controls.Add(lblNews);

            news = new TextBox
            {
                Location = new Point(48, 376), Size = new Size(520, 100),
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(14, 10, 10),
                ForeColor = Color.FromArgb(190, 190, 190), TabStop = false,
                Text = "Chargement..."
            };
            Controls.Add(news);

            bar = new ProgressBar
            {
                Location = new Point(48, 492), Size = new Size(864, 10),
                Maximum = 1000, Style = ProgressBarStyle.Continuous, Visible = false
            };
            Controls.Add(bar);

            lblStatus = new Label
            {
                Location = new Point(48, 506), Size = new Size(864, 24),
                ForeColor = Color.FromArgb(200, 200, 200), BackColor = Color.Transparent
            };
            Controls.Add(lblStatus);

            Shown += async (o, e) => await CheckForUpdates();

            // revérifie toute seule toutes les 5 minutes tant que le launcher reste ouvert
            var timer = new Timer { Interval = 5 * 60 * 1000 };
            timer.Tick += async (o, e) => { if (!busy) await CheckForUpdates(); };
            timer.Start();
        }

        // ------------------------------------------------------------ dessin
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.Black);
            if (background != null) g.DrawImage(background, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var title = new Font("Impact", 54f, FontStyle.Regular))
            using (var shadow = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
            using (var red = new SolidBrush(Red))
            {
                g.DrawString("NUIT DE GARDE", title, shadow, 48, 38);
                g.DrawString("NUIT DE GARDE", title, red, 44, 34);
            }
            using (var sub = new Font("Segoe UI", 11f, FontStyle.Italic))
            using (var grey = new SolidBrush(Color.FromArgb(150, 150, 150)))
            {
                g.DrawString("Pizzeria Bruno & Cie  -  survivras-tu jusqu'à 6h ?", sub, grey, 50, 118);
            }
        }

        private Button MakeButton(string text, Point pos, Size size, float fontSize, bool primary)
        {
            var b = new Button
            {
                Text = text, Location = pos, Size = size,
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White,
                BackColor = primary ? DarkRed : Color.FromArgb(30, 24, 24),
                Font = new Font("Segoe UI", fontSize, primary ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand, TabStop = false
            };
            b.FlatAppearance.BorderColor = primary ? Red : Color.FromArgb(70, 60, 60);
            b.FlatAppearance.MouseOverBackColor = primary ? Red : Color.FromArgb(55, 40, 40);
            return b;
        }

        private void SetStatus(string text, bool error = false)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = error ? Color.FromArgb(255, 90, 80) : Color.FromArgb(200, 200, 200);
        }

        // ------------------------------------------------------------ versions
        private static string InstalledKey()
        {
            try { return File.Exists(VersionFile) ? File.ReadAllText(VersionFile).Trim() : null; }
            catch { return null; }
        }

        private static string InstalledVersion()
        {
            var k = InstalledKey();
            if (k == null) return null;
            var i = k.IndexOf('#');
            return i >= 0 ? k.Substring(0, i) : k;
        }

        private static string FindGameExe()
        {
            if (!Directory.Exists(GameDir)) return null;
            return Directory.GetFiles(GameDir, "*.exe", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".console.exe", StringComparison.OrdinalIgnoreCase))
                .Where(f => Path.GetFileName(f).IndexOf("launcher", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }

        private async Task CheckForUpdates()
        {
            if (busy) return;
            busy = true;
            offline = false;
            RefreshUi();
            SetStatus("Recherche de mises à jour...");
            try
            {
                var json = await http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases");
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var releases = ser.Deserialize<List<Dictionary<string, object>>>(json);
                latestTag = null;
                latestKey = null;
                latestUrl = null;
                foreach (var rel in releases)
                {
                    var tag = rel["tag_name"] as string ?? "";
                    var draft = rel.ContainsKey("draft") && rel["draft"] is bool d && d;
                    var pre = rel.ContainsKey("prerelease") && rel["prerelease"] is bool p && p;
                    if (draft || pre || tag.StartsWith("launcher", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!(rel["assets"] is IEnumerable assets)) continue;
                    foreach (var a in assets)
                    {
                        if (!(a is Dictionary<string, object> asset)) continue;
                        var name = asset["name"] as string ?? "";
                        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                        latestTag = tag;
                        latestUrl = asset["browser_download_url"] as string;
                        latestSize = Convert.ToInt64(asset["size"]);
                        latestKey = tag + "#" + Convert.ToString(asset["id"]) + "-" + Convert.ToString(asset["updated_at"]);
                        news.Text = (rel["body"] as string ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                        if (news.Text.Trim().Length == 0) news.Text = "Version " + tag;
                        break;
                    }
                    if (latestTag != null) break;
                }
                if (latestTag == null)
                {
                    news.Text = "Aucune version du jeu n'est encore publiée.";
                    SetStatus("Aucune version trouvée sur GitHub.");
                }
                else SetStatus("Prêt.");
            }
            catch (Exception ex)
            {
                offline = true;
                news.Text = "Impossible de joindre GitHub (pas d'internet ?).";
                SetStatus("Mode hors ligne : " + ex.Message, true);
            }
            busy = false;
            RefreshUi();
        }

        private bool NeedsUpdate()
        {
            return latestKey != null && InstalledKey() != latestKey;
        }

        private void RefreshUi()
        {
            var installed = InstalledVersion();
            var hasExe = FindGameExe() != null;
            lblVersion.Text = "Version installée : " + (hasExe && installed != null ? installed : "aucune")
                + "     Dernière version : " + (latestTag ?? (offline ? "hors ligne" : "?"));

            btnCheck.Enabled = !busy;
            if (busy)
            {
                btnPlay.Enabled = false;
                return;
            }
            if (latestTag != null && (!hasExe || NeedsUpdate()))
            {
                btnPlay.Text = hasExe ? "METTRE À JOUR" : "INSTALLER";
                btnPlay.Enabled = true;
            }
            else if (hasExe)
            {
                btnPlay.Text = "JOUER";
                btnPlay.Enabled = true;
            }
            else
            {
                btnPlay.Text = "INDISPONIBLE";
                btnPlay.Enabled = false;
            }
        }

        // ------------------------------------------------------------ actions
        private async Task OnPlayClick()
        {
            if (busy) return;
            var hasExe = FindGameExe() != null;
            if (latestTag != null && (!hasExe || NeedsUpdate()))
            {
                await Install();
                return;
            }
            Launch();
        }

        private async Task Install()
        {
            busy = true;
            RefreshUi();
            bar.Value = 0;
            bar.Visible = true;
            var tmpZip = Path.Combine(Path.GetTempPath(), "NuitDeGarde_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                Directory.CreateDirectory(Root);
                using (var resp = await http.GetAsync(latestUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? latestSize;
                    using (var src = await resp.Content.ReadAsStreamAsync())
                    using (var dst = File.Create(tmpZip))
                    {
                        var buffer = new byte[81920];
                        long done = 0;
                        int n;
                        var clock = Stopwatch.StartNew();
                        long lastUi = 0;
                        while ((n = await src.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, n);
                            done += n;
                            if (clock.ElapsedMilliseconds - lastUi > 120)
                            {
                                lastUi = clock.ElapsedMilliseconds;
                                if (total > 0) bar.Value = (int)Math.Min(1000, done * 1000 / total);
                                var speed = done / Math.Max(0.1, clock.Elapsed.TotalSeconds) / 1048576.0;
                                SetStatus(string.Format("Téléchargement de {0} : {1:0.0} / {2:0.0} Mo  ({3:0.0} Mo/s)",
                                    latestTag, done / 1048576.0, total / 1048576.0, speed));
                            }
                        }
                    }
                }

                SetStatus("Installation...");
                bar.Value = 1000;
                var newDir = GameDir + "_nouveau";
                await Task.Run(() =>
                {
                    if (Directory.Exists(newDir)) Directory.Delete(newDir, true);
                    ZipFile.ExtractToDirectory(tmpZip, newDir);
                    if (Directory.Exists(GameDir)) Directory.Delete(GameDir, true);
                    Directory.Move(newDir, GameDir);
                });
                File.WriteAllText(VersionFile, latestKey);
                SetStatus("Installé : " + latestTag + ". Bonne nuit...");
            }
            catch (Exception ex)
            {
                SetStatus("Erreur : " + ex.Message, true);
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                bar.Visible = false;
                busy = false;
                RefreshUi();
            }
        }

        private void Launch()
        {
            var exe = FindGameExe();
            if (exe == null)
            {
                SetStatus("Le jeu n'est pas installé.", true);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(exe)
                {
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    UseShellExecute = true
                });
                SetStatus("Lancement du jeu...");
                if (chkClose.Checked) Close();
            }
            catch (Exception ex)
            {
                SetStatus("Impossible de lancer le jeu : " + ex.Message, true);
            }
        }

        // ------------------------------------------------------------ réglages
        private static string LoadSetting(string key, string def)
        {
            try
            {
                if (!File.Exists(SettingsFile)) return def;
                foreach (var line in File.ReadAllLines(SettingsFile))
                {
                    var i = line.IndexOf('=');
                    if (i > 0 && line.Substring(0, i) == key) return line.Substring(i + 1);
                }
            }
            catch { }
            return def;
        }

        private static void SaveSetting(string key, string value)
        {
            try
            {
                Directory.CreateDirectory(Root);
                File.WriteAllText(SettingsFile, key + "=" + value);
            }
            catch { }
        }
    }
}
