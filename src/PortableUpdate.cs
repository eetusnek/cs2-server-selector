using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Selector
{
    internal static class PortableUpdate
    {
        const int Deadline = 45000;
        const string Product = "CS2 Server Selector";
        static int installing;

        // Only the confirmed action enters here. Do not start a downloaded process.
        internal static void Install(ReleaseItem item)
        {
            if (item == null || item.Tag == Releases.Current ||
                Interlocked.CompareExchange(ref installing, 1, 0) != 0)
                throw new InvalidOperationException();
            try
            {
                string path = Assembly.GetExecutingAssembly().Location;
                using (var process = Process.GetCurrentProcess())
                    if (!String.Equals(path, process.MainModule.FileName, StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                        throw new IOException();
                byte[] data = Download(item);
                Replace(path, data, item);
                // A second replacement must wait until the user restarts.
            }
            catch
            {
                Interlocked.Exchange(ref installing, 0);
                throw;
            }
        }

        internal static bool Allowed(Uri uri)
        {
            return uri != null && uri.IsAbsoluteUri && uri.Scheme == "https" && uri.Port == 443 &&
                uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
                (uri.Host == "github.com" || uri.Host == "release-assets.githubusercontent.com" ||
                 uri.Host == "objects.githubusercontent.com");
        }

        static byte[] Download(ReleaseItem item)
        {
            // ReleaseItem validates the tag before it can enter the fixed asset URL.
            var url = new Uri(Releases.Page + "/download/" + item.AssetTag + "/CS2ServerSelector.exe");
            var clock = Stopwatch.StartNew();
            for (int hop = 0; hop <= 3 && Allowed(url); hop++)
            {
                int remaining = Deadline - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0) throw new TimeoutException();
                var request = Network.Request(url.AbsoluteUri);
                request.UserAgent = "CS2ServerSelector/" + Releases.Current.Substring(1);
                request.Timeout = request.ReadWriteTimeout = remaining;
                try
                {
                    using (new Timer(delegate { request.Abort(); }, null, remaining, Timeout.Infinite))
                    using (var response = (HttpWebResponse)request.GetResponse())
                    {
                        int code = (int)response.StatusCode;
                        if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                        {
                            url = new Uri(url, response.Headers[HttpResponseHeader.Location]);
                            continue;
                        }
                        if (code != 200 || (response.ContentLength >= 0 && response.ContentLength != item.Size))
                            throw new InvalidDataException();
                        using (Stream stream = response.GetResponseStream())
                            return ReadExact(stream, item.Size);
                    }
                }
                catch (WebException e)
                {
                    if (e.Response != null) e.Response.Close();
                    throw;
                }
            }
            throw new InvalidDataException();
        }

        internal static byte[] ReadExact(Stream stream, long length)
        {
            if (length <= 0 || length > 32 * 1024 * 1024) throw new InvalidDataException();
            var data = new byte[(int)length];
            int offset = 0;
            while (offset < data.Length)
            {
                int n = stream.Read(data, offset, data.Length - offset);
                if (n == 0) throw new InvalidDataException();
                offset += n;
            }
            if (stream.ReadByte() != -1) throw new InvalidDataException();
            return data;
        }

        // Rename by handle to prevent another process substituting a file between
        // validation and the move. No rename is allowed to overwrite an existing file.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, FileShare share,
            IntPtr security, FileMode mode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte[] info, int length);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, [Out] byte[] info, int length);

        static string FileId(SafeFileHandle file)
        {
            // FileIdInfo contains the volume serial number and the 128-bit file ID.
            byte[] id = new byte[24];
            if (!GetFileInformationByHandleEx(file, 18, id, id.Length))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return Convert.ToBase64String(id);
        }

        const uint Read = 0x80000000, Write = 0x40000000, Delete = 0x10000;
        static SafeFileHandle Open(string path, uint access, FileMode mode, FileShare share)
        {
            const uint OpenReparsePoint = 0x00200000;
            var handle = CreateFile(path, access, share, IntPtr.Zero, mode, OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            return handle;
        }

        static void Rename(SafeFileHandle source, string destination)
        {
            byte[] name = Encoding.Unicode.GetBytes(destination);
            // FILE_RENAME_INFO with ReplaceIfExists = false and RootDirectory = NULL.
            int lengthOffset = 2 * IntPtr.Size;
            var info = new byte[lengthOffset + 4 + name.Length + 2];
            BitConverter.GetBytes(name.Length).CopyTo(info, lengthOffset);
            name.CopyTo(info, lengthOffset + 4);
            if (!SetFileInformationByHandle(source, 3, info, info.Length))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        static void MarkInternet(string path)
        {
            byte[] zone = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
            using (var handle = Open(path + ":Zone.Identifier", Write, FileMode.CreateNew,
                FileShare.ReadWrite | FileShare.Delete))
            using (var stream = new FileStream(handle, FileAccess.Write))
            {
                stream.Write(zone, 0, zone.Length);
                stream.Flush(true);
            }
        }

        static void Validate(Stream input, ReleaseItem item)
        {
            using (var hash = SHA256.Create())
                if (input.Length != item.Size ||
                    BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant() != item.Sha256)
                    throw new InvalidDataException();
        }

        internal static string Replace(string path, byte[] data, ReleaseItem item)
        {
            using (var input = new MemoryStream(data, false)) Validate(input, item);

            if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Network)
                throw new IOException();
            for (var dir = Directory.GetParent(path); dir != null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();

            string id = Guid.NewGuid().ToString("N");
            string temp = Path.Combine(Path.GetDirectoryName(path), id + ".tmp");
            string backup = path + "." + Releases.Current + "." + id.Substring(0, 8) + ".bak";
            string stagedId;
            using (var created = Open(temp, Write | Delete, FileMode.CreateNew, FileShare.None))
            using (var output = new FileStream(created, FileAccess.Write))
            {
                try
                {
                    stagedId = FileId(created);
                    output.Write(data, 0, data.Length);
                    output.Flush(true);
                }
                catch
                {
                    SetFileInformationByHandle(created, 4, BitConverter.GetBytes(1), 4);
                    throw;
                }
            }
            // The Windows version reader cannot inspect a file still open for writing.
            // Revalidate both identity and contents under a lock before the two moves.
            using (var staged = Open(temp, Read | Delete, FileMode.Open, FileShare.Read))
            using (var input = new FileStream(staged, FileAccess.Read))
            {
                if (FileId(staged) != stagedId) throw new IOException();
                bool moved = false;
                try
                {
                    Validate(input, item);
                    MarkInternet(temp);
                    var version = FileVersionInfo.GetVersionInfo(temp);
                    if (version.ProductName != Product || version.ProductVersion != item.Tag)
                        throw new InvalidDataException();
                    using (var original = Open(path, Delete, FileMode.Open, FileShare.Read))
                    {
                        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException();
                        var current = FileVersionInfo.GetVersionInfo(path);
                        if (current.ProductName != Product || current.ProductVersion != Releases.Current)
                            throw new IOException();
                        Rename(original, backup);
                        try { Rename(staged, path); moved = true; }
                        catch
                        {
                            // Never clobber a new occupant. The backup survives a failed rollback.
                            Rename(original, path);
                            throw;
                        }
                    }
                    return backup;
                }
                finally
                {
                    // FileDispositionInfo applies only to our own staged file.
                    if (!moved) SetFileInformationByHandle(staged, 4, BitConverter.GetBytes(1), 4);
                }
            }
        }
    }
}
