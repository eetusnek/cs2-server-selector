using System;
using System.Linq;

namespace Selector
{
    internal static class SteamTests
    {
        internal static void Run()
        {
            string[] lines = {
                "\"path\"  \"D:\\\\Steam Library\"",
                "\t\"2\"\t\"E:/Games\" // legacy",
                "\"730\"  \"123456\"",
                "\"path\"  \"\\\\\\\\example.invalid\\\\network\"",
                "\"path\" \"..\\\\relative\"",
                "\"path\" \"C:relative\""
            };
            if (!Steam.Libraries(lines).SequenceEqual(new[] { @"D:\Steam Library", @"E:\Games" }))
                throw new Exception("Unexpected Steam library parsing.");

            if (Steam.InstallFolder(new[] { "\"InstallDir\" \"Custom CS2\"" }) != "Custom CS2")
                throw new Exception("Custom Steam install folder not recognized.");
            foreach (var name in new[] { "..", @"D:\elsewhere", @"..\outside", "invalid." })
                if (Steam.InstallFolder(new[] { "\"installdir\" \"" + name + "\"" }) !=
                    "Counter-Strike Global Offensive")
                    throw new Exception("Untrusted folder name used from manifest.");
            foreach (var path in new[] { null, "", "cs2.exe", @"\\example.invalid\test\cs2.exe",
                @"\\?\C:\cs2.exe", @"C:\..\cs2.exe", @"C:\Windows\notepad.exe",
                @"C:\games\%APPDATA%\cs2.exe", @"C:\games\cs2.exe:stream" })
                if (Steam.Valid(path)) throw new Exception("Invalid manual game path accepted.");
        }
    }
}
