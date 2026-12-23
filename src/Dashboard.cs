using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace Selector
{
    internal sealed partial class Dashboard
    {
        internal RuleState State;
        internal string Game;
        internal bool HasGame;
        internal HashSet<string> Manual = new HashSet<string>();
        internal bool Busy, Failed;
        Action accepted;
        IInputElement lastFocus;
        Window window;
        ContextMenu menu;

        internal void Initialize(Window owner, RuleState state, string path)
        {
            window=owner;
            Find<TextBlock>("AppVersion").Text=Releases.Current;
            Btn("NewRelease").Click+=delegate { OpenReleasePage(); };
            State=state;
            Game=path;
            HasGame=!String.IsNullOrEmpty(Game);
            if (state.Exists)
            {
                Pick = new HashSet<string>(state.Blocked);
                Mode=3;
                for (int i=0; i<3; ++i) if (Pick.SetEquals(Preset(Data,i))) { Mode=i; break; }
            }
            Manual=new HashSet<string>(Pick);
            Btn("Exit").Click+=delegate { window.Close(); };
            Btn("Minimize").Click+=delegate { window.WindowState=WindowState.Minimized; };
            Btn("Maximize").Click+=delegate {
                if (window!=null)
                    window.WindowState=window.WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
            if (window!=null) window.StateChanged+=delegate { UpdateWindowIcon(); };
            UpdateWindowIcon();
            Btn("Help").Click+=delegate { Help(); };
            Btn("Browse").Click+=delegate { Locate(); };
            Btn("Refresh").Click+=delegate { RefreshList(); };
            Btn("Region").Click+=delegate { ShowRegions(); };
            Btn("SelectedOnly").Click+=delegate { Only=!Only; Redraw(true); };
            Btn("ResetPick").Click+=delegate
            {
                if (CanRevert)
                {
                    Pick=new HashSet<string>(State.Blocked);
                    if (Steam.Valid(State.Path)) { Game=State.Path; HasGame=true; }
                    Mode=3;
                    for (int i=0;i<3;i++) if (Pick.SetEquals(Preset(Data,i))) { Mode=i; break; }
                    if (Mode==3) Manual=new HashSet<string>(Pick);
                }
                else { Pick.Clear(); Mode=3; Manual.Clear(); }
                DrawProfiles(); ResetSearch();
            };
            Btn("ClearSearch").Click+=delegate { Find<TextBox>("Search").Clear(); };
            Find<TextBox>("Search").TextChanged+=delegate { Redraw(true); };
            Btn("Confirm").Click+=delegate { var run=accepted; CloseDialog(); if (run!=null) run(); };
            Btn("Cancel").Click+=delegate { CloseDialog(); };
            Btn("Power").Click+=delegate { Request(State.Exists); };
            Btn("Apply").Click+=delegate { if (CanUpdate) Request(false); };
            Root.PreviewKeyDown+=OnKey;
            Render();
        }

        void UpdateWindowIcon()
        {
            bool maximized=window!=null && window.WindowState==WindowState.Maximized;
            Btn("Maximize").ToolTip=maximized ? "Restore window" : "Maximize";
            System.Windows.Automation.AutomationProperties.SetName(Btn("Maximize"),Btn("Maximize").ToolTip.ToString());
            Find<System.Windows.Shapes.Path>("SizeIcon").Data=System.Windows.Media.Geometry.Parse(maximized ?
                "M1,4 H11 V14 H1 Z M4,4 V1 H14 V11 H11" : "M1,1 H13 V13 H1 Z");
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (Busy) { e.Handled=true; return; }
            if (Find<Grid>("Modal").Visibility==Visibility.Visible)
            {
                if (e.Key==Key.Escape) { CloseDialog(); e.Handled=true; }
                return;
            }
            if (e.Key==Key.Escape) { ResetSearch(); e.Handled=true; }
            if (e.Key==Key.F1) { Help(); e.Handled=true; }
            if (e.Key==Key.F5) { RefreshList(); e.Handled=true; }
            if (e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control)
            {
                var search=Find<TextBox>("Search");
                search.Focus(); search.SelectAll(); e.Handled=true;
            }
        }

        internal void Render()
        {
            Btn("Region").ToolTip="Filter the list by region";
            Btn("Help").ToolTip="How it works (F1)";
            Btn("Minimize").ToolTip="Minimize";
            Btn("Exit").ToolTip="Close • Rules stay in effect";
            Btn("Refresh").ToolTip="Get the latest list from Valve (F5)";
            Btn("ClearSearch").ToolTip="Clear search";
            Btn("SelectedOnly").ToolTip="Show only the sites marked for blocking";
            foreach (string key in new[] {"Help","Minimize","Exit","ClearSearch","Refresh"})
                System.Windows.Automation.AutomationProperties.SetName(Btn(key),Btn(key).ToolTip.ToString());
            System.Windows.Automation.AutomationProperties.SetName(Find<TextBox>("Search"), Text("Placeholder").Text);
            DrawProfiles();
            Redraw(false);
        }

        internal bool Dirty
        {
            get { return State.Inconsistent || !State.Blocked.SetEquals(Pick) ||
                !String.Equals(State.Path,Game,StringComparison.OrdinalIgnoreCase); }
        }
        bool CanRevert { get { return State.Exists && !State.Inconsistent && Dirty &&
            (!Pick.SetEquals(State.Blocked) || Steam.Valid(State.Path)); } }
        internal int Addresses { get { return Data.All.Where(p=>Pick.Contains(p.Id)).Sum(p=>p.Relays.Count); } }
        bool ValidSelection { get { return Pick.Count>0 && Pick.Count<Data.All.Count; } }
        bool CanUpdate { get { return State.Exists && State.Enabled && !Failed && Dirty && ValidSelection && HasGame; } }
        bool Unverified { get { return Failed || (State.Exists && (State.Inconsistent || !State.Enabled || !HasGame)); } }

        internal string SiteStatus(string id)
        {
            bool block=Pick.Contains(id);
            if (Unverified) return block ? "Plan: block" : "Plan: allow";
            bool live=State.Exists && State.Blocked.Contains(id);
            if (block!=live) return block ? "Will block" : "Will allow";
            return live ? "Blocked" : "Allowed";
        }

        void UpdateStatus()
        {
            bool on = State.Exists;
            bool revert = CanRevert;
            Btn("ResetPick").Content=revert ? "Revert" : "Clear selection";
            Btn("ResetPick").Visibility=revert || Pick.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            Text("Status").Text=Unverified ? "Check rules" :
                on ? "Filter on" : "Filter off";
            Text("StatusHint").Text=Failed ? "Firewall unavailable" :
                !State.Enabled ? "Firewall off or restricted" :
                State.Inconsistent ? "Rules differ from list" :
                on && !HasGame ? "Check game path" :
                !on ? "No active blocks" :
                Dirty ? "Changes pending" :
                "Stays on after closing";
            Text("GameLabel").Text=HasGame ? "CS2 detected" : "Locate CS2";
            Text("GameHint").Text=HasGame ? "Change game path" : "Choose cs2.exe";
            Btn("Browse").ToolTip=HasGame ? Game : "Browse for cs2.exe";
            bool settled=on && !Dirty && !Unverified;
            int changed=Data.All.Count(p=>Pick.Contains(p.Id)!=State.Blocked.Contains(p.Id));
            Text("Hint").Text=Unverified ? "Preview only. Check the firewall and game path to verify the rules." :
                !on ? "Preview only. Turn on the filter to block the marked sites." :
                Dirty ? "Edits are pending. Current rules stay active until you apply changes." :
                "Filter active. Click a site to block or allow it.";
            Text("Summary").Text=Pick.Count+(settled ? " blocked" : " to block")+"   /   "+
                (Data.All.Count-Pick.Count)+(settled ? " allowed" : " to allow");
            Text("Count").Text=Addresses+(Addresses==1?" IP address":" IP addresses")+
                (on && Dirty && changed!=0 ? "   ·   "+changed+(changed==1?" pending change":" pending changes") : "");
            Btn("SelectedOnly").Content=(settled?"Blocked":"To block")+"   "+Pick.Count+" / "+Data.All.Count;
            Btn("Apply").IsEnabled=CanUpdate;
            Btn("Apply").Visibility=CanUpdate ? Visibility.Visible : Visibility.Collapsed;
            Find<Border>("Switch").Background=Ink(on?249:70);
            var knob=Find<Border>("Knob");
            knob.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            knob.Background=Ink(on?15:246);
            Find<System.Windows.Shapes.Path>("PowerIcon").Stroke=Ink(on?250:14);
            Btn("Power").ToolTip=Failed ? "Check firewall again" : on ? "Remove all selector rules" :
                !HasGame ? "Locate CS2" : "Enable filter";
            System.Windows.Automation.AutomationProperties.SetName(Btn("Power"),Btn("Power").ToolTip.ToString());
            Btn("Power").IsEnabled=Failed || on || ValidSelection;
            if (!ValidSelection && !Failed) Text("Count").Text=Pick.Count==0 ? "Mark at least one site to block" :
                "Leave a site open";
        }

        void Redraw(bool reset)
        {
            Text("RegionName").Text=AreaLabel(Area);
            var search=Find<TextBox>("Search");
            Text("Placeholder").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            Btn("ClearSearch").Visibility=search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            Btn("SelectedOnly").Background=Ink(Only?235:27);
            Btn("SelectedOnly").Foreground=Ink(Only?12:239);
            DrawList();
            UpdateStatus();
            if (reset) Find<ScrollViewer>("Scroll").ScrollToTop();
        }

        internal void Choose(int index)
        {
            if (index!=3 && Mode==3) Manual=new HashSet<string>(Pick);
            if (index<3) Pick=Preset(Data,index);
            else if (Mode!=3) Pick=new HashSet<string>(Manual);
            Mode=index;
            DrawProfiles();
            ResetSearch();
        }

        internal void ToggleSite(string id)
        {
            if (!Pick.Remove(id)) Pick.Add(id);
            Custom();
            // The refreshed tile takes keyboard focus to keep tab navigation in place.
            foreach (var group in Find<StackPanel>("List").Children.OfType<UniformGrid>())
                foreach (Button tile in group.Children)
                    if ((string)tile.Tag==id) { tile.Focus(); return; }
            Btn("SelectedOnly").Focus();
        }

        internal void ToggleGroup(List<Pop> items, bool remove)
        {
            foreach (var site in items)
            {
                if (remove) Pick.Remove(site.Id);
                else Pick.Add(site.Id);
            }
            Custom();
        }
        void Custom()
        {
            Mode=3; Manual=new HashSet<string>(Pick);
            DrawProfiles(); Redraw(false);
        }

        internal void ResetSearch()
        {
            Only=false; Area="";
            if (Find<TextBox>("Search").Text.Length>0) Find<TextBox>("Search").Clear();
            else Redraw(true);
        }

        void ShowRegions()
        {
            if (menu!=null) menu.IsOpen=false;
            menu=new ContextMenu { Background=Ink(30), BorderBrush=Ink(80), Foreground=Ink(241), MinWidth=185, Padding=new Thickness(3),
                Placement=PlacementMode.Bottom, PlacementTarget=Btn("Region") };
            var labels=new[] {""}.Concat(Regions.Where(s=>Data.All.Any(p=>p.Region==s)));
            foreach (string region in labels)
            {
                var item=new MenuItem {Header=AreaLabel(region), IsChecked=Area==region, Style=(Style)Root.FindResource("RegionOption"), FontSize=14 };
                item.Click+=delegate { Area=region; Redraw(true); };
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        }

        void Locate()
        {
            var dialog=new OpenFileDialog { Title="Choose the CS2 executable",
                Filter="Counter-Strike 2|cs2.exe", CheckFileExists=true, Multiselect=false, RestoreDirectory=true };
            if (HasGame) dialog.FileName=Game;
            if (dialog.ShowDialog(window)!=true) return;
            if (!Steam.Valid(dialog.FileName))
            {
                Notice("Invalid game path","Choose a local cs2.exe file.");
                return;
            }
            Game=dialog.FileName; HasGame=true; Redraw(false);
        }
    }
}
