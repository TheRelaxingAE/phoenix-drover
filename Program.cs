using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;

[assembly: AssemblyTitle("Phoenix Drover")]
[assembly: AssemblyDescription("Direct mode installer for Discord Phoenix")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

internal static class Package
{
    internal static readonly string[] Names = { "CoreMessaging.dll", "drover.ini", "drover-packet.bin" };
    internal const string Backup = ".phoenix-direct-backup";
    internal static byte[] Bytes(string name)
    {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var output = new MemoryStream()) {
            if (input == null) throw new IOException("Missing bundled file: " + name);
            input.CopyTo(output); return output.ToArray();
        }
    }
    internal static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)); }
    internal static bool Valid(string dir) {
        return Directory.Exists(dir) && Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar)).StartsWith("phoenix-", StringComparison.OrdinalIgnoreCase)
            && new[] { "Discord.exe", "DiscordCanary.exe", "DiscordPTB.exe" }.Any(n => File.Exists(Path.Combine(dir, n)));
    }
    internal static bool Owned(string dir) {
        string path = Path.Combine(dir, Backup, "manifest.txt");
        return File.Exists(path) && File.ReadAllLines(path).FirstOrDefault() == "PhoenixDirect/1";
    }
    internal static bool Installed(string dir) {
        return Names.All(n => File.Exists(Path.Combine(dir, n)) && Hash(File.ReadAllBytes(Path.Combine(dir, n))) == Hash(Bytes(n))) && Media.Installed(dir);
    }
    static Dictionary<string, byte[]> ReadFiles(string dir) {
        return Names.ToDictionary(n => n, n => {
            string path = Path.Combine(dir, n);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        });
    }
    internal static bool PreviousReleaseInstalled(string dir) {
        return MatchesPreviousRelease(ReadFiles(dir));
    }
    static bool MatchesPreviousRelease(Dictionary<string, byte[]> files) {
        if (files.Values.Any(bytes => bytes == null)) return false;

        // SHA-256 of the embedded files from the two published Windows installers.
        string dll = Hash(files["CoreMessaging.dll"]);
        return (dll == "45-5B-5A-3B-CB-42-60-4D-3E-5F-BD-B9-32-11-71-04-89-92-9E-D1-64-CA-08-8E-6D-80-EF-33-2E-09-9C-C5"    // v1.2.0
             || dll == "5C-A0-73-E5-99-03-21-CE-D1-32-09-D8-3B-F7-7F-0B-63-8D-1A-FB-5E-54-D2-AD-03-87-59-64-EE-5D-58-50") // v1.2.1
            && Hash(files["drover.ini"]) == "21-79-E1-07-2F-80-E3-64-AD-46-C8-83-B4-35-C6-E0-12-5C-04-53-93-EB-0A-08-AA-DB-8F-5A-05-03-C0-7C"
            && Hash(files["drover-packet.bin"]) == "F4-58-9C-57-74-9F-95-6B-B3-05-38-19-7A-52-1D-70-05-F8-B0-A8-72-3B-47-07-E7-24-05-E5-1D-DA-C5-0A";
    }
    internal static void CheckClosed() {
        foreach (var p in Process.GetProcesses()) {
            using (p) {
                string name;
                try { name = p.ProcessName; } catch { continue; }
                if (new[] { "Discord", "DiscordCanary", "DiscordPTB", "discord_media_core", "discord_media" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                    throw new IOException("Quit Discord from its tray icon, then try again.");
            }
        }
    }
    internal static void Install(string dir) {
        if (!Valid(dir)) throw new IOException("Choose the phoenix-version folder that contains Discord.exe.");
        string backup = Path.Combine(dir, Backup);
        if (Directory.Exists(backup)) throw new IOException("A previous backup exists. Remove Direct Mode first, or restore that backup before trying again.");
        var originals = ReadFiles(dir);
        Directory.CreateDirectory(backup);
        try {
            foreach (var pair in originals) if (pair.Value != null) File.WriteAllBytes(Path.Combine(backup, pair.Key), pair.Value);
            File.WriteAllLines(Path.Combine(backup, "manifest.txt"), new[] { "PhoenixDirect/1" }.Concat(originals.Where(p => p.Value != null).Select(p => p.Key)).ToArray());
            foreach (string name in Names) File.WriteAllBytes(Path.Combine(dir, name), Bytes(name));
            Media.Install(dir);
            if (!Installed(dir)) throw new IOException("File verification failed.");
        } catch (Exception error) {
            try {
                if (Media.Owned(dir)) Media.Remove(dir);
                foreach (var pair in originals) {
                    string path = Path.Combine(dir, pair.Key);
                    if (pair.Value != null) File.WriteAllBytes(path, pair.Value); else if (File.Exists(path)) File.Delete(path);
                }
                Directory.Delete(backup, true);
            } catch { throw new IOException("Installation failed. Your original files remain in " + backup + ". Restore them before retrying.", error); }
            throw;
        }
    }
    internal static void Remove(string dir) {
        if (!Valid(dir) || !Owned(dir)) throw new IOException("No installation managed by this app was found in that folder.");
        string backup = Path.Combine(dir, Backup);
        var installed = ReadFiles(dir);
        bool matchesCurrent = Names.All(n => installed[n] != null && Hash(installed[n]) == Hash(Bytes(n)));
        if (!matchesCurrent && !MatchesPreviousRelease(installed))
            throw new IOException("The installed files are missing or unrecognized. Your backup is in " + backup + ". Use the original installer or restore the backup manually after saving any changes.");
        if (Media.Owned(dir)) Media.Validate(dir);
        var originalNames = File.ReadAllLines(Path.Combine(backup, "manifest.txt")).Skip(1).ToArray();
        if (originalNames.Any(n => !Names.Contains(n)) || originalNames.Distinct().Count() != originalNames.Length)
            throw new IOException("The backup manifest is invalid.");
        var originals = originalNames.ToDictionary(n => n, n => File.ReadAllBytes(Path.Combine(backup, n)));
        Media.Remove(dir);
        try {
            foreach (string name in Names) {
                if (originals.ContainsKey(name)) File.WriteAllBytes(Path.Combine(dir, name), originals[name]);
                else File.Delete(Path.Combine(dir, name));
            }
        } catch {
            foreach (string name in Names) { try { File.WriteAllBytes(Path.Combine(dir, name), installed[name]); } catch { } }
            throw;
        }
        Directory.Delete(backup, true);
    }
    internal static string[] Discover() {
        var dirs = new List<string>();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string product in new[] { "Discord", "DiscordCanary", "DiscordPTB" }) {
            string root = Path.Combine(local, product);
            try { if (Directory.Exists(root)) dirs.AddRange(Directory.GetDirectories(root, "phoenix-*").Where(Valid)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return dirs.OrderByDescending(p => { Version v; return Version.TryParse(Path.GetFileName(p).Substring(8), out v) ? v : new Version(); }).ToArray();
    }
    internal static void SelfTest() {
        string root = Path.Combine(Path.GetTempPath(), "PhoenixDirect-test-" + Guid.NewGuid().ToString("N"));
        string dir = Path.Combine(root, "phoenix-0.0.0");
        Directory.CreateDirectory(dir);
        try {
            File.WriteAllText(Path.Combine(dir, "Discord.exe"), "test fixture");
            File.WriteAllText(Path.Combine(dir, "drover.ini"), "original settings");
            Install(dir);
            if (!Owned(dir) || !Installed(dir)) throw new Exception("Install verification failed");
            if (Hash(Bytes("drover-packet.bin")) != "F4-58-9C-57-74-9F-95-6B-B3-05-38-19-7A-52-1D-70-05-F8-B0-A8-72-3B-47-07-E7-24-05-E5-1D-DA-C5-0A") throw new Exception("Working voice prefix packet missing");
            if (System.Text.Encoding.UTF8.GetString(Bytes("drover.ini")).Contains("127.0.0.1")) throw new Exception("Proxy enabled");
            bool rejected = false; try { Install(dir); } catch (IOException) { rejected = true; }
            if (!rejected) throw new Exception("Backup overwrite allowed");
            File.WriteAllText(Path.Combine(dir, "drover.ini"), "changed");
            rejected = false; try { Remove(dir); } catch (IOException) { rejected = true; }
            if (!rejected || !Directory.Exists(Path.Combine(dir, Backup))) throw new Exception("Changed-file protection failed");
            File.WriteAllBytes(Path.Combine(dir, "drover.ini"), Bytes("drover.ini"));
            Remove(dir);
            if (File.ReadAllText(Path.Combine(dir, "drover.ini")) != "original settings" || File.Exists(Path.Combine(dir, Names[0])) || Directory.Exists(Path.Combine(dir, Backup))) throw new Exception("Restore failed");
            File.Delete(Path.Combine(dir, "drover.ini"));
            Install(dir); Remove(dir);
            if (Names.Any(n => File.Exists(Path.Combine(dir, n)))) throw new Exception("Clean uninstall failed");
            // Exercise automatic media detection and preservation using a PE
            // fixture with the supported single-export layout; never execute it.
            string media = Path.Combine(dir, "discord_media_core.dll");
            File.WriteAllText(Path.Combine(dir, "discord_media.exe"), "fixture");
            File.WriteAllText(media, "unsupported layout");
            rejected = false; try { Install(dir); } catch (IOException) { rejected = true; }
            if (!rejected || File.ReadAllText(media) != "unsupported layout" || Owned(dir)) throw new Exception("Unsupported media rollback failed");
            File.WriteAllBytes(media, Bytes("discord_media_core.dll"));
            if (!Media.Supports(media)) throw new Exception("Media export detection failed");
            Install(dir);
            if (!Installed(dir) || !Media.Owned(dir)) throw new Exception("Separate media install failed");
            File.AppendAllText(media, "changed");
            rejected = false; try { Remove(dir); } catch (IOException) { rejected = true; }
            if (!rejected || !Owned(dir) || !Media.Owned(dir)) throw new Exception("Media changed-file protection failed");
            File.WriteAllBytes(media, Bytes("discord_media_core.dll"));
            Remove(dir);
            if (Media.Owned(dir) || File.Exists(Path.Combine(dir, "phoenix_drover_media_original.dll")) || Hash(File.ReadAllBytes(media)) != Hash(Bytes("discord_media_core.dll"))) throw new Exception("Media restore failed");
            File.WriteAllText(Path.Combine(dir, "test-result.txt"), "passed");
        } finally { Directory.Delete(root, true); }
    }
}

internal sealed class GlassButton : Button
{
    bool hover;
    internal GlassButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; Font = new Font("Segoe UI Semibold", 10); SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        using (var path = MainForm.Round(r, 9))
        using (var fill = new LinearGradientBrush(r, Color.FromArgb(hover ? 239 : 222, hover ? 239 : 222, hover ? 241 : 225), Color.FromArgb(hover ? 215 : 198, hover ? 215 : 198, hover ? 219 : 204), 90f))
        using (var edge = new Pen(Color.FromArgb(235, 235, 239))) { e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path); }
        TextRenderer.DrawText(e.Graphics, Text, Font, r, Enabled ? Color.FromArgb(28, 28, 31) : Color.FromArgb(105, 105, 110), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

internal sealed class MainForm : Form
{
    readonly List<string> folders = new List<string>();
    string selectedPath;
    readonly GlassButton action = new GlassButton();
    readonly Label status = new Label();
    readonly Label note = new Label();
    readonly Label folderLabel = new Label();
    readonly Timer refreshTimer = new Timer { Interval = 3000 };
    readonly ToolTip tips = new ToolTip();
    bool active;
    bool working;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    void DragWindow(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } }
    internal MainForm() {
        Text = "Phoenix Drover";
        FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(392,300); MinimumSize = MaximumSize = Size;
        BackColor = Color.FromArgb(30, 30, 33); ForeColor = Color.FromArgb(239, 239, 242);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10); DoubleBuffered = true; AutoScaleDimensions = new SizeF(96,96); AutoScaleMode = AutoScaleMode.Dpi;
        var title = Label("Phoenix Drover", 17, 70, 22, 245, 32, Color.FromArgb(236,236,240));
        title.Font = new Font("Segoe UI Semibold", 17);
        title.MouseDown += DragWindow; MouseDown += DragWindow;
        var close = new Label { Text = "\u00d7", TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI",14), ForeColor = Color.FromArgb(127,127,137), BackColor = Color.Transparent, Cursor = Cursors.Hand };
        close.SetBounds(350,12,28,28); close.Click += delegate { Close(); }; Controls.Add(close);
        Label("Discord / Direct mode", 9, 71, 54, 245, 20, Color.FromArgb(133,133,144));
        status.SetBounds(44, 110, 320, 29); status.Font = new Font("Segoe UI Semibold", 14); status.BackColor = Color.Transparent; Controls.Add(status);
        note.SetBounds(28, 147, 336, 36); note.Font = new Font("Segoe UI", 9); note.ForeColor = Color.FromArgb(145,145,155); note.BackColor = Color.Transparent; Controls.Add(note);
        action.SetBounds(28, 192, 336, 44); action.Click += Toggle; Controls.Add(action);
        folderLabel.SetBounds(28, 256, 278, 22); folderLabel.Font = new Font("Segoe UI", 8.5f); folderLabel.ForeColor = Color.FromArgb(130,130,141); folderLabel.BackColor = Color.Transparent; folderLabel.AutoEllipsis = true; Controls.Add(folderLabel);
        var browse = new LinkLabel { Text = "Change", LinkColor = Color.FromArgb(177,177,187), ActiveLinkColor = Color.White, VisitedLinkColor = Color.FromArgb(177,177,187), BackColor = Color.Transparent, AutoSize = true, Font = new Font("Segoe UI",8.5f), LinkBehavior = LinkBehavior.HoverUnderline };
        browse.SetBounds(316,256,52,22); browse.Click += ChooseFolder; Controls.Add(browse);
        folders.AddRange(Package.Discover());
        selectedPath = folders.FirstOrDefault();
        RefreshState();
        refreshTimer.Tick += delegate { RefreshState(); }; refreshTimer.Start();
    }
    protected override void Dispose(bool disposing) { if (disposing) { refreshTimer.Dispose(); tips.Dispose(); } base.Dispose(disposing); }
    void ChooseFolder(object sender, EventArgs e) {
        if (working) return;
        var menu = new ContextMenuStrip { BackColor = Color.FromArgb(39,39,44), ForeColor = ForeColor, ShowImageMargin = false };
        menu.Closed += delegate { menu.Dispose(); };
        foreach (string candidate in Package.Discover()) {
            string path = candidate;
            var item = new ToolStripMenuItem(Path.GetFileName(Path.GetDirectoryName(path)) + " / " + Path.GetFileName(path)) { Checked = path == Selected };
            item.Click += delegate { if (!folders.Contains(path)) folders.Add(path); selectedPath = path; RefreshState(); }; menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Browse folder...", null, Browse);
        menu.Show((Control)sender, new Point(0,22));
    }
    Label Label(string text, float size, int x, int y, int width, int height, Color color) {
        var l = new Label { Text = text, Font = new Font("Segoe UI", size), ForeColor = color, BackColor = Color.Transparent };
        l.SetBounds(x,y,width,height); Controls.Add(l); return l;
    }
    internal static GraphicsPath Round(Rectangle r, int radius) {
        int d = radius * 2; var p = new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90); p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        try { int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); int corner = 2; DwmSetWindowAttribute(Handle, 33, ref corner, 4); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(39,39,44), Color.FromArgb(23,23,27), 70f)) g.FillRectangle(bg, ClientRectangle);
        float scale = DeviceDpi / 96f; g.ScaleTransform(scale,scale);
        using (var border = new Pen(Color.FromArgb(66,66,73))) g.DrawRectangle(border,0,0,391,299);
        using (var line = new Pen(Color.FromArgb(52,52,59))) { g.DrawLine(line,28,91,364,91); g.DrawLine(line,28,248,364,248); }
        using (var p = Round(new Rectangle(28,28,29,29),8)) using (var b = new LinearGradientBrush(new Rectangle(28,28,29,29),Color.FromArgb(81,81,90),Color.FromArgb(45,45,52),90f)) using (var pen = new Pen(Color.FromArgb(112,112,123))) { g.FillPath(b,p); g.DrawPath(pen,p); }
        using (var mark = new Pen(Color.FromArgb(222,222,229),1.6f)) { g.DrawLines(mark,new[] {new Point(38,49),new Point(38,36),new Point(47,36),new Point(47,42),new Point(38,42)}); }
        using (var dot = new SolidBrush(active ? Color.FromArgb(221,221,229) : Color.FromArgb(98,98,109))) g.FillEllipse(dot,29,121,6,6);
    }
    string Selected { get { return selectedPath; } }
    void RefreshState() {
        if (working) return;
        string path = Selected;
        bool valid = path != null && Package.Valid(path);
        bool owned = valid && Package.Owned(path);
        bool installed = valid && Package.Installed(path);
        bool previousRelease = owned && !installed && Package.PreviousReleaseInstalled(path);
        action.Enabled = valid;
        bool loaded = false, running = false, unavailable = false;
        if (valid && installed) foreach (string name in (Media.Required(path) ? new[] { "discord_media" } : new[] { "Discord", "DiscordCanary", "DiscordPTB" })) foreach (var process in Process.GetProcessesByName(name)) using (process) {
            try {
                if (!string.Equals(Path.GetDirectoryName(process.MainModule.FileName),path,StringComparison.OrdinalIgnoreCase)) continue;
                running = true;
                foreach (ProcessModule module in process.Modules) if (string.Equals(module.FileName,Path.Combine(path,"CoreMessaging.dll"),StringComparison.OrdinalIgnoreCase)) { loaded = true; break; }
            } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { unavailable = true; }
        }
        active = loaded;
        status.Text = !valid ? "Phoenix not found" : loaded ? "Loaded in Discord" : installed ? "Installed" : owned ? "Files changed" : "Not installed";
        note.Text = !valid ? "Select your Phoenix installation to get started." : owned && !installed ? "Your original files are backed up. Restore them before reinstalling." : loaded ? "Direct mode is loaded in the voice process. Test a call." : installed ? unavailable ? "Installed. Runtime status is unavailable." : running ? "Restart Discord to load Direct mode." : "Open Discord. Direct mode loads automatically." : "Quit Discord, then enable Direct mode.";
        action.Text = owned ? "Disable Direct Mode" : installed ? "Already installed" : "Enable Direct Mode";
        if (previousRelease) {
            status.Text = "Older release installed";
            note.Text = "Disable Direct Mode, then enable it again to upgrade.";
        }
        if (installed && !owned) { action.Enabled = false; note.Text = "These files were installed outside this app."; }
        folderLabel.Text = valid ? Path.GetFileName(Path.GetDirectoryName(path)) + " / " + Path.GetFileName(path).Replace("phoenix-", "") : "No installation selected";
        tips.SetToolTip(folderLabel,path ?? "Choose your Phoenix folder");
        Invalidate();
    }
    void Browse(object sender, EventArgs e) {
        using (var dialog = new FolderBrowserDialog { Description = "Select the phoenix-version folder containing Discord.exe", ShowNewFolderButton = false }) {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!Package.Valid(dialog.SelectedPath)) { MessageBox.Show(this,"Choose the phoenix-version folder that contains Discord.exe.",Text,MessageBoxButtons.OK,MessageBoxIcon.Information); return; }
            if (!folders.Contains(dialog.SelectedPath)) folders.Add(dialog.SelectedPath);
            selectedPath = dialog.SelectedPath; RefreshState();
        }
    }
    void Toggle(object sender, EventArgs e) {
        string path = Selected;
        if (path == null || working) return;
        string success = null;
        try {
            working = true; action.Enabled = false; UseWaitCursor = true;
            Package.CheckClosed();
            bool removing = Package.Owned(path);
            if (removing) Package.Remove(path); else Package.Install(path);
            working = false; RefreshState();
            success = removing ? "Original files restored. You can open Discord." : "Installed. Open Discord and test a voice channel.";
        } catch (Exception ex) { MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information); }
        finally { working = false; UseWaitCursor = false; RefreshState(); if (success != null) note.Text = success; }
    }
}

internal static class Program
{
    [STAThread] static int Main(string[] args) {
        if (args.Contains("--self-test")) {
            try { Package.SelfTest(); return 0; } catch (Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test-error.txt"),e.ToString()); return 1; }
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 2 && args[0] == "--preview") {
            using (var form = new MainForm()) {
                form.Show(); Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty,bitmap.Size)); bitmap.Save(args[1]); }
                form.Close();
            }
            return 0;
        }
        Application.Run(new MainForm()); return 0;
    }
}
