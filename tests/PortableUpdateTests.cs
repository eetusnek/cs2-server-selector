using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace Selector
{
    internal static class PortableUpdateTests
    {
        static void Reject(Action attempt)
        {
            try { attempt(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid update was accepted.");
        }

        internal static void Run()
        {
            foreach (var url in new[] {
                "http://github.com/x", "https://github.com:1443/x", "https://github.com.invalid/x",
                "https://user@github.com/x", "https://github.com@other.invalid/x", "file:///C:/test.exe" })
                if (PortableUpdate.Allowed(new Uri(url))) throw new Exception("Unexpected asset host.");
            foreach (var host in new[] { "github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com" })
                if (!PortableUpdate.Allowed(new Uri("https://" + host + "/asset?key=value")))
                    throw new Exception("Valid download host rejected.");
            Reject(() => PortableUpdate.ReadExact(new MemoryStream(), 32 * 1024 * 1024 + 1));
            Reject(() => PortableUpdate.ReadExact(new MemoryStream(new byte[2]), 1));
            Reject(() => PortableUpdate.ReadExact(new MemoryStream(new byte[2]), 3));

            // Only temporary copies of this local test assembly are used. Nothing is launched.
            byte[] data = File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
            string digest;
            using (var sha = SHA256.Create())
                digest = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            var item = new ReleaseItem(Releases.Current, digest, data.Length);
            string dir = Path.Combine(Path.GetTempPath(), "selector-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "test copy.exe"), backup = null;
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                {
                    file.Write(data, 0, data.Length);
                    file.WriteByte(1);
                }
                var invalid = new ReleaseItem(Releases.Current, new string('0', 64), data.Length);
                Reject(() => PortableUpdate.Replace(path, data, invalid));
                var wrong = new ReleaseItem("V0.0", digest, data.Length);
                Reject(() => PortableUpdate.Replace(path, data, wrong));
                if (Directory.GetFiles(dir).Length != 1 || new FileInfo(path).Length != data.Length + 1)
                    throw new Exception("Failed validation disturbed the previous file.");

                using (var input = new MemoryStream(data))
                    backup = PortableUpdate.Replace(path, PortableUpdate.ReadExact(input, item.Size), item);
                if (!File.ReadAllBytes(path).SequenceEqual(data) || new FileInfo(backup).Length != data.Length + 1 ||
                    Directory.GetFiles(dir).Length != 2)
                    throw new Exception("Portable update did not preserve the previous file.");
            }
            finally
            {
                if (backup != null) File.Delete(backup);
                File.Delete(path);
                Directory.Delete(dir);
            }
        }
    }
}
