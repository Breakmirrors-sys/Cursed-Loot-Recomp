// Cursed Loot Recomp Setup: a small window around setup.ps1.
// It unpacks the setup kit it carries, runs setup.ps1 on the player's own copy of the game,
// and shows the progress. Nothing from the game is inside this program.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace CursedLootSetup
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm(args.FirstOrDefault()));
        }
    }

    sealed class SetupForm : Form
    {
        // The lines setup.ps1 prints at each stage, and what to show the player for each.
        static readonly (string Marker, string Status)[] Stages =
        {
            ("== Getting the tools", "Getting the tools (the first time this downloads about 250 MB)..."),
            ("== Checking FNA", "Preparing..."),
            ("== Opening your copy of the game", "Opening your copy of the game..."),
            ("== Decompiling the game", "Reading the game's code..."),
            ("== Applying the port patches", "Applying the PC changes..."),
            ("== Converting the Xbox audio", "Converting the music and sound..."),
            ("== Building the game", "Building the PC version..."),
            ("== Installing", "Installing..."),
        };

        static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cursed Loot Recomp");
        static readonly string KitDir = Path.Combine(DataDir, "kit");

        readonly TextBox packageBox = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
        readonly TextBox installBox = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
        readonly Button packageBrowse = new Button { Text = "Browse...", AutoSize = true };
        readonly Button installBrowse = new Button { Text = "Browse...", AutoSize = true };
        readonly CheckBox shortcutBox = new CheckBox { Text = "Put a shortcut on the desktop", Checked = true, AutoSize = true };
        readonly Button installButton = new Button { Text = "Install", AutoSize = true, Padding = new Padding(12, 2, 12, 2) };
        readonly Button playButton = new Button { Text = "Play", AutoSize = true, Padding = new Padding(12, 2, 12, 2), Visible = false };
        readonly LinkLabel detailsLink = new LinkLabel { Text = "Show details", AutoSize = true };
        readonly ProgressBar progress = new ProgressBar { Anchor = AnchorStyles.Left | AnchorStyles.Right, Maximum = Stages.Length, Height = 18 };
        readonly Label status = new Label { AutoSize = true, Text = "Choose your copy of the game, then click Install." };
        readonly TextBox log = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            Font = new Font(FontFamily.GenericMonospace, 8.5f), Visible = false, WordWrap = false,
        };

        Process running;
        bool cancelled;
        string installedExe;

        public SetupForm(string initialPackage)
        {
            Text = "Cursed Loot Recomp Setup";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(560, 330);
            Size = new Size(620, 340);
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var intro = new Label
            {
                AutoSize = true, MaximumSize = new Size(560, 0),
                Text = "This builds the PC version of Cursed Loot from your own copy of the Xbox 360 game. " +
                       "Choose the .7z (or the Xbox package file), or drag it onto this window.",
            };

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3, AutoSize = false };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            int row = 0;
            void AddRow(Control a, Control b, Control c, SizeType type = SizeType.AutoSize)
            {
                grid.RowStyles.Add(new RowStyle(type, type == SizeType.Percent ? 100 : 0));
                if (a != null) grid.Controls.Add(a, 0, row);
                if (b != null) grid.Controls.Add(b, 1, row);
                if (c != null) grid.Controls.Add(c, 2, row);
                row++;
            }

            grid.Controls.Add(intro, 0, row); grid.SetColumnSpan(intro, 3);
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            AddRow(Spacer(8), null, null);
            AddRow(Caption("Your game:"), packageBox, packageBrowse);
            AddRow(Caption("Install to:"), installBox, installBrowse);
            AddRow(null, shortcutBox, null);
            AddRow(Spacer(8), null, null);
            grid.Controls.Add(progress, 0, row); grid.SetColumnSpan(progress, 3);
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            grid.Controls.Add(status, 0, row); grid.SetColumnSpan(status, 3);
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize)); row++;
            grid.Controls.Add(log, 0, row); grid.SetColumnSpan(log, 3);
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); row++;

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            buttons.Controls.Add(installButton);
            buttons.Controls.Add(playButton);
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detailsLink.Anchor = AnchorStyles.Left;
            bottom.Controls.Add(detailsLink, 0, 0);
            bottom.Controls.Add(buttons, 1, 0);
            grid.Controls.Add(bottom, 0, row); grid.SetColumnSpan(bottom, 3);
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Controls.Add(grid);
            AcceptButton = installButton;

            installBox.Text = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Cursed Loot");
            if (!string.IsNullOrEmpty(initialPackage)) packageBox.Text = initialPackage;

            packageBrowse.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "Choose your copy of Cursed Loot",
                    Filter = "Cursed Loot (.7z or Xbox package)|*.7z;*.*|All files|*.*",
                })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK) packageBox.Text = dlg.FileName;
                }
            };
            installBrowse.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { Description = "Where should Cursed Loot be installed?" })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK) installBox.Text = Path.Combine(dlg.SelectedPath, "Cursed Loot");
                }
            };
            detailsLink.LinkClicked += (s, e) => ToggleDetails(!log.Visible);
            installButton.Click += (s, e) => { if (installedExe != null) Close(); else StartInstall(); };
            playButton.Click += (s, e) =>
            {
                Process.Start(new ProcessStartInfo(installedExe) { WorkingDirectory = Path.GetDirectoryName(installedExe) });
                Close();
            };
            DragEnter += (s, e) =>
            {
                if (running == null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += (s, e) =>
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0) packageBox.Text = files[0];
            };
            FormClosing += OnClosing;
        }

        static Label Caption(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) };
        static Control Spacer(int h) => new Panel { Height = h, Width = 1, Margin = Padding.Empty };

        void ToggleDetails(bool show)
        {
            if (show == log.Visible) return;
            log.Visible = show;
            detailsLink.Text = show ? "Hide details" : "Show details";
            Height += show ? 260 : -260;
        }

        void SetBusy(bool busy)
        {
            foreach (var c in new Control[] { packageBox, installBox, packageBrowse, installBrowse, shortcutBox, installButton })
                c.Enabled = !busy;
            UseWaitCursor = false;
        }

        void StartInstall()
        {
            var package = packageBox.Text.Trim().Trim('"');
            var target = installBox.Text.Trim().Trim('"');
            if (package.Length == 0 || !(File.Exists(package) || Directory.Exists(package)))
            {
                MessageBox.Show(this, "Choose your copy of Cursed Loot first: the .7z, or the Xbox package file inside it.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (target.Length == 0)
            {
                MessageBox.Show(this, "Choose where to install the game.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            cancelled = false;
            playButton.Visible = false;
            progress.Value = 0;
            log.Clear();
            status.Text = "Unpacking the setup files...";

            string script;
            try { script = UnpackKit(); }
            catch (Exception ex)
            {
                Fail("Couldn't unpack the setup files: " + ex.Message);
                return;
            }

            var ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            var args = new StringBuilder();
            args.Append("-NoProfile -NonInteractive -ExecutionPolicy Bypass -File ").Append(Quote(script));
            args.Append(" -Package ").Append(Quote(package));
            args.Append(" -OutDir ").Append(Quote(target));
            if (shortcutBox.Checked) args.Append(" -Shortcut");
            // For testing: act as if nothing is installed, so every tool is downloaded.
            if (Environment.GetEnvironmentVariable("CURSEDLOOT_PORTABLE_TOOLS") == "1") args.Append(" -PortableTools");

            var psi = new ProcessStartInfo(ps, args.ToString())
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = KitDir,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) BeginInvoke((Action)(() => OnLine(e.Data, false))); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) BeginInvoke((Action)(() => OnLine(e.Data, true))); };
            p.Exited += (s, e) => BeginInvoke((Action)(() => OnExited(p, target)));
            running = p;
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }

        // The kit goes in %LOCALAPPDATA%\Cursed Loot Recomp\kit. Downloaded tools (tools-cache) stay between runs.
        static string UnpackKit()
        {
            Directory.CreateDirectory(KitDir);
            foreach (var dir in Directory.GetDirectories(KitDir))
                if (!string.Equals(Path.GetFileName(dir), "tools-cache", StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(dir, true);
            foreach (var file in Directory.GetFiles(KitDir)) File.Delete(file);

            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("kit.zip"))
            {
                if (stream == null) throw new InvalidOperationException("this setup program was built without its kit");
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (var entry in zip.Entries)
                    {
                        // Entries start with the kit's own folder name; drop it.
                        var name = entry.FullName.Replace('\\', '/');
                        var slash = name.IndexOf('/');
                        if (slash < 0) continue;
                        name = name.Substring(slash + 1);
                        if (name.Length == 0 || name.Contains("..")) continue;
                        var dest = Path.Combine(KitDir, name.Replace('/', Path.DirectorySeparatorChar));
                        if (name.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        entry.ExtractToFile(dest, true);
                    }
                }
            }
            var script = Path.Combine(KitDir, "setup.ps1");
            if (!File.Exists(script)) throw new FileNotFoundException("setup.ps1 is missing from the kit");
            return script;
        }

        static string Quote(string s) => "\"" + s.TrimEnd('\\') + "\"";

        void OnLine(string line, bool isError)
        {
            log.AppendText(line + Environment.NewLine);
            for (int i = 0; i < Stages.Length; i++)
            {
                if (line.StartsWith(Stages[i].Marker, StringComparison.Ordinal))
                {
                    progress.Value = i;
                    status.Text = Stages[i].Status;
                }
            }
        }

        void OnExited(Process p, string target)
        {
            int code = p.ExitCode;
            p.Dispose();
            running = null;
            if (cancelled) { Close(); return; }

            var exe = Path.Combine(target, "CursedLoot.exe");
            if (code == 0 && File.Exists(exe))
            {
                installedExe = exe;
                progress.Value = progress.Maximum;
                status.Text = "Done! Cursed Loot is installed. F11 or Alt+Enter switches between fullscreen and a window.";
                installButton.Text = "Close";
                installButton.Enabled = true;
                playButton.Visible = true;
                AcceptButton = playButton;
                // The working copy of the game's code and data isn't needed once it's built.
                try { Directory.Delete(Path.Combine(KitDir, "game"), true); } catch { }
            }
            else
            {
                var lines = log.Lines.Where(l => l.Trim().Length > 0).ToArray();
                var reason = lines.Reverse().FirstOrDefault(l => !l.StartsWith("At ") && !l.StartsWith("+ ") && !l.StartsWith("    + "))
                             ?? "setup stopped (exit code " + code + ")";
                Fail(reason);
            }
        }

        void Fail(string reason)
        {
            SetBusy(false);
            status.Text = "Setup didn't finish. The details below say why.";
            ToggleDetails(true);
            MessageBox.Show(this, "Setup didn't finish:\n\n" + reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (running == null) return;
            var answer = MessageBox.Show(this, "Setup is still running. Stop it?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) { e.Cancel = true; return; }
            cancelled = true;
            try
            {
                // Stop setup and everything it started (dotnet, ffmpeg...).
                using (var kill = Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + running.Id)
                       { UseShellExecute = false, CreateNoWindow = true }))
                    kill.WaitForExit(10000);
            }
            catch { }
        }
    }
}
