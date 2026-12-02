using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PicLingo.Installation
{
    internal static class Product
    {
        internal const string Id = "PicLingo.ImageTranslator.Desktop.7F96C460";
        internal const string Name = "PicLingo";
        internal const string Version = "1.2.0";
        internal const string Executable = "PicLingo.exe";
        internal const string Uninstaller = "Uninstall.exe";
        internal const string Marker = ".piclingo-install.json";
        internal const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo";

        internal static string DefaultDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PicLingo"); }
        }

        internal static string DesktopShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); }
        }

        internal static string MenuDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name); }
        }

        internal static string MenuShortcut
        {
            get { return Path.Combine(MenuDirectory, Name + ".lnk"); }
        }
    }

    public sealed class InstallManifest
    {
        public string ProductId { get; set; }
        public string Version { get; set; }
        public string InstallPath { get; set; }
        public string InstalledUtc { get; set; }
        public List<string> Files { get; set; }
        public bool DesktopShortcut { get; set; }
        public bool StartMenuShortcut { get; set; }
        public bool Registered { get; set; }
    }

    internal sealed class DestinationState
    {
        internal string Directory;
        internal InstallManifest Previous;
    }

    internal static class Safety
    {
        internal static string CanonicalDirectory(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("Please select an installation directory.");
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetPathRoot(full).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (String.Equals(full, root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Cannot install to the drive root. Please choose a dedicated folder.");
            if (full.Length > 180) throw new InvalidOperationException("Installation path is too long. Please choose a shorter path (within 180 characters).");
            return full;
        }

        internal static bool EqualPath(string first, string second)
        {
            try { return String.Equals(CanonicalDirectory(first), CanonicalDirectory(second), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        internal static string RelativeFile(string value)
        {
            if (String.IsNullOrEmpty(value)) throw new InvalidOperationException("Installer package contains an empty file name.");
            string normalized = value.Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal) || Path.IsPathRooted(normalized) || normalized.IndexOf(':') >= 0)
                throw new InvalidOperationException("Installer package contains an unsafe absolute path: " + value);
            string[] segments = normalized.Split('/');
            foreach (string segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == ".." || segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal))
                    throw new InvalidOperationException("Installer package contains an unsafe file path: " + value);
                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidOperationException("Installer package contains an invalid file name: " + value);
                string stem = segment.Split('.')[0].ToUpperInvariant();
                if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                    (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] >= '0' && stem[3] <= '9'))
                    throw new InvalidOperationException("Installer package contains a Windows reserved file name: " + value);
            }
            return String.Join("/", segments);
        }

        internal static string Child(string directory, string relative)
        {
            string safe = RelativeFile(relative);
            string root = CanonicalDirectory(directory);
            string full = Path.GetFullPath(Path.Combine(root, safe.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Installer file escapes the installation directory.");
            return full;
        }

        internal static void NoReparsePoints(string path)
        {
            string current = Path.GetFullPath(path);
            while (!String.IsNullOrEmpty(current))
            {
                if ((Directory.Exists(current) || File.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Installation path contains a symbolic link or directory junction. Please choose a regular folder: " + current);
                string parent = Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (String.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
                current = parent;
            }
        }

        internal static InstallManifest ReadManifest(string directory)
        {
            string marker = Path.Combine(directory, Product.Marker);
            if (!File.Exists(marker)) throw new InvalidOperationException("This folder is not a PicLingo installation directory. Operation stopped to protect your files.");
            if (new FileInfo(marker).Length > 4 * 1024 * 1024) throw new InvalidOperationException("Installation manifest size is abnormal. Operation stopped.");
            InstallManifest manifest;
            try { manifest = new JavaScriptSerializer().Deserialize<InstallManifest>(File.ReadAllText(marker, Encoding.UTF8)); }
            catch (Exception ex) { throw new InvalidOperationException("Unable to read the installation manifest. The directory was left unchanged.", ex); }
            if (manifest == null || manifest.ProductId != Product.Id || !EqualPath(manifest.InstallPath, directory) || manifest.Files == null)
                throw new InvalidOperationException("Installation manifest does not belong to this product or directory. Operation stopped.");
            HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in manifest.Files)
            {
                string safe = RelativeFile(name);
                if (String.Equals(safe, Product.Marker, StringComparison.OrdinalIgnoreCase) || !files.Add(safe))
                    throw new InvalidOperationException("Installation manifest contains duplicate or invalid entries. Operation stopped.");
                Child(directory, safe);
            }
            if (!files.Contains(Product.Executable) || !files.Contains(Product.Uninstaller))
                throw new InvalidOperationException("Installation manifest is missing required application files. Operation stopped.");
            return manifest;
        }

        internal static DestinationState InspectDestination(string requested, bool inspectRegistration = true)
        {
            string destination = CanonicalDirectory(requested);
            NoReparsePoints(destination);
            if (File.Exists(destination)) throw new InvalidOperationException("The installation location is a file. Please select a folder.");
            InstallManifest previous = null;
            if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            {
                if (!File.Exists(Path.Combine(destination, Product.Marker)))
                    throw new InvalidOperationException("The selected folder already contains other files. Please choose an empty folder or an existing PicLingo installation folder.");
                previous = ReadManifest(destination);
            }
            using (RegistryKey key = inspectRegistration ? Registry.CurrentUser.OpenSubKey(Product.RegistryPath) : null)
            {
                if (key != null)
                {
                    if (Convert.ToString(key.GetValue("ProductId")) != Product.Id)
                        throw new InvalidOperationException("Found uninstall registration with the same name belonging to a different product. No files were modified.");
                    string registered = Convert.ToString(key.GetValue("InstallLocation"));
                    if (!EqualPath(registered, destination))
                        throw new InvalidOperationException("PicLingo is already installed at: " + registered + "\r\nPlease install to the existing location or uninstall the previous version first.");
                }
            }
            return new DestinationState { Directory = destination, Previous = previous };
        }

        internal static void EnsureFileAvailable(string path)
        {
            if (!File.Exists(path)) return;
            NoReparsePoints(path);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } return; }
                catch (IOException ex)
                {
                    // Electron helper processes can release image mappings shortly after the main process exits.
                    if (attempt == 39) throw new InvalidOperationException("Unable to modify file; the app may still be running or the file is in use. Please close PicLingo and try again:\r\n" + path, ex);
                    System.Threading.Thread.Sleep(150);
                }
                catch (Exception ex) { throw new InvalidOperationException("Unable to modify file. Please check file permissions:\r\n" + path, ex); }
            }
        }

        internal static void DeleteEmptyDirectories(string root, IEnumerable<string> relativeFiles)
        {
            HashSet<string> directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string relative in relativeFiles)
            {
                string parent = Path.GetDirectoryName(Child(root, relative));
                while (!String.IsNullOrEmpty(parent) && !EqualPath(parent, root))
                {
                    directories.Add(parent);
                    parent = Path.GetDirectoryName(parent);
                }
            }
            foreach (string directory in directories.OrderByDescending(p => p.Length))
            {
                try { if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory, false); }
                catch { }
            }
        }
    }

    internal static class Shortcuts
    {
        private static object CreateShell()
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) throw new InvalidOperationException("Windows shortcut component is unavailable.");
            return Activator.CreateInstance(type);
        }

        private static object Open(object shell, string path)
        {
            return shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
        }

        internal static bool BelongsTo(string path, string directory)
        {
            if (!File.Exists(path)) return false;
            object shell = null, shortcut = null;
            try
            {
                shell = CreateShell(); shortcut = Open(shell, path);
                string target = Convert.ToString(shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null));
                return String.Equals(Path.GetFullPath(target), Path.Combine(directory, Product.Executable), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }

        internal static void Check(string path, string directory)
        {
            if (File.Exists(path) && !BelongsTo(path, directory))
                throw new InvalidOperationException("Shortcut name is already used by another application and was not overwritten: " + path);
            if (Directory.Exists(path)) throw new InvalidOperationException("A folder with the same name already exists at the shortcut location: " + path);
        }

        internal static void Write(string path, string directory)
        {
            Check(path, directory);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            object shell = null, shortcut = null;
            try
            {
                shell = CreateShell(); shortcut = Open(shell, path);
                Type type = shortcut.GetType();
                type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { Path.Combine(directory, Product.Executable) });
                type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { directory });
                type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { Path.Combine(directory, "assets", "app.ico") + ",0" });
                type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "Batch translate text in images" });
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }

        internal static void RemoveOwned(string path, string directory)
        {
            if (BelongsTo(path, directory)) File.Delete(path);
        }
    }

    internal sealed class RegistrySnapshot
    {
        internal bool Existed;
        internal Dictionary<string, object> Values = new Dictionary<string, object>();
        internal Dictionary<string, RegistryValueKind> Kinds = new Dictionary<string, RegistryValueKind>();

        internal static RegistrySnapshot Capture()
        {
            RegistrySnapshot result = new RegistrySnapshot();
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Product.RegistryPath))
            {
                if (key != null)
                {
                    result.Existed = true;
                    foreach (string name in key.GetValueNames())
                    {
                        result.Values[name] = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        result.Kinds[name] = key.GetValueKind(name);
                    }
                }
            }
            return result;
        }

        internal void Restore()
        {
            Registry.CurrentUser.DeleteSubKeyTree(Product.RegistryPath, false);
            if (!Existed) return;
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Product.RegistryPath))
                foreach (KeyValuePair<string, object> value in Values) key.SetValue(value.Key, value.Value, Kinds[value.Key]);
        }
    }

    internal static class Registration
    {
        internal static void Write(string directory, long bytes)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Product.RegistryPath))
            {
                if (key == null) throw new InvalidOperationException("Unable to write uninstall information for the current user.");
                key.SetValue("ProductId", Product.Id);
                key.SetValue("DisplayName", Product.Name);
                key.SetValue("DisplayVersion", Product.Version);
                key.SetValue("Publisher", "PicLingo");
                key.SetValue("InstallLocation", directory);
                key.SetValue("DisplayIcon", Path.Combine(directory, "assets", "app.ico"));
                key.SetValue("UninstallString", "\"" + Path.Combine(directory, Product.Uninstaller) + "\"");
                key.SetValue("QuietUninstallString", "\"" + Path.Combine(directory, Product.Uninstaller) + "\" --silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", (int)Math.Min(Int32.MaxValue, (bytes + 1023) / 1024), RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }
        }

        internal static void RemoveOwned(string directory)
        {
            bool owned;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Product.RegistryPath))
                owned = key != null && Convert.ToString(key.GetValue("ProductId")) == Product.Id && Safety.EqualPath(Convert.ToString(key.GetValue("InstallLocation")), directory);
            if (owned) Registry.CurrentUser.DeleteSubKeyTree(Product.RegistryPath, false);
        }
    }

    internal static class Errors
    {
        internal static string Message(Exception exception)
        {
            if (exception is UnauthorizedAccessException) return "Permission denied for this location. Please choose a folder writable by the current user.\r\n" + exception.Message;
            if (exception is IOException) return "Unable to complete the file operation. Please check disk space and close any programs using the installation files.\r\n" + exception.Message;
            return exception.Message;
        }

        internal static void Save(string path, string message)
        {
            try { File.WriteAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + message, new UTF8Encoding(false)); }
            catch { }
        }
    }
}
