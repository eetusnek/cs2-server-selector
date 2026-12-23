using System;
using System.IO;
using System.Linq;

namespace Selector
{
    internal static class CatalogTests
    {
        // This fixture never leaves the process. It covers two port ranges within
        // one site, an unknown future site and a site without any relay addresses.
        private const string Sample = @"{
            ""success"":true, ""revision"":1234, ""pops"":{
                ""sto"":{""desc"":""Stockholm - Kista (Sweden)"",""relays"":[
                    {""ipv4"":""155.133.248.36"",""port_range"":[27015,27060]},
                    {""ipv4"":""155.133.248.37"",""port_range"":[27015,27140]}]},
                ""new1"":{""desc"":""New site"",""relays"":[
                    {""ipv4"":""155.133.248.40"",""port_range"":[27015,27044]}]},
                ""hel"":{""desc"":""Hetzner Helsinki (Finland)""}
            }}";

        private static void Reject(string input)
        {
            try { Catalog.Parse(input); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid relay catalog accepted.");
        }

        internal static void Run()
        {
            var bundled = Catalog.Bundled();
            if (bundled.All.Count < 20 || bundled.All.Sum(p => p.Relays.Count) < 40 ||
                bundled.All.Any(p => p.Relays.Count == 0 || String.IsNullOrEmpty(p.City)))
                throw new Exception("Incomplete embedded relay list.");

            var sample = Catalog.Parse(Sample);
            var site = sample.All.Single(p => p.Id == "sto");
            if (sample.Revision != 1234 || sample.All.Count != 2 || site.City != "Stockholm" ||
                site.Detail != "Sweden \u00b7 Kista" || site.Region != "Europe" ||
                sample.All.Single(p => p.Id == "new1").Region != "Other" ||
                !sample.Unavailable.Single().Contains("HEL") ||
                !sample.Unavailable.Single().Contains("Helsinki"))
                throw new Exception("Unexpected relay labels or availability.");
            if (site.Relays.Count != 2 || site.Relays.Any(r => r.Low != 27015) ||
                site.Relays.Single(r => r.Ip == "155.133.248.36").High != 27060 ||
                site.Relays.Single(r => r.Ip == "155.133.248.37").High != 27140)
                throw new Exception("Relay port ranges were merged or lost.");

            foreach (string ip in new[] {
                "0.0.0.0", "10.1.1.1", "100.64.0.1", "127.0.0.1", "169.254.0.1",
                "172.31.0.1", "192.168.10.1", "192.0.2.1", "198.18.1.1", "198.51.100.1",
                "203.0.113.1", "224.1.1.1", "255.255.255.255", "8.8.8.8/8", "8.8.8.8,1.1.1.1",
                "8.8.8.8-8.8.8.9", "8.1", "::ffff:8.8.8.8", "*", "155.133.248.40" })
                Reject(Sample.Replace("155.133.248.36", ip));
            foreach (string range in new[] {
                "1,65535", "27015,27010", "27000,27256", "27015,28000", "27015",
                "27015,27016,27017", "27015,2147483648", "27015,27016.5", "27015,\"27060\"" })
                Reject(Sample.Replace("27015,27060", range));
            Reject(null);
            Reject(Sample.Substring(0, Sample.Length - 2));
            Reject(Sample.Replace("true", "false"));
            Reject(Sample.Replace("1234", "-1"));
            Reject(Sample.Replace("new1", "x/y"));
            Reject(Sample.Replace("New site", "New\\nsite"));
            Reject(Sample.Replace("relays", "missing"));
            Reject(new string(' ', 1024 * 1024) + Sample);
        }
    }
}
