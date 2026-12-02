using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PicLingo.Installation
{
    internal sealed class SetupOptions
    {
        internal string Directory = Product.DefaultDirectory;
        internal bool Silent;
        internal bool Launch = true;
        internal bool Desktop = true;
        internal bool StartMenu = true;
        internal bool Register = true;
        internal bool VerifyPayload;
        internal bool CheckDirectory;
        internal string Log = Path.Combine(Path.GetTempPath(), "PicLingo-setup.log");
    }

    internal sealed class PayloadEntry
    {
        internal ZipArchiveEntry Entry;
        internal string Name;
    }

    internal static class SetupEngine
    {
        internal static Stream OpenPayload()
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PicLingo.Payload.zip");
            if (stream == null) throw new InvalidOperationException("Installer payload resource is missing. Please obtain a complete installer.");
            try
            {
                string expected;
                using (Stream checksum = Assembly.GetExecutingAssembly().GetManifestResourceStream("PicLingo.Payload.sha256"))
                {
                    if (checksum == null) throw new InvalidOperationException("Installer integrity checksum is missing.");
                    using (StreamReader reader = new StreamReader(checksum, Encoding.ASCII)) expected = reader.ReadToEnd().Trim();
                }
                string actual;
                using (SHA256 hash = SHA256.Create()) actual = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
                if (!String.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Installer integrity verification failed; the file may be corrupted. Please download the installer again.");
                stream.Position = 0;
            }
            catch { stream.Dispose(); throw; }
            return stream;
        }

        private static List<PayloadEntry> InspectArchive(ZipArchive archive)
        {
            List<PayloadEntry> files = new List<PayloadEntry>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            if (archive.Entries.Count > 15000) throw new InvalidOperationException("Installer package contains an abnormal number of files. Please obtain a fresh installer.");
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string raw = entry.FullName.Replace('\\', '/');
                bool directory = raw.EndsWith("/", StringComparison.Ordinal);
                string safe = Safety.RelativeFile(directory ? raw.TrimEnd('/') : raw);
                if ((((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Installer package contains symbolic links. Installation stopped.");
                if (String.Equals(safe, Product.Marker, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Installer package contains the reserved installation manifest name.");
                if (!names.Add(safe)) throw new InvalidOperationException("Installer package contains duplicate file path: " + safe);
                if (directory) continue;
                if (entry.Length < 0 || entry.Length > 768L * 1024 * 1024) throw new InvalidOperationException("Installer package contains a file with an invalid size.");
                total = checked(total + entry.Length);
                if (total > 2048L * 1024 * 1024) throw new InvalidOperationException("Extracted installer size exceeds 2 GB. Installation stopped.");
                files.Add(new PayloadEntry { Entry = entry, Name = safe });
            }
            HashSet<string> actualFiles = new HashSet<string>(files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (string required in new string[] { Product.Executable, Product.Uninstaller, "assets/app.ico" })
                if (!actualFiles.Contains(required)) throw new InvalidOperationException("Installer package is incomplete; missing: " + required);
            foreach (PayloadEntry file in files)
            {
                string parent = file.Name;
                while (parent.IndexOf('/') >= 0)
                {
                    parent = parent.Substring(0, parent.LastIndexOf('/'));
                    if (actualFiles.Contains(parent)) throw new InvalidOperationException("File and folder name conflict in installer package: " + parent);
                }
            }
            return files;
        }

        internal static void Verify()
        {
            try
            {
                using (Stream resource = OpenPayload())
                using (ZipArchive archive = new ZipArchive(resource, ZipArchiveMode.Read, false))
                {
                    List<PayloadEntry> entries = InspectArchive(archive);
                    byte[] buffer = new byte[65536];
                    foreach (PayloadEntry file in entries)
                    {
                        long bytes = 0;
                        using (Stream input = file.Entry.Open())
                        {
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                bytes += read;
                                if (bytes > file.Entry.Length) throw new InvalidDataException("File size mismatch: " + file.Name);
                            }
                        }
                        if (bytes != file.Entry.Length) throw new InvalidDataException("File size mismatch: " + file.Name);
                    }
                }
            }
            catch (InvalidDataException ex) { throw new InvalidOperationException("Installer package is corrupted. Please download the installer again.", ex); }
        }

        internal static void Install(SetupOptions options, Action<int, string> progress)
        {
            progress(2, "Checking installation directory...");
            DestinationState destination = Safety.InspectDestination(options.Directory, options.Register);
            options.Directory = destination.Directory;
            if (options.Desktop) Shortcuts.Check(Product.DesktopShortcut, destination.Directory);
            if (options.StartMenu) Shortcuts.Check(Product.MenuShortcut, destination.Directory);

            string scratch = Path.Combine(Path.GetTempPath(), "PicLingoSetup-" + Guid.NewGuid().ToString("N"));
            string stage = Path.Combine(scratch, "payload");
            string backup = Path.Combine(scratch, "backup");
            Directory.CreateDirectory(stage);
            Directory.CreateDirectory(backup);
            List<string> files = new List<string>();
            List<string> changed = new List<string>();
            List<string> saved = new List<string>();
            List<string> createdDirectories = new List<string>();
            Dictionary<string, byte[]> shortcutBackup = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            RegistrySnapshot registry = null;
            bool registryTouched = false;
            bool filesTouched = false;
            bool keepScratch = false;
            string previousMarker = File.Exists(Path.Combine(destination.Directory, Product.Marker)) ? File.ReadAllText(Path.Combine(destination.Directory, Product.Marker), Encoding.UTF8) : null;
            string markerTemporary = null;
            long bytes = 0;
            try
            {
                progress(8, "Verifying and extracting application files...");
                try
                {
                    using (Stream resource = OpenPayload())
                    using (ZipArchive archive = new ZipArchive(resource, ZipArchiveMode.Read, false))
                    {
                        List<PayloadEntry> entries = InspectArchive(archive);
                        for (int index = 0; index < entries.Count; index++)
                        {
                            PayloadEntry file = entries[index];
                            string staged = Safety.Child(stage, file.Name);
                            Directory.CreateDirectory(Path.GetDirectoryName(staged));
                            using (Stream input = file.Entry.Open())
                            using (FileStream output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                input.CopyTo(output);
                            if (new FileInfo(staged).Length != file.Entry.Length) throw new InvalidDataException("File size mismatch: " + file.Name);
                            files.Add(file.Name);
                            bytes += file.Entry.Length;
                            progress(8 + (int)(42.0 * (index + 1) / entries.Count), "Verifying and extracting application files...");
                        }
                    }
                }
                catch (InvalidDataException ex) { throw new InvalidOperationException("Installer package is corrupted. Please download the installer again.", ex); }

                progress(51, "Checking file locks...");
                destination = Safety.InspectDestination(destination.Directory, options.Register);
                HashSet<string> previousFiles = destination.Previous == null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(destination.Previous.Files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    string target = Safety.Child(destination.Directory, file);
                    Safety.NoReparsePoints(target);
                    if (Directory.Exists(target)) throw new InvalidOperationException("A folder with the same name exists at the application file path: " + target);
                    if (File.Exists(target) && !previousFiles.Contains(file))
                        throw new InvalidOperationException("An existing user file with the same name was found and not overwritten: " + target);
                    string parent = Path.GetDirectoryName(target);
                    while (!Safety.EqualPath(parent, destination.Directory))
                    {
                        if (File.Exists(parent)) throw new InvalidOperationException("Application folder path is occupied by a file: " + parent);
                        parent = Path.GetDirectoryName(parent);
                    }
                }
                List<string> affected = files.Concat(previousFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (string file in affected) Safety.EnsureFileAvailable(Safety.Child(destination.Directory, file));
                Safety.EnsureFileAvailable(Path.Combine(destination.Directory, Product.Marker));
                if (options.Register) registry = RegistrySnapshot.Capture();
                if (options.Desktop) shortcutBackup[Product.DesktopShortcut] = File.Exists(Product.DesktopShortcut) ? File.ReadAllBytes(Product.DesktopShortcut) : null;
                if (options.StartMenu) shortcutBackup[Product.MenuShortcut] = File.Exists(Product.MenuShortcut) ? File.ReadAllBytes(Product.MenuShortcut) : null;

                progress(55, "Installing PicLingo...");
                foreach (string file in affected)
                {
                    string target = Safety.Child(destination.Directory, file);
                    if (File.Exists(target))
                    {
                        string savedPath = Safety.Child(backup, file);
                        Directory.CreateDirectory(Path.GetDirectoryName(savedPath));
                        File.Copy(target, savedPath, false);
                        saved.Add(file);
                    }
                }
                EnsureDirectory(destination.Directory, createdDirectories);
                filesTouched = true;
                for (int index = 0; index < files.Count; index++)
                {
                    string file = files[index];
                    string target = Safety.Child(destination.Directory, file);
                    EnsureDirectory(Path.GetDirectoryName(target), createdDirectories);
                    Safety.NoReparsePoints(target);
                    changed.Add(file);
                    File.Copy(Safety.Child(stage, file), target, true);
                    progress(55 + (int)(30.0 * (index + 1) / files.Count), "Installing PicLingo...");
                }
                HashSet<string> newFiles = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                foreach (string old in previousFiles)
                {
                    if (!newFiles.Contains(old) && File.Exists(Safety.Child(destination.Directory, old)))
                    {
                        changed.Add(old);
                        File.Delete(Safety.Child(destination.Directory, old));
                    }
                }
                InstallManifest manifest = new InstallManifest
                {
                    ProductId = Product.Id,
                    Version = Product.Version,
                    InstallPath = destination.Directory,
                    InstalledUtc = DateTime.UtcNow.ToString("o"),
                    Files = files.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList(),
                    DesktopShortcut = options.Desktop || (destination.Previous != null && destination.Previous.DesktopShortcut),
                    StartMenuShortcut = options.StartMenu || (destination.Previous != null && destination.Previous.StartMenuShortcut),
                    Registered = options.Register || (destination.Previous != null && destination.Previous.Registered)
                };
                string marker = Path.Combine(destination.Directory, Product.Marker);
                markerTemporary = marker + ".tmp-" + Guid.NewGuid().ToString("N");
                File.WriteAllText(markerTemporary, new JavaScriptSerializer().Serialize(manifest), new UTF8Encoding(false));
                if (File.Exists(marker)) File.Delete(marker);
                File.Move(markerTemporary, marker);
                markerTemporary = null;

                progress(89, "Creating shortcuts...");
                if (options.Desktop) Shortcuts.Write(Product.DesktopShortcut, destination.Directory);
                if (options.StartMenu) Shortcuts.Write(Product.MenuShortcut, destination.Directory);
                progress(95, "Registering uninstall information...");
                if (options.Register)
                {
                    registryTouched = true;
                    Registration.Write(destination.Directory, bytes);
                }
                Safety.DeleteEmptyDirectories(destination.Directory, previousFiles);
                progress(100, "Installation complete. You are ready to translate images.");
            }
            catch (Exception original)
            {
                List<string> rollbackErrors = new List<string>();
                if (registryTouched && registry != null) TryRollback(delegate { registry.Restore(); }, rollbackErrors);
                foreach (KeyValuePair<string, byte[]> shortcut in shortcutBackup)
                {
                    KeyValuePair<string, byte[]> entry = shortcut;
                    TryRollback(delegate
                    {
                        if (entry.Value == null) Shortcuts.RemoveOwned(entry.Key, destination.Directory);
                        else File.WriteAllBytes(entry.Key, entry.Value);
                    }, rollbackErrors);
                }
                if (filesTouched)
                {
                    foreach (string file in changed.Distinct(StringComparer.OrdinalIgnoreCase).Reverse())
                    {
                        string relative = file;
                        TryRollback(delegate
                        {
                            string target = Safety.Child(destination.Directory, relative);
                            if (saved.Contains(relative, StringComparer.OrdinalIgnoreCase)) File.Copy(Safety.Child(backup, relative), target, true);
                            else if (File.Exists(target)) File.Delete(target);
                        }, rollbackErrors);
                    }
                    TryRollback(delegate
                    {
                        string marker = Path.Combine(destination.Directory, Product.Marker);
                        if (previousMarker == null) { if (File.Exists(marker)) File.Delete(marker); }
                        else File.WriteAllText(marker, previousMarker, new UTF8Encoding(false));
                    }, rollbackErrors);
                    if (markerTemporary != null) TryRollback(delegate { if (File.Exists(markerTemporary)) File.Delete(markerTemporary); }, rollbackErrors);
                    foreach (string directory in createdDirectories.OrderByDescending(p => p.Length))
                    {
                        string item = directory;
                        TryRollback(delegate { if (Directory.Exists(item) && !Directory.EnumerateFileSystemEntries(item).Any()) Directory.Delete(item, false); }, rollbackErrors);
                    }
                }
                if (rollbackErrors.Count > 0)
                {
                    keepScratch = true;
                    throw new InvalidOperationException(Errors.Message(original) + "\r\nIssues occurred during rollback. Please keep this information:\r\n" + String.Join("\r\n", rollbackErrors) + "\r\nBackup location: " + backup, original);
                }
                throw;
            }
            finally
            {
                // Scratch contains only files created by this process. Never recurse over the chosen install directory.
                try { if (!keepScratch && Directory.Exists(scratch)) Directory.Delete(scratch, true); }
                catch { }
            }
        }

        private static void TryRollback(Action action, List<string> errors)
        {
            try { action(); } catch (Exception ex) { errors.Add(ex.Message); }
        }

        private static void EnsureDirectory(string directory, List<string> created)
        {
            if (Directory.Exists(directory)) return;
            List<string> missing = new List<string>();
            string item = directory;
            while (!Directory.Exists(item))
            {
                if (File.Exists(item)) throw new InvalidOperationException("A file with the same name already exists where a folder needs to be created: " + item);
                missing.Add(item);
                item = Path.GetDirectoryName(item);
            }
            for (int index = missing.Count - 1; index >= 0; index--)
            {
                Directory.CreateDirectory(missing[index]);
                created.Add(missing[index]);
            }
        }
    }

    internal sealed class HeroPanel : Panel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(22, 39, 79), Color.FromArgb(24, 78, 110), 90f))
                e.Graphics.FillRectangle(brush, ClientRectangle);
            using (Pen pen = new Pen(Color.FromArgb(48, 255, 255, 255), 1))
            {
                e.Graphics.DrawEllipse(pen, -90, 210, 330, 330);
                e.Graphics.DrawEllipse(pen, 105, -110, 270, 270);
            }
            using (SolidBrush surface = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) e.Graphics.FillRectangle(surface, 34, 188, 226, 148);
            using (Font big = new Font("Segoe UI", 32, FontStyle.Bold))
            using (Font body = new Font("Segoe UI", 10.5f))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush muted = new SolidBrush(Color.FromArgb(191, 215, 234)))
            {
                e.Graphics.DrawString("A", big, white, 56, 202);
                e.Graphics.DrawString("→", big, muted, 118, 202);
                e.Graphics.DrawString("Ω", big, white, 180, 202);
                e.Graphics.DrawString("The world inside images,\r\ntranslated into any language.", body, muted, 46, 282);
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly SetupOptions options;
        private TextBox directory;
        private CheckBox desktop;
        private CheckBox menu;
        private CheckBox launch;
        private Button install;
        private Button browse;
        private Button cancel;
        private ProgressBar progress;
        private Label status;
        private bool busy;
        private bool completed;

        internal SetupForm(SetupOptions options)
        {
            this.options = options;
            Text = Product.Name + " · Setup";
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(880, 554);
            MinimumSize = MaximumSize = Size;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(248, 250, 253);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            HeroPanel hero = new HeroPanel { Dock = DockStyle.Left, Width = 292 };
            hero.Controls.Add(new Label { Text = "PicLingo", Location = new Point(34, 37), AutoSize = true, Font = new Font("Segoe UI", 25, FontStyle.Bold), ForeColor = Color.White, BackColor = Color.Transparent });
            hero.Controls.Add(new Label { Text = "Image Translation Studio", Location = new Point(36, 93), AutoSize = true, Font = new Font("Segoe UI", 12), ForeColor = Color.FromArgb(157, 217, 234), BackColor = Color.Transparent });
            hero.Controls.Add(new Label { Text = "Batch Import  ·  OCR  ·  Multilingual Render", Location = new Point(28, 480), Size = new Size(256, 40), Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(184, 211, 233), BackColor = Color.Transparent });
            Controls.Add(hero);
            AddLabel("Images Beyond Language", 328, 40, 24, true, Color.FromArgb(23, 38, 64));
            AddLabel("Welcome to PicLingo Setup", 331, 98, 11, false, Color.FromArgb(94, 108, 130));
            AddLabel("Install Location", 331, 155, 10, true, Color.FromArgb(45, 61, 85));
            directory = new TextBox { Text = options.Directory, Location = new Point(333, 185), Size = new Size(398, 31), BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(directory);
            browse = MakeButton("Browse...", 743, 182, 95, 35, false);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose an empty folder or an existing PicLingo installation folder", SelectedPath = directory.Text, ShowNewFolderButton = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) directory.Text = dialog.SelectedPath;
            };
            AddLabel("Installs for the current Windows user only. No administrator privileges required.", 332, 225, 9, false, Color.FromArgb(116, 128, 146));
            desktop = new CheckBox { Text = "Create a desktop shortcut", Checked = options.Desktop, Location = new Point(333, 273), AutoSize = true };
            menu = new CheckBox { Text = "Add to Start Menu", Checked = options.StartMenu, Location = new Point(333, 309), AutoSize = true };
            launch = new CheckBox { Text = "Launch PicLingo after installation", Checked = options.Launch, Location = new Point(333, 345), AutoSize = true };
            Controls.AddRange(new Control[] { desktop, menu, launch });
            progress = new ProgressBar { Location = new Point(333, 400), Size = new Size(505, 6), Style = ProgressBarStyle.Continuous };
            status = new Label { Text = "Ready · Version " + Product.Version, Location = new Point(331, 416), Size = new Size(508, 42), ForeColor = Color.FromArgb(109, 122, 143) };
            Controls.Add(progress); Controls.Add(status);
            install = MakeButton("Install", 652, 477, 186, 44, true);
            install.Click += delegate { if (completed) Finish(); else BeginInstallation(); };
            cancel = MakeButton("Cancel", 536, 477, 100, 44, false);
            cancel.Click += delegate { Close(); };
            FormClosing += delegate(object sender, FormClosingEventArgs args) { if (busy) args.Cancel = true; };
        }

        private void AddLabel(string text, int x, int y, float size, bool bold, Color color)
        {
            Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y), Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color });
        }

        private Button MakeButton(string text, int x, int y, int width, int height, bool primary)
        {
            Button button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, height), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, BackColor = primary ? Color.FromArgb(25, 106, 229) : Color.White, ForeColor = primary ? Color.White : Color.FromArgb(56, 71, 91) };
            button.FlatAppearance.BorderColor = primary ? button.BackColor : Color.FromArgb(216, 223, 232);
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            Controls.Add(button);
            return button;
        }

        private void BeginInstallation()
        {
            options.Directory = directory.Text;
            options.Desktop = desktop.Checked;
            options.StartMenu = menu.Checked;
            options.Launch = launch.Checked;
            try { Safety.InspectDestination(options.Directory, options.Register); }
            catch (Exception ex) { MessageBox.Show(this, Errors.Message(ex), "Choose a Valid Install Location", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            busy = true;
            directory.Enabled = browse.Enabled = desktop.Enabled = menu.Enabled = launch.Enabled = install.Enabled = cancel.Enabled = false;
            install.Text = "Installing...";
            Thread worker = new Thread(delegate()
            {
                try
                {
                    SetupEngine.Install(options, delegate(int amount, string message) { BeginInvoke((Action)delegate { progress.Value = amount; status.Text = message; }); });
                    Errors.Save(options.Log, "SUCCESS\r\n" + options.Directory);
                    BeginInvoke((Action)delegate
                    {
                        busy = false; completed = true;
                        install.Enabled = true; install.Text = "Finish";
                        cancel.Visible = false;
                        launch.Enabled = true;
                        status.ForeColor = Color.FromArgb(21, 126, 94);
                    });
                }
                catch (Exception ex)
                {
                    string message = Errors.Message(ex);
                    Errors.Save(options.Log, "FAILED\r\n" + ex.ToString());
                    BeginInvoke((Action)delegate
                    {
                        busy = false;
                        directory.Enabled = browse.Enabled = desktop.Enabled = menu.Enabled = launch.Enabled = install.Enabled = cancel.Enabled = true;
                        install.Text = "Retry Install";
                        status.Text = "Installation did not complete. Please review the message and try again.";
                        progress.Value = 0;
                        MessageBox.Show(this, message, "Installation Incomplete", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void Finish()
        {
            if (launch.Checked)
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(options.Directory, Product.Executable)) { WorkingDirectory = options.Directory, UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, "Installation finished, but the app could not be launched:\r\n" + ex.Message, Product.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); }
            }
            Close();
        }
    }

    internal static class SetupProgram
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            SetupOptions options = new SetupOptions();
            try
            {
                for (int index = 0; index < args.Length; index++)
                {
                    switch (args[index].ToLowerInvariant())
                    {
                        case "--silent": options.Silent = true; break;
                        case "--no-launch": options.Launch = false; break;
                        case "--no-desktop": options.Desktop = false; break;
                        case "--no-start-menu": options.StartMenu = false; break;
                        case "--no-shortcuts": options.Desktop = false; options.StartMenu = false; break;
                        case "--no-register": options.Register = false; break;
                        case "--verify-payload": options.VerifyPayload = true; options.Silent = true; break;
                        case "--check-dir": options.CheckDirectory = true; options.Silent = true; options.Directory = Next(args, ref index); break;
                        case "--dir": options.Directory = Next(args, ref index); break;
                        case "--log": options.Log = Path.GetFullPath(Next(args, ref index)); break;
                        default: throw new ArgumentException("Unsupported setup argument: " + args[index]);
                    }
                }
                if (options.VerifyPayload) { SetupEngine.Verify(); Errors.Save(options.Log, "PAYLOAD_OK"); return 0; }
                if (options.CheckDirectory) { Safety.InspectDestination(options.Directory, options.Register); Errors.Save(options.Log, "DIRECTORY_OK\r\n" + options.Directory); return 0; }
                if (options.Silent)
                {
                    SetupEngine.Install(options, delegate { });
                    Errors.Save(options.Log, "SUCCESS\r\n" + options.Directory);
                    if (options.Launch)
                    {
                        try { Process.Start(new ProcessStartInfo(Path.Combine(options.Directory, Product.Executable)) { WorkingDirectory = options.Directory, UseShellExecute = true }); }
                        catch (Exception launchError) { Errors.Save(options.Log, "SUCCESS\r\n" + options.Directory + "\r\nLaunch warning: " + launchError.Message); }
                    }
                    return 0;
                }
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Product.RegistryPath))
                    if (key != null && Convert.ToString(key.GetValue("ProductId")) == Product.Id && !args.Any(a => String.Equals(a, "--dir", StringComparison.OrdinalIgnoreCase))) options.Directory = Convert.ToString(key.GetValue("InstallLocation"));
                Application.Run(new SetupForm(options));
                return 0;
            }
            catch (Exception ex)
            {
                Errors.Save(options.Log, "FAILED\r\n" + ex.ToString());
                if (!options.Silent) MessageBox.Show(Errors.Message(ex), "PicLingo Setup Incomplete", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        private static string Next(string[] args, ref int index)
        {
            if (++index >= args.Length) throw new ArgumentException("Missing value for setup argument.");
            return args[index];
        }
    }
}
