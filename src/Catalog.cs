using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Selector
{
    internal static class Network
    {
        internal static HttpWebRequest Request(string endpoint)
        {
            // Standalone Framework builds can inherit older process defaults.
            if (ServicePointManager.SecurityProtocol != SecurityProtocolType.SystemDefault &&
                (ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0)
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            var request = (HttpWebRequest)WebRequest.Create(endpoint);
            request.AllowAutoRedirect = false;
            request.UseDefaultCredentials = false;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            return request;
        }
    }

    internal sealed class Relay
    {
        internal string Ip;
        internal int Low, High;
    }

    internal sealed class Pop
    {
        internal string Id, City, Detail, Region, Description;
        internal List<Relay> Relays = new List<Relay>();
    }

    internal sealed class Catalog
    {
        internal List<Pop> All = new List<Pop>();
        internal List<string> Unavailable = new List<string>();
        internal long Revision;

        private const string Endpoint = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=730";
        private const int MaxBytes = 1024 * 1024;
        private const int TimeoutMs = 12000;

        internal static Catalog Bundled()
        {
            using (Stream stream = typeof(Catalog).Assembly.GetManifestResourceStream("relays.json"))
            {
                if (stream == null) throw new InvalidDataException("Missing bundled relay list.");
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return Parse(reader.ReadToEnd());
            }
        }

        internal static Catalog Download()
        {
            string json;
            return Download(out json);
        }

        // The maintainer tool also needs original descriptions for unavailable sites.
        internal static Catalog Download(out string json)
        {
            var request = Network.Request(Endpoint);
            request.Timeout = TimeoutMs;
            request.ReadWriteTimeout = 4000;
            var timer = Stopwatch.StartNew();
            using (var response = (HttpWebResponse)request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (var bytes = new MemoryStream())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > MaxBytes)
                    throw new InvalidDataException("Unexpected relay service response.");
                byte[] buffer = new byte[8192];
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (timer.ElapsedMilliseconds > TimeoutMs)
                        throw new TimeoutException("Relay list download timed out.");
                    if (bytes.Length + count > MaxBytes)
                        throw new InvalidDataException("Relay list too large.");
                    bytes.Write(buffer, 0, count);
                }
                json = new UTF8Encoding(false, true).GetString(bytes.ToArray());
                Catalog result = Parse(json);
                int endpoints = 0;
                foreach (Pop pop in result.All) endpoints += pop.Relays.Count;
                if (result.All.Count < 20 || endpoints < 40 || result.Revision < Bundled().Revision)
                    throw new InvalidDataException("Incomplete or outdated relay list.");
                return result;
            }
        }

        internal static Catalog Parse(string json)
        {
            if (String.IsNullOrWhiteSpace(json) || json.Length > MaxBytes) throw Invalid();
            var parser = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 20 };
            IDictionary<string, object> root;
            try { root = AsObject(parser.DeserializeObject(json)); }
            catch (ArgumentException) { throw Invalid(); }
            catch (InvalidOperationException) { throw Invalid(); }

            if (!true.Equals(Required(root, "success"))) throw Invalid();
            var catalog = new Catalog { Revision = Integer(Required(root, "revision")) };
            if (catalog.Revision <= 0 || catalog.Revision > UInt32.MaxValue) throw Invalid();
            var sites = AsObject(Required(root, "pops"));
            if (sites.Count > 256) throw Invalid();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var site in sites)
            {
                if (!Regex.IsMatch(site.Key, @"\A[a-z0-9]{2,8}\z")) throw Invalid();
                var fields = AsObject(site.Value);
                string desc = Required(fields, "desc") as string;
                if (String.IsNullOrWhiteSpace(desc) || desc.Length > 120 ||
                    Regex.IsMatch(desc, @"[\p{C}\p{Zl}\p{Zp}]")) throw Invalid();
                var pop = new Pop { Id = site.Key, Description = desc };
                object raw;
                if (fields.TryGetValue("relays", out raw))
                {
                    object[] list = raw as object[];
                    if (list == null || list.Length > 128) throw Invalid();
                    foreach (object record in list)
                    {
                        var data = AsObject(record);
                        string ip = Required(data, "ipv4") as string;
                        if (!PublicIPv4(ip) || !seen.Add(ip) || seen.Count > 2048) throw Invalid();
                        // Ranges can differ within one site, e.g. Stockholm Kista.
                        object[] ports = Required(data, "port_range") as object[];
                        if (ports == null || ports.Length != 2) throw Invalid();
                        long low = Integer(ports[0]), high = Integer(ports[1]);
                        if (low < 27000 || high > 27999 || low > high || high - low >= 256)
                            throw Invalid();
                        pop.Relays.Add(new Relay { Ip = ip, Low = (int)low, High = (int)high });
                    }
                }
                if (pop.Relays.Count == 0)
                    catalog.Unavailable.Add(desc + " [" + pop.Id.ToUpperInvariant() + "]");
                else
                {
                    SetLabels(pop);
                    catalog.All.Add(pop);
                }
            }
            if (catalog.All.Count == 0) throw Invalid();
            catalog.All.Sort(delegate(Pop a, Pop b)
            {
                int order = String.CompareOrdinal(a.City, b.City);
                if (order == 0) order = String.CompareOrdinal(a.Detail, b.Detail);
                return order == 0 ? String.CompareOrdinal(a.Id, b.Id) : order;
            });
            catalog.Unavailable.Sort(StringComparer.Ordinal);
            return catalog;
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("Invalid relay list. No changes were made.");
        }

        private static IDictionary<string, object> AsObject(object value)
        {
            var obj = value as IDictionary<string, object>;
            if (obj == null) throw Invalid();
            return obj;
        }

        private static object Required(IDictionary<string, object> obj, string key)
        {
            object value;
            if (!obj.TryGetValue(key, out value) || value == null) throw Invalid();
            return value;
        }

        private static long Integer(object value)
        {
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            throw Invalid();
        }

        // Accept canonical, individual IPv4 addresses. Reject local, shared,
        // documentation, special-use, multicast and reserved address blocks.
        private static bool PublicIPv4(string ip)
        {
            IPAddress address;
            if (ip == null || ip.Length > 15 || !IPAddress.TryParse(ip, out address) ||
                address.AddressFamily != AddressFamily.InterNetwork || address.ToString() != ip)
                return false;
            byte[] bytes = address.GetAddressBytes();
            int a = bytes[0], b = bytes[1], c = bytes[2];
            if (a == 0 || a == 10 || a == 127 || a >= 224) return false;
            if (a == 100 && b >= 64 && b <= 127) return false;
            if (a == 169 && b == 254) return false;
            if (a == 172 && b >= 16 && b <= 31) return false;
            if (a == 192 && (b == 168 || (b == 0 && (c == 0 || c == 2)) ||
                             (b == 88 && c == 99))) return false;
            if (a == 198 && (b == 18 || b == 19 || (b == 51 && c == 100))) return false;
            return !(a == 203 && b == 0 && c == 113);
        }

        private static void SetLabels(Pop pop)
        {
            // Valve's geo values are inconsistent for some locations. The region
            // grouping is display metadata. New IDs remain individually selectable.
            switch (pop.Id)
            {
                case "ams": case "fra": case "dfra": case "fsn": case "hel": case "dhel":
                case "lhr": case "dlhr": case "mad": case "par": case "sto": case "sto2":
                case "dsto": case "vie": case "dvie": case "waw":
                    pop.Region = "Europe"; break;
                case "atl": case "dfw": case "eat": case "iad": case "lax": case "ord": case "sea":
                    pop.Region = "North America"; break;
                case "eze": case "gru": case "lim": case "scl":
                    pop.Region = "South America"; break;
                case "bom2": case "maa2": case "hkg": case "seo": case "sgp": case "tyo":
                case "ctu": case "ctum": case "ctut": case "ctuu":
                case "pek": case "pekm": case "pekt": case "peku":
                case "pvg": case "pvgm": case "pvgt": case "pvgu":
                case "tgd": case "tgdm": case "tgdt": case "tgdu":
                    pop.Region = "Asia"; break;
                case "jnb": pop.Region = "Africa"; break;
                case "gum": case "syd": pop.Region = "Oceania"; break;
                case "dxb": case "dfjr": pop.Region = "Middle East"; break;
                default: pop.Region = "Other"; break;
            }

            string city = pop.Description.Trim();
            int bracket = city.LastIndexOf(" (", StringComparison.Ordinal);
            string detail = "";
            if (bracket > 0 && city.EndsWith(")", StringComparison.Ordinal))
            {
                detail = city.Substring(bracket + 2, city.Length - bracket - 3);
                city = city.Substring(0, bracket);
            }
            if (detail == "United Arab Emirates") detail = "UAE";
            if (pop.Id == "gum") detail = "United States";
            string network = city.StartsWith("Datapacket ", StringComparison.Ordinal) ? "Datapacket" : "";
            city = Regex.Replace(city, @"^(Datapacket|Alibaba Cloud|Tencent|Hetzner) ", "");
            int separator = city.IndexOf(" - ", StringComparison.Ordinal);
            if (separator > 0)
            {
                network = city.Substring(separator + 3);
                city = city.Substring(0, separator);
            }
            if (city == "Tokyo Koto City") { city = "Tokyo"; network = "Koto City"; }
            if (network.Length > 0) detail = detail.Length == 0 ? network : detail + " \u00b7 " + network;
            pop.City = city;
            pop.Detail = detail.Length == 0 ? pop.Region : detail;
        }
    }
}
