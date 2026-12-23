using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Selector
{
    internal static class ReleaseTests
    {
        static readonly string Hash = new string('a', 64);

        static List<ReleaseItem> Read(string body)
        {
            return Releases.Check(delegate {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body)))
                    return Releases.ReadFeed(stream);
            });
        }

        static List<ReleaseItem> Feed(params object[] entries)
        {
            return Read(new JavaScriptSerializer().Serialize(entries));
        }

        static object Asset(string name = "CS2ServerSelector.exe", string state = "uploaded",
                            long size = 342528, string digest = "default")
        {
            return new {
                name, state, size, digest = digest == "default" ? "sha256:" + Hash : digest,
                browser_download_url = "https://example.invalid/untrusted.exe"
            };
        }

        static object Release(string tag, bool draft = false, bool prerelease = false, object[] assets = null)
        {
            return new {
                tag_name = tag, draft, prerelease, html_url = "https://example.invalid",
                body = "Ignored", assets = assets ?? new[] { Asset("CS2ServerSelector.exe.sha256"), Asset() }
            };
        }

        internal static void Run()
        {
            Version current = Releases.Parse(Releases.Current);
            if (current == null || Releases.Parse("V1.10") <= Releases.Parse("V1.9") ||
                Releases.Parse("V2.0") <= Releases.Parse("V1.99"))
                throw new Exception("Invalid release ordering");
            string major = "V" + (current.Major + 1);
            var items = Feed(Release(major+".9"), Release("V0.1"), Release(Releases.Current),
                Release(major.ToLowerInvariant()+".10"), Release("V1.1"),
                Release(major+".11", draft:true), Release(major+".12", prerelease:true));
            if (items == null || !items.Select(i => i.Tag).SequenceEqual(
                new[] { major+".10", major+".9", Releases.Current, "V1.1", "V0.1" }))
                throw new Exception("Expected newest stable version first");
            items.Reverse();
            var latest = Releases.Newer(items);
            if (latest.Tag != major+".10" || latest.AssetTag != major.ToLowerInvariant()+".10" ||
                latest.Sha256 != Hash || latest.Size != 342528 || Releases.Previous(items).Tag != "V1.1")
                throw new Exception("Wrong update, rollback or EXE metadata");
            var onlyCurrent = Feed(Release(Releases.Current));
            if (Releases.Previous(onlyCurrent) != null || Releases.Newer(onlyCurrent) != null ||
                Releases.Newer(null) != null || Releases.Previous(null) != null || Feed().Count != 0)
                throw new Exception("Expected no available upgrade or rollback");

            foreach (var tag in new[]{ "v1.1.1", "V1.12-rc1", "V3.4\n", null, "", "1.2",
                    "V01.2", "V1.999999", "V2.1 /open", "https://example.invalid/" })
                if (Releases.Parse(tag) != null || Feed(Release(tag)).Count != 0)
                    throw new Exception("Invalid tag accepted");
            foreach (object bad in new[] {
                Asset("cs2serverselector.exe"), Asset("Other.exe"), Asset(state:"starter"),
                Asset(size:51199), Asset(size:33554433), Asset(size:long.MaxValue),
                Asset(digest:null), Asset(digest:"sha1:"+Hash), Asset(digest:"sha256:"+Hash+"0"),
                Asset(digest:"sha256:"+new string('x',64)), new { name = "CS2ServerSelector.exe" }
            })
                if (Feed(Release(major+".0", assets:new[]{ bad })).Count != 0)
                    throw new Exception("Invalid EXE metadata accepted");
            if (Feed(Release(major+".0", assets:new object[0]),
                Release(major+".1", assets:new[]{ Asset(), Asset() }),
                new { tag_name = major+".2", assets = new[]{ Asset() } }).Count != 0)
                throw new Exception("Missing flags, missing EXE or ambiguous EXE accepted");
            if (Read("not-json") != null || Read("{\"tag_name\":\"V99.2\"}") != null ||
                Read("[" + new string(' ', 2*1024*1024) + "]") != null ||
                Releases.Check(delegate { throw new WebException("private",WebExceptionStatus.ProtocolError); }) != null ||
                Releases.Check(delegate { throw new WebException("offline",WebExceptionStatus.Timeout); }) != null)
                throw new Exception("Invalid or unavailable response reported success");
        }
    }
}
