using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// Only operate on files listed in the installation manifest to protect personal files in the same directory.
internal static class Maintenance
{
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
    static string Child(string root, string relative)
    {
        if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(':')) throw new Exception("Invalid manifest path");
        var parts = relative.Replace('\\', '/').Split('/');
        if (parts.Any(part => part == ".." || part == "." || part.Length == 0)) throw new Exception("Manifest path escapes root directory");
        string target = Path.GetFullPath(Path.Combine(root, relative));
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("Manifest path escapes root directory");
        string current = target;
        while (current != null)
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new Exception("Path contains a symbolic link or reparse point");
            current = Path.GetDirectoryName(current);
        }
        return target;
    }
    static int Main(string[] args)
    {
        try
        {
            if (args.Length < 2 || !new[] { "migrate", "uninstall", "preflight" }.Contains(args[0])) throw new Exception("Invalid arguments");
            string root = Path.GetFullPath(args[1]).TrimEnd(Path.DirectorySeparatorChar);
            if (root.Length < 5 || root == Path.GetPathRoot(root).TrimEnd(Path.DirectorySeparatorChar)) throw new Exception("Invalid installation directory");
            if (args[0] == "preflight")
            {
                if (args.Length != 3) throw new Exception("Invalid preflight arguments");
                var incoming = Json.Deserialize<string[]>(File.ReadAllText(args[2]));
                var previous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string managed = Child(root, ".piclingo-managed.json");
                string legacy = Child(root, ".piclingo-install.json");
                if (File.Exists(managed)) previous.UnionWith(Json.Deserialize<string[]>(File.ReadAllText(managed)));
                else if (File.Exists(legacy))
                {
                    var record = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(legacy));
                    if (Convert.ToString(record["ProductId"]) != "PicLingo.ImageTranslator.Desktop.7F96C460" ||
                        !String.Equals(Path.GetFullPath(Convert.ToString(record["InstallPath"])).TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)) throw new Exception("Legacy installation identity mismatch");
                    previous.UnionWith(((System.Collections.IEnumerable)record["Files"]).Cast<object>().Select(Convert.ToString));
                }
                else if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new Exception("The target folder contains existing personal files. Please choose an empty folder or an existing PicLingo installation directory.");
                foreach (string name in incoming)
                {
                    string target = Child(root, name);
                    if (Directory.Exists(target) || (File.Exists(target) && !previous.Contains(name))) throw new Exception("Installation file conflicts with a personal file: " + name);
                }
                return 0;
            }
            if (args.Length != 2) throw new Exception("Invalid arguments");
            var owned = Json.Deserialize<string[]>(File.ReadAllText(Child(root, ".piclingo-managed.json")));
            IEnumerable<string> remove = owned;
            if (args[0] == "migrate")
            {
                string legacy = Child(root, ".piclingo-install.json");
                if (!File.Exists(legacy)) return 0;
                var record = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(legacy));
                if (Convert.ToString(record["ProductId"]) != "PicLingo.ImageTranslator.Desktop.7F96C460" ||
                    !String.Equals(Path.GetFullPath(Convert.ToString(record["InstallPath"])).TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)) throw new Exception("Legacy installation identity mismatch");
                var previous = ((System.Collections.IEnumerable)record["Files"]).Cast<object>().Select(Convert.ToString);
                remove = previous.Except(owned, StringComparer.OrdinalIgnoreCase).Concat(new[] { ".piclingo-install.json", "Uninstall.exe" });
            }
            var targets = remove.Where(name => name != "PicLingoMaintenance.exe" && name != ".piclingo-managed.json").Select(name => Child(root, name)).Distinct().ToList();
            // Verify paths and check for file locks before deleting to avoid partial failures.
            foreach (string file in targets) if (File.Exists(file)) using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            foreach (string file in targets) if (File.Exists(file)) File.Delete(file);
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in targets)
            {
                string parent = Path.GetDirectoryName(file);
                while (parent != root && parent != null) { directories.Add(parent); parent = Path.GetDirectoryName(parent); }
            }
            foreach (string directory in directories.OrderByDescending(value => value.Length))
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 2; }
    }
}

