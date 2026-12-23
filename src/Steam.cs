using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Selector
{
    internal static class Steam
    {
        private const string StandardFolder = "Counter-Strike Global Offensive";
        private const string Binary = @"game\bin\win64\cs2.exe";
        private static readonly Regex Pair = new Regex(
            @"^\s*""(?<key>[^""]+)""\s+""(?<value>[^""]+)""\s*(?://.*)?$",
            RegexOptions.CultureInvariant);

        internal static bool Running()
        {
            try
            {
                var processes = Process.GetProcessesByName("cs2");
                foreach (var process in processes) process.Dispose();
                return processes.Length != 0;
            }
            // Avoid changing routes if the process list can't be read.
            catch (Win32Exception) { return true; }
            catch (InvalidOperationException) { return true; }
        }

        // Never run the supplied binary. The path is only a firewall filter.
        internal static bool Valid(string path)
        {
            return Local(path) &&
                string.Equals(Path.GetFileName(path), "cs2.exe", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(path);
        }

        private static bool Local(string path)
        {
            if (string.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"\A[A-Za-z]:\\") ||
                path.IndexOf(':', 2) >= 0 || path.IndexOfAny(new[] { '%', '/', '*', '?' }) >= 0 ||
                path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                path.Split('\\').Any(s => s.EndsWith(".") || s.EndsWith(" "))) return false;
            try
            {
                if (!string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                    return false;
                var type = new DriveInfo(path.Substring(0, 3)).DriveType;
                return type == DriveType.Fixed || type == DriveType.Removable;
            }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        private static string SteamRoot(RegistryHive hive, RegistryView view)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(@"Software\Valve\Steam"))
                    return key == null ? null : key.GetValue(
                        hive == RegistryHive.CurrentUser ? "SteamPath" : "InstallPath") as string;
            }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static IEnumerable<string> Roots()
        {
            foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                    yield return SteamRoot(hive, view);
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
                yield return Path.Combine(Environment.GetFolderPath(folder), "Steam");
        }

        private static string[] Read(string path)
        {
            // Missing or unreadable Steam files should not prevent manual selection.
            try
            {
                var file = new FileInfo(path);
                if (file.Exists && file.Length <= 2 * 1024 * 1024)
                    return File.ReadAllLines(path);
            }
            catch (IOException) { }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            return new string[0];
        }

        // Modern VDF entries use "path". Older versions use the library number.
        internal static IEnumerable<string> Libraries(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                var pair = Pair.Match(line);
                string key = pair.Groups["key"].Value;
                if (!key.Equals("path", StringComparison.OrdinalIgnoreCase) &&
                    !Regex.IsMatch(key, @"^[0-9]+$")) continue;
                var path = pair.Groups["value"].Value.Replace(@"\\", @"\").Replace('/', '\\');
                if (Regex.IsMatch(path, @"\A[A-Za-z]:\\")) yield return path;
            }
        }

        internal static string InstallFolder(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                var pair = Pair.Match(line);
                if (!pair.Groups["key"].Value.Equals("installdir", StringComparison.OrdinalIgnoreCase))
                    continue;
                string folder = pair.Groups["value"].Value;
                if (folder.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                    !folder.EndsWith(".") && !folder.EndsWith(" ")) return folder;
            }
            return StandardFolder;
        }

        internal static string Find()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in Roots().Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Replace('/', '\\')).Where(Local).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var folders = Read(Path.Combine(root, @"steamapps\libraryfolders.vdf"));
                foreach (string library in new[] { root }.Concat(Libraries(folders)))
                {
                    if (!seen.Add(library) || !Local(library)) continue;
                    string apps = Path.Combine(library, "steamapps");
                    string folder = InstallFolder(Read(Path.Combine(apps, "appmanifest_730.acf")));
                    foreach (string name in new[] { folder, StandardFolder, "Counter-Strike 2" }.Distinct())
                    {
                        string path = Path.Combine(apps, "common", name, Binary);
                        if (Valid(path)) return path;
                    }
                }
            }
            return null;
        }
    }
}
