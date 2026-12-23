using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Selector
{
    internal sealed partial class Dashboard
    {
        void Modal(string title, string body, string action, Action run)
        {
            if (Find<Grid>("Modal").Visibility!=Visibility.Visible) lastFocus=Keyboard.FocusedElement;
            accepted=run;
            Find<StackPanel>("UpdatePanel").Visibility=Visibility.Collapsed;
            Find<ScrollViewer>("DialogScroll").Visibility=Visibility.Visible;
            Btn("Versions").Visibility=Visibility.Collapsed;
            Text("DialogTitle").Text=title;
            Text("DialogBody").Text=body;
            Btn("Cancel").Content="Cancel";
            Btn("Confirm").Content=action;
            Btn("Cancel").Visibility=run==null ? Visibility.Collapsed : Visibility.Visible;
            foreach (UIElement child in Root.Children)
                if (child!=Find<Grid>("Modal")) child.IsEnabled=false;
            Find<Grid>("Modal").Visibility=Visibility.Visible;
            Find<ScrollViewer>("DialogScroll").ScrollToTop();
            (run==null ? Btn("Confirm") : Btn("Cancel")).Focus();
        }

        void CloseDialog()
        {
            accepted=null;
            Find<StackPanel>("UpdatePanel").Visibility=Visibility.Collapsed;
            Find<Grid>("Modal").Visibility=Visibility.Collapsed;
            foreach (UIElement child in Root.Children) child.IsEnabled=true;
            UpdateStatus();
            if (lastFocus!=null) Keyboard.Focus(lastFocus);
        }
        void Notice(string title, string body) { Modal(title,body,"Close",null); }

        internal void Help()
        {
            var n=Data.Unavailable.Count;
            string body="A red X marks a site to block. A green check leaves it open. While the filter is off, the list is a preview. Use the power switch to turn filtering on or off."+
                "\n\nYou can edit an active filter. Will block and Will allow mark pending changes. Choose Apply changes to review them or Revert to discard them. The current rules stay active until you confirm."+
                "\n\nClose CS2 before switching the filter on or off. Changing an active route during a match can disconnect you. Rules stay in Windows Firewall after closing. Switch off before deleting the selector. This works even after uninstalling CS2."+
                "\n\nSteam may reroute connections. A relay does not determine the final game server, player location or language. Blocking routes may increase latency or prevent matchmaking."+
                "\n\nSkip Baltic blocks Helsinki, both Stockholm sites and Warsaw. Western Europe keeps Amsterdam, Frankfurt, London, Madrid and Paris. Europe only keeps all European sites."+
                "\n\nUpdate list refreshes Valve’s relay addresses for this session. It never writes rules. Hover over a site for IP addresses and UDP ports."+
                "\n\nApp updates checks GitHub in the background when the window opens. Use Check now to retry, or choose an update or a previous version. The EXE changes only after confirmation. Reopen it to run the selected version."+
                "\n\nValve SDR  /  730  /  rev. "+Data.Revision+"  /  "+Data.All.Sum(p=>p.Relays.Count)+" IP"+
                "\nSites without published relay addresses ("+n+")\n"+String.Join("\n",Data.Unavailable)+
                "\n\nCtrl+F  Search     Esc  Reset view     F5  Update"+
                "\n\nIndependent community tool. Not affiliated with Valve.";
            Notice("How it works",body);
        }

        void WaitFor(string message)
        {
            Busy=true;
            Modal(message,"Please wait…","",null);
            Btn("Confirm").Visibility=Visibility.Collapsed;
        }

        void Finished()
        {
            Busy=false;
            Btn("Confirm").Visibility=Visibility.Visible;
            CloseDialog();
        }

        internal async void Recheck()
        {
            WaitFor("Checking firewall");
            try
            {
                State=await Task.Run(()=>Firewall.Inspect(Data.All));
                Failed=false;
                Finished();
                Render();
            }
            catch(Exception e)
            {
                Failed=true; Finished();
                Notice("Cannot read Windows Firewall",e.Message);
            }
        }

        async void RefreshList()
        {
            if (Busy) return;
            WaitFor("Updating relay list");
            try
            {
                var latest=await Task.Run(()=>Catalog.Download());
                if (latest.Revision<Data.Revision) throw new InvalidOperationException("Received an older revision.");
                var check=await Task.Run(()=>Firewall.Inspect(latest.All));
                var valid=new HashSet<string>(latest.All.Select(p=>p.Id));
                Data=latest; State=check; Failed=false;
                Manual.IntersectWith(valid);
                if (Mode==3) Pick.IntersectWith(valid); else Pick=Preset(Data,Mode);
                Finished(); ResetSearch(); Render();
                Notice("Relay list updated",
                    Data.All.Count+" sites  /  "+Data.All.Sum(p=>p.Relays.Count)+" IP  /  rev. "+Data.Revision+
                    "\n\n"+"This update applies to the current session. Existing firewall rules are unchanged. Review the selected sites before applying.");
            }
            catch(Exception e)
            {
                Finished();
                Notice("Update failed",
                    "Keeping the current list and rules."+"\n\n"+e.Message);
            }
        }

        void Request(bool clear)
        {
            if (Busy) return;
            if (Failed) { Recheck(); return; }
            if (!clear)
            {
                if (!State.Enabled)
                {
                    Notice("Firewall unavailable",
                        "Windows Firewall is off or local rules are restricted. No settings have been changed.");
                    return;
                }
                if (!Steam.Valid(Game)) { HasGame=false; Redraw(false); Locate(); return; }
                if (Pick.Count==0 || Pick.Count>=Data.All.Count) return;
            }
            bool running=Steam.Running();
            if (running && (clear || !State.Exists)) { CloseGame(); return; }
            Review(clear,running);
        }

        void CloseGame()
        {
            Notice("Close CS2 first","Finish your match and close the game before changing routes. No rules were changed.");
        }

        static string Sites(string title, IEnumerable<Pop> items)
        {
            var names=items.GroupBy(p=>p.City).Select(g=>g.Key+" ("+String.Join(", ",g.Select(p=>p.Id.ToUpperInvariant()))+")");
            string list=String.Join(", ",names);
            return list.Length==0 ? "" : "\n\n"+title+"\n"+list;
        }

        internal void Review(bool clear, bool running=false)
        {
            if (clear)
            {
                Modal("Disable the filter?",
                    "Remove all Windows Firewall rules created by CS2 Server Selector. Other rules are left in place.",
                    "Disable filter",()=>Commit(true,false));
                return;
            }
            var sites=Data.All.Where(p=>Pick.Contains(p.Id)).ToList();
            int remaining=Data.All.Count-sites.Count;
            string body=running ? "CS2 is running. Changing routes can disconnect you. Finish your match before applying changes.\n\n" : "";
            body+=sites.Count+" blocked   /   "+remaining+" allowed   /   "+Addresses+" IP addresses";
            if (State.Exists && !State.Inconsistent)
            {
                body+=Sites("ALLOW AGAIN",Data.All.Where(p=>State.Blocked.Contains(p.Id) && !Pick.Contains(p.Id)));
                body+=Sites("BLOCK",sites.Where(p=>!State.Blocked.Contains(p.Id)));
                body+=Sites("KEEP BLOCKED",sites.Where(p=>State.Blocked.Contains(p.Id)));
            }
            else body+=Sites("BLOCK",sites);
            body+="\n\nCS2   /   Outbound UDP\n"+Game+
                "\n\nThese rules stay in Windows Firewall after you exit. Turn the switch off to remove them.";
            Modal(State.Exists ? "Review changes" : "Review blocks",body,running ? "Apply while running" : "Confirm",()=>Commit(false,running));
        }

        async void Commit(bool clear, bool warned)
        {
            if (Steam.Running() && !warned)
            {
                if (State.Exists && !clear) Review(false,true);
                else CloseGame();
                return;
            }
            var blocked=new HashSet<string>(Pick);
            var expected=State;
            WaitFor("Updating firewall");
            Exception error=null;
            try
            {
                await Task.Run(delegate
                {
                    var current=Firewall.Inspect(Data.All);
                    if (current.Exists!=expected.Exists || current.Inconsistent!=expected.Inconsistent ||
                        !current.Blocked.SetEquals(expected.Blocked) || !String.Equals(current.Path,expected.Path,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Rules changed elsewhere. Review the current state and try again.");
                    if (clear) Firewall.Clear(); else Firewall.Apply(Game, Data.All, blocked);
                });
            }
            catch (Exception e) { error=e; }
            try
            {
                State=await Task.Run(()=>Firewall.Inspect(Data.All));
                Failed=false;
                if (error==null && (clear ? State.Exists : (!State.Exists || Dirty || !State.Enabled)))
                    error=new InvalidOperationException("Could not verify the new state. Check the rules in Windows Firewall.");
            }
            catch (Exception e) { Failed=true; error=error??e; }
            Finished();
            Render();
            if (error!=null) Notice("Check firewall rules",error.Message);
        }
    }
}
