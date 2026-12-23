using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace Selector
{
    internal sealed class ReleaseItem
    {
        internal readonly string Tag, AssetTag, Sha256;
        internal readonly long Size;
        internal readonly Version Number;

        internal ReleaseItem(string tag, string sha256, long size)
        {
            Number = Releases.Parse(tag);
            if (Number == null || !Releases.ValidAsset(sha256, size))
                throw new InvalidDataException("Invalid release metadata.");
            // GitHub tags are case-sensitive. Only the displayed name is normalized.
            AssetTag = tag;
            Tag = "V" + tag.Substring(1);
            Sha256 = sha256.ToLowerInvariant();
            Size = size;
        }
    }

    internal static class Releases
    {
        internal const string Current = "V1.2";
        internal const string Repo = "eetusnek/cs2-server-selector";
        internal const string Page = "https://github.com/" + Repo + "/releases";
        const string Endpoint = "https://api.github.com/repos/" + Repo + "/releases?per_page=50";
        const int Limit = 2 * 1024 * 1024;
        const int TimeoutMs = 7500;

        internal static Version Parse(string tag)
        {
            if (tag == null || tag.Length > 12 ||
                !Regex.IsMatch(tag, @"\A[Vv](0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z"))
                return null;
            return new Version(tag.Substring(1));
        }

        internal static bool ValidAsset(string sha256, long size)
        {
            return size >= 50 * 1024 && size <= 32 * 1024 * 1024 &&
                sha256 != null && sha256.Length == 64 && Regex.IsMatch(sha256, @"\A[0-9A-Fa-f]{64}\z");
        }

        internal static ReleaseItem Newer(List<ReleaseItem> items)
        {
            var current = Parse(Current);
            return items == null ? null : items.Where(x => x.Number > current)
                .OrderByDescending(x => x.Number).FirstOrDefault();
        }

        internal static ReleaseItem Previous(List<ReleaseItem> items)
        {
            var current = Parse(Current);
            return items == null ? null : items.Where(x => x.Number < current)
                .OrderByDescending(x => x.Number).FirstOrDefault();
        }

        static object Get(JsonObject obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        // Keep only the fields needed to identify and verify a release. Download
        // destinations, commands and paths never come from the release document.
        static ReleaseItem SelectRelease(JsonObject release)
        {
            var tag = Get(release, "tag_name") as string;
            var assets = Get(release, "assets") as object[];
            if (Parse(tag) == null || assets == null || !Equals(Get(release, "draft"), false) ||
                !Equals(Get(release, "prerelease"), false)) return null;

            var matches = assets.OfType<JsonObject>()
                .Where(a => Equals(Get(a, "name"), "CS2ServerSelector.exe")).Take(2).ToArray();
            if (matches.Length != 1 || !Equals(Get(matches[0], "state"), "uploaded")) return null;
            var digest = Get(matches[0], "digest") as string;
            var size = Get(matches[0], "size");
            if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !(size is int)) return null;
            string hash = digest.Substring(7);
            return ValidAsset(hash, (int)size) ? new ReleaseItem(tag, hash, (int)size) : null;
        }

        internal static List<ReleaseItem> ReadFeed(Stream input)
        {
            var buffer = new byte[8192];
            using (var body = new MemoryStream())
            {
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (body.Length + n > Limit) return null;
                    body.Write(buffer, 0, n);
                }
                string json = new UTF8Encoding(false, true).GetString(body.GetBuffer(), 0, (int)body.Length);
                var parser = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 32 };
                var feed = parser.DeserializeObject(json) as object[];
                if (feed == null || feed.Length > 50) return null;
                return feed.OfType<JsonObject>().Select(SelectRelease).Where(x => x != null)
                    .GroupBy(x => x.Number).Select(g => g.First())
                    .OrderByDescending(x => x.Number).ToList();
            }
        }

        static List<ReleaseItem> Download()
        {
            var request = Network.Request(Endpoint);
            request.UserAgent = "CS2ServerSelector/" + Current.Substring(1);
            request.Accept = "application/vnd.github+json";
            request.Timeout = request.ReadWriteTimeout = TimeoutMs;
            using (new Timer(delegate { request.Abort(); }, null, TimeoutMs, Timeout.Infinite))
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > Limit) return null;
                using (var stream = response.GetResponseStream()) return ReadFeed(stream);
            }
        }

        // Null means the request failed. An empty list means no eligible releases.
        internal static List<ReleaseItem> Check(Func<List<ReleaseItem>> get)
        {
            try { return get(); }
            catch (WebException ex)
            {
                if (ex.Response != null) ex.Response.Close();
                return null;
            }
            catch (Exception) { return null; }
        }

        internal static Task<List<ReleaseItem>> Lookup()
        {
            return Task.Run(() => Check(Download));
        }
    }
}
