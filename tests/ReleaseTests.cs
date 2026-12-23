using System;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Selector
{
    internal static class ReleaseTests
    {
        static string Read(string body)
        {
            return Releases.Check(delegate {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body)))
                    return Releases.ReadNotice(stream);
            });
        }

        static string Notice(string tag, bool draft = false, bool prerelease = false)
        {
            return Read(new JavaScriptSerializer().Serialize(new {
                tag_name = tag, draft, prerelease, html_url = "https://example.invalid",
                body = "Ignored", assets = new[] { new { name = "Example" } }
            }));
        }

        internal static void Run()
        {
            if (Releases.Parse(Releases.Current) == null ||
                Releases.Parse("V1.10") <= Releases.Parse("V1.9") ||
                Releases.Parse("V2.0") <= Releases.Parse("V1.99"))
                throw new Exception("Invalid release ordering");
            string newer="V"+(Releases.Parse(Releases.Current).Major+1)+".0";
            if (Notice(newer)!=newer || Notice(newer.ToLowerInvariant())!=newer)
                throw new Exception("Latest stable release not detected");
            foreach (var tag in new[]{ Releases.Current, "V0.1", "v1.1.1", "V1.12-rc1", "V3.4\n", null,
                    "", "V01.2", "V1.999999", "V2.1 /open", "https://example.invalid/" })
                if (Notice(tag)!=null) throw new Exception("Unexpected notice for "+tag);
            if (Notice(newer,true)!=null || Notice(newer,false,true)!=null ||
                Read("not-json")!=null || Read("{\"tag_name\":\"V99.2\"}")!=null ||
                Read(new string(' ',262145))!=null ||
                Releases.Check(delegate { throw new WebException("private",WebExceptionStatus.ProtocolError); })!=null ||
                Releases.Check(delegate { throw new WebException("offline",WebExceptionStatus.Timeout); })!=null)
                throw new Exception("Unexpected notice from an unavailable or invalid release");
        }
    }
}
