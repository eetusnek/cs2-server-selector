using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;

namespace Selector
{
    internal sealed class RuleState
    {
        internal string Path = "";
        internal HashSet<string> Blocked = new HashSet<string>(StringComparer.Ordinal);
        internal bool Exists, Inconsistent, Enabled;
    }

    // The test store only holds detached INetFwRule objects in memory.
    internal interface IRuleStore
    {
        bool Enabled { get; }
        IEnumerable Rules { get; }
        void Add(object rule);
        void Remove(string name);
    }

    internal sealed class WindowsRules : IRuleStore
    {
        private readonly dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true));

        public bool Enabled
        {
            get
            {
                int profiles = policy.CurrentProfileTypes;
                // NET_FW_MODIFY_STATE_INBOUND_BLOCKED (2) does not affect outbound rules.
                int modify = policy.LocalPolicyModifyState;
                if ((profiles & 7) == 0 || (modify != 0 && modify != 2)) return false;
                // FirewallEnabled is an indexed COM property, one profile at a time.
                object p = policy;
                foreach (int bit in new[] { 1, 2, 4 })
                    if ((profiles & bit) != 0 && !(bool)p.GetType().InvokeMember(
                        "FirewallEnabled", BindingFlags.GetProperty, null, p, new object[] { bit }))
                        return false;
                return true;
            }
        }

        public IEnumerable Rules { get { return (IEnumerable)policy.Rules; } }
        public void Add(object rule) { policy.Rules.Add((dynamic)rule); }
        public void Remove(string name) { policy.Rules.Remove(name); }
    }

    internal static class Firewall
    {
        private const string Group = "CS2 Server Selector";
        private const string Prefix = Group + " - ";
        private const int Udp = 17, Outbound = 2, Block = 0, AllProfiles = 0x7fffffff;
        // The generation and total detect interrupted updates and missing whole POPs.
        private static readonly Regex NamePattern = new Regex(@"\A" + Prefix +
            @"(?<id>[a-z0-9_]{1,24}) - (?<ports>\d{1,5}(?:-\d{1,5})?) \[v1-(?<batch>[a-f0-9]{32})-(?<count>\d{1,6})\]\z",
            RegexOptions.CultureInvariant);

        internal static RuleState Inspect(List<Pop> all)
        {
            return Inspect(new WindowsRules(), all);
        }

        internal static void Apply(string path, List<Pop> all, HashSet<string> blocked)
        {
            if (!Steam.Valid(path))
                throw new InvalidOperationException("Choose the installed cs2.exe on a local drive.");
            Write(Plan(path, all, blocked));
        }

        internal static void Clear()
        {
            // Cleanup must work after uninstall, even with no catalog or disabled profiles.
            Write(new List<object>());
        }

        private static void Write(List<object> rules)
        {
            using (var gate = new Mutex(false, @"Global\CS2ServerSelector.Firewall.v1"))
            {
                try
                {
                    if (!gate.WaitOne(0)) throw new InvalidOperationException("Another selector is updating the firewall.");
                }
                catch (AbandonedMutexException) { /* We now own the mutex. */ }
                try { Replace(new WindowsRules(), rules); }
                finally { gate.ReleaseMutex(); }
            }
        }

        private static bool GamePath(string path)
        {
            return !string.IsNullOrEmpty(path) && Regex.IsMatch(path, @"\A[A-Za-z]:\\") &&
                path.IndexOfAny(new[] { '%', '*', '?', '"', '|', '/', '<', '>' }) < 0 &&
                path.IndexOf(':', 2) < 0 &&
                string.Equals(Path.GetFileName(path), "cs2.exe", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase);
        }

        private static string Ports(Relay relay)
        {
            if (relay.Low < 1 || relay.High < relay.Low || relay.High > 65535)
                throw new InvalidDataException("Invalid relay port range.");
            return relay.Low.ToString(CultureInfo.InvariantCulture) + (relay.Low == relay.High
                ? "" : "-" + relay.High.ToString(CultureInfo.InvariantCulture));
        }

        private static string Address(Relay relay)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(relay.Ip, out ip) || ip.GetAddressBytes().Length != 4 ||
                ip.ToString() != relay.Ip || ip.Equals(IPAddress.Any) || IPAddress.IsLoopback(ip))
                throw new InvalidDataException("Expected an individual relay IPv4 address.");
            return relay.Ip;
        }

        // One POP may publish different port ranges for different addresses.
        internal static List<object> Plan(string path, List<Pop> all, HashSet<string> blocked)
        {
            if (!GamePath(path)) throw new InvalidDataException("Invalid cs2.exe path.");
            if (blocked == null || blocked.Count == 0 || blocked.Count >= all.Count)
                throw new InvalidOperationException("Block at least one route and keep at least one available.");
            var selected = all.Where(p => blocked.Contains(p.Id)).ToList();
            if (selected.Count != blocked.Count || selected.Any(p => p.Relays.Count == 0))
                throw new InvalidDataException("A selected route is unavailable. Review your selection.");
            var sets = selected.SelectMany(p => p.Relays.GroupBy(Ports)
                .Select(g => new { p.Id, Ports = g.Key, Addresses = string.Join(",", g.Select(Address)) })).ToList();
            var suffix = " [v1-" + Guid.NewGuid().ToString("N") + "-" +
                sets.Count.ToString(CultureInfo.InvariantCulture) + "]";
            var result = new List<object>();
            foreach (var set in sets)
            {
                string name = Prefix + set.Id + " - " + set.Ports + suffix;
                if (!NamePattern.IsMatch(name)) throw new InvalidDataException("Invalid relay identifier.");
                dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwRule", true));
                rule.Name = name;
                rule.Grouping = Group;
                rule.Description = "CS2 outbound Steam relay filter. Remove using CS2 Server Selector.";
                rule.ApplicationName = path;
                rule.Protocol = Udp; // COM requires protocol before ports.
                rule.RemotePorts = set.Ports;
                rule.RemoteAddresses = set.Addresses;
                rule.Direction = Outbound;
                rule.Profiles = AllProfiles;
                rule.Action = Block;
                rule.Enabled = true;
                result.Add((object)rule);
            }
            return result;
        }

        private static string Name(object rule) { return (string)((dynamic)rule).Name; }

        private static Dictionary<string, object> Owned(IRuleStore store)
        {
            // Remove() accepts only a display name. Refuse ambiguous duplicates,
            // even if only one of them has our grouping.
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object rule in store.Rules)
            {
                var name = Name(rule);
                if (name == null || !name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
                bool own = NamePattern.IsMatch(name) && (string)((dynamic)rule).Grouping == Group;
                if (!seen.Add(name) && (own || result.ContainsKey(name)))
                    throw new InvalidOperationException("Duplicate selector rule names. Review Windows Firewall before continuing.");
                if (own) result.Add(name, rule);
            }
            return result;
        }

        private static string[] Addresses(string list)
        {
            // INetFwRule may normalize a single IP to a host mask. Never drop a subnet mask.
            return (list ?? "").Split(',').Select(s => Regex.Replace(s.Trim(), @"/(?:255\.255\.255\.255|32)$", ""))
                .OrderBy(s => s, StringComparer.Ordinal).ToArray();
        }

        private static bool Matches(dynamic rule, string path, string ports, IEnumerable<string> addresses)
        {
            return (bool)rule.Enabled && (int)rule.Protocol == Udp && (int)rule.Direction == Outbound &&
                (int)rule.Action == Block && ((int)rule.Profiles & 7) == 7 &&
                string.Equals((string)rule.ApplicationName, path, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty((string)rule.ServiceName) && (object)rule.Interfaces == null &&
                string.Equals((string)rule.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase) &&
                (string)rule.LocalAddresses == "*" && (string)rule.LocalPorts == "*" &&
                (string)rule.RemotePorts == ports &&
                Addresses((string)rule.RemoteAddresses).SequenceEqual(addresses.OrderBy(s => s, StringComparer.Ordinal));
        }

        internal static RuleState Inspect(IRuleStore store, List<Pop> all)
        {
            var rules = Owned(store);
            var state = new RuleState { Enabled = store.Enabled, Exists = rules.Count > 0 };
            if (!state.Exists) return state;
            state.Path = (string)((dynamic)rules.Values.First()).ApplicationName ?? "";
            if (!GamePath(state.Path)) { state.Inconsistent = true; state.Path = ""; }
            string batch = null;
            int expected = 0;
            foreach (var pair in rules)
            {
                var fields = NamePattern.Match(pair.Key).Groups;
                if (batch == null) batch = fields["batch"].Value;
                if (fields["batch"].Value != batch ||
                    fields["count"].Value != rules.Count.ToString(CultureInfo.InvariantCulture))
                    state.Inconsistent = true;
                string id = fields["id"].Value;
                var pop = all.FirstOrDefault(p => p.Id == id);
                if (pop == null) { state.Inconsistent = true; continue; }
                if (state.Blocked.Add(id)) expected += pop.Relays.GroupBy(Ports).Count();
                string ports = fields["ports"].Value;
                var ips = pop.Relays.Where(r => Ports(r) == ports).Select(Address).ToList();
                if (ips.Count == 0 || !Matches(pair.Value, state.Path, ports, ips)) state.Inconsistent = true;
            }
            if (expected != rules.Count || state.Blocked.Count == all.Count) state.Inconsistent = true;
            return state;
        }

        internal static void Replace(IRuleStore store, List<object> next)
        {
            if (next.Count > 0 && !store.Enabled)
                throw new InvalidOperationException("Windows Firewall is off or local rules are restricted by policy.");
            var old = Owned(store);
            var planned = next.ToDictionary(Name, StringComparer.OrdinalIgnoreCase);
            if (planned.Keys.Any(old.ContainsKey)) throw new InvalidOperationException("Duplicate rule generation.");
            try
            {
                // Stage and verify new rules before retiring the previous generation.
                foreach (object rule in next) store.Add(rule);
                if (next.Count > 0)
                {
                    var staged = Owned(store);
                    foreach (var pair in planned)
                    {
                        dynamic want = pair.Value;
                        if (!staged.ContainsKey(pair.Key) || !Matches(staged[pair.Key], (string)want.ApplicationName,
                            (string)want.RemotePorts, Addresses((string)want.RemoteAddresses)))
                            throw new InvalidOperationException("Windows did not retain the requested filter.");
                    }
                }
                foreach (string name in old.Keys) store.Remove(name);
                if (!new HashSet<string>(planned.Keys).SetEquals(Owned(store).Keys))
                    throw new InvalidOperationException("Firewall verification failed.");
            }
            catch (Exception error)
            {
                try
                {
                    var current = Owned(store);
                    foreach (var pair in old)
                        if (!current.ContainsKey(pair.Key)) store.Add(pair.Value);
                    foreach (var name in planned.Keys)
                        if (current.ContainsKey(name)) store.Remove(name);
                    if (!new HashSet<string>(old.Keys).SetEquals(Owned(store).Keys))
                        throw new InvalidOperationException("The original rules could not be verified.");
                }
                catch (Exception rollback)
                {
                    throw new InvalidOperationException("Update and rollback failed. Review the '" + Group +
                        "' group in Windows Firewall. " + rollback.Message, new AggregateException(error, rollback));
                }
                throw new InvalidOperationException("No change applied. " + error.Message, error);
            }
        }
    }
}
