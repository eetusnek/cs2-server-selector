using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Selector
{
    // Let Windows normalize detached rule objects, but never access the policy store.
    internal static class FirewallTests
    {
        private const string Game = @"C:\Games\Counter-Strike 2\game\bin\win64\cs2.exe";

        private sealed class MemoryRules : IRuleStore
        {
            public readonly List<object> Items = new List<object>();
            public bool Enabled { get; set; }
            public IEnumerable Rules { get { return Items; } }
            public int FailOnAdd, FailOnRemove;
            public bool RequireCoverage;

            public void Add(object rule)
            {
                if (--FailOnAdd == 0) throw new InvalidOperationException("Injected add failure.");
                Items.Add(rule);
            }

            public void Remove(string name)
            {
                if (--FailOnRemove == 0) throw new InvalidOperationException("Injected remove failure.");
                Items.RemoveAll(r => (string)((dynamic)r).Name == name);
                if (RequireCoverage && !Items.Any(r => (string)((dynamic)r).Grouping=="CS2 Server Selector"))
                    throw new Exception("Selector was switched off during an edit.");
            }
        }

        private static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception("Firewall test failed: " + description);
        }

        private static void Reject(Action operation, string description)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            catch (InvalidDataException) { return; }
            throw new Exception("Unexpected firewall success: " + description);
        }

        internal static void Run(List<Pop> all)
        {
            var store = new MemoryRules { Enabled = true };
            var classic = new HashSet<string> { "dhel", "sto", "sto2", "waw" };
            var old = Firewall.Plan(Game, all, classic);
            Check(old.Count == 5, "two different port ranges for Stockholm Kista");
            Check(old.Sum(r => ((string)((dynamic)r).RemoteAddresses).Split(',').Length) == 29,
                "classic profile relay count");
            var next = Firewall.Plan(Game, all, new HashSet<string>(all.Where(p => p.Id != "ams").Select(p => p.Id)));
            var unrelated = Firewall.Plan(Game, all, new HashSet<string> { "ams" }).Single();
            ((dynamic)unrelated).Grouping = "Another application";
            store.Add(unrelated);
            Check(!Firewall.Inspect(store, all).Exists, "ignore unrelated group");
            Firewall.Replace(store, old);
            var state = Firewall.Inspect(store, all);
            Check(state.Enabled && state.Exists && !state.Inconsistent && state.Blocked.SetEquals(classic) &&
                state.Path == Game, "inspect after applying");

            // Replace an active selection without ever turning off the filter.
            store.RequireCoverage=true;
            var edit=new HashSet<string> { "sto", "sto2", "waw", "ams", "fra" };
            Firewall.Replace(store,Firewall.Plan(Game,all,edit));
            var applied=Firewall.Inspect(store,all);
            Check(applied.Exists && !applied.Inconsistent && applied.Blocked.SetEquals(edit) &&
                store.Items.Contains(unrelated), "live edit allows Helsinki, blocks Amsterdam and Frankfurt");
            Firewall.Replace(store,old);
            store.RequireCoverage=false;

            store.FailOnAdd = 3;
            Reject(() => Firewall.Replace(store, next), "add failure");
            Check(store.Items.Count == old.Count + 1 && old.All(store.Items.Contains), "add rollback");
            store.FailOnRemove = 2;
            Reject(() => Firewall.Replace(store, next), "remove failure");
            Check(store.Items.Count == old.Count + 1 && old.All(store.Items.Contains), "remove rollback");
            store.Enabled = false;
            Reject(() => Firewall.Replace(store, next), "disabled firewall");
            Firewall.Replace(store, new List<object>());
            Check(store.Items.Single() == unrelated, "clear with disabled profiles, preserve another group");
            store.Enabled = true;
            Firewall.Replace(store, next);
            Check(!Firewall.Inspect(store, all).Inconsistent, "large plan");
            store.Items.Remove(next[0]);
            Check(Firewall.Inspect(store, all).Inconsistent, "partial generation");
            Firewall.Replace(store, old);
            ((dynamic)old[0]).RemoteAddresses = "155.133.248.0/24";
            Check(Firewall.Inspect(store, all).Inconsistent, "changed address mask");
            ((dynamic)unrelated).Name = (string)((dynamic)old[0]).Name;
            Reject(() => Firewall.Replace(store, new List<object>()), "ambiguous display name");
            Check(store.Items.Contains(unrelated), "name collision leaves unrelated rules alone");
            foreach (var path in new[] { "cs2.exe", @"\\host\share\cs2.exe", @"C:\other.exe", @"C:\%TEMP%\cs2.exe" })
                Reject(() => Firewall.Plan(path, all, classic), "invalid game path");
            Reject(() => Firewall.Plan(Game, all, new HashSet<string> { "missing" }), "unknown POP");
            Reject(() => Firewall.Plan(Game, all, new HashSet<string>()), "empty block list");
            Reject(() => Firewall.Plan(Game, all, new HashSet<string>(all.Select(p => p.Id))), "all routes blocked");
        }
    }
}
