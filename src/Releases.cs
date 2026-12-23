using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Selector
{
    // The title, product version and comparison all use the same release tag.
    internal static class Releases
    {
        internal const string Current = "V1.1";
        const string Repo = "eetusnek/cs2-server-selector";
        internal const string Page = "https://github.com/" + Repo + "/releases/latest";
        const string Endpoint = "https://api.github.com/repos/" + Repo + "/releases/latest";
        const int Limit = 256 * 1024;
        const int TimeoutMs = 5500;

        [DataContract]
        sealed class ReleaseInfo
        {
            [DataMember(Name="tag_name", IsRequired=true)] public string Tag { get; set; }
            [DataMember(Name="draft", IsRequired=true)] public bool Draft { get; set; }
            [DataMember(Name="prerelease", IsRequired=true)] public bool Prerelease { get; set; }
        }

        internal static Version Parse(string tag)
        {
            if (tag == null || tag.Length > 12 ||
                !Regex.IsMatch(tag, @"\A[Vv](0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z"))
                return null;
            return new Version(tag.Substring(1));
        }

        internal static string ReadNotice(Stream stream)
        {
            var buffer = new byte[8192];
            using (var body = new MemoryStream())
            {
                int n;
                while ((n = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (body.Length + n > Limit) return null;
                    body.Write(buffer, 0, n);
                }
                body.Position = 0;
                var serializer = new DataContractJsonSerializer(typeof(ReleaseInfo));
                var info = (ReleaseInfo)serializer.ReadObject(body);
                if (info == null || info.Draft || info.Prerelease) return null;
                Version latest = Parse(info.Tag);
                if (latest == null || latest <= Parse(Current)) return null;
                return String.Format(CultureInfo.InvariantCulture, "V{0}.{1}", latest.Major, latest.Minor);
            }
        }

        static string Download()
        {
            var request = Network.Request(Endpoint);
            request.UserAgent = "CS2ServerSelector/" + Current.Substring(1);
            request.Accept = "application/vnd.github+json";
            request.Timeout = request.ReadWriteTimeout = TimeoutMs;
            using (new Timer(delegate { request.Abort(); }, null, TimeoutMs, Timeout.Infinite))
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > Limit) return null;
                using (var stream = response.GetResponseStream()) return ReadNotice(stream);
            }
        }

        internal static string Check(Func<string> get)
        {
            // A private repository, absence of releases, offline use and rate limits
            // are normal. No credentials, retry loop, downloads or error dialogs.
            try { return get(); }
            catch (WebException ex)
            {
                if (ex.Response != null) ex.Response.Close();
                return null;
            }
            catch (Exception) { return null; }
        }

        internal static Task<string> Lookup()
        {
            return Task.Run(() => Check(Download));
        }
    }

    internal sealed partial class Dashboard
    {
        internal async void CheckForUpdate(Window owner)
        {
            string tag = await Releases.Lookup();
            if (owner.IsVisible && tag != null) ShowUpdate(tag);
        }

        internal void ShowUpdate(string tag)
        {
            Find<TextBlock>("NewReleaseText").Text = tag + " available";
            Btn("NewRelease").Visibility = Visibility.Visible;
        }

        void OpenReleasePage()
        {
            // Only a fixed HTTPS address can be opened. No server-provided URL or
            // command is passed to the OS, even when running as administrator.
            try { Process.Start(new ProcessStartInfo(Releases.Page) { UseShellExecute = true }); }
            catch (Exception) { Notice("Open GitHub releases", "Open this address in your browser:\n\n" + Releases.Page); }
        }
    }
}
