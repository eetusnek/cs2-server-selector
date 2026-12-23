using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Selector
{
    internal static class Runner
    {
        const string Example = @"C:\Games\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe";
        static void Check(bool success, string reason)
        {
            if (!success) throw new Exception(reason);
        }

        static Dashboard Sample(Catalog data, bool active)
        {
            var d=new Dashboard(data);
            var state=new RuleState { Enabled=true, Exists=active };
            if (active) { state.Blocked=Dashboard.Preset(data,0); state.Path=Example; }
            d.Initialize(null,state,Example);
            return d;
        }

        static void Layout(Dashboard d,int width,int height)
        {
            var size=new Size(width,height);
            // A size change can rebuild the list after the first arrange.
            for (int pass=0; pass<2; ++pass)
            {
                d.Root.Measure(size);
                d.Root.Arrange(new Rect(size));
                d.Root.UpdateLayout();
            }
        }

        static void Render(Dashboard d,string destination,int width=1024,int height=728)
        {
            Layout(d,width,height);
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(d.Root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(destination)) encoder.Save(f);
        }

        static void MixedSelection(Dashboard d)
        {
            d.ToggleSite("dhel");
            d.ToggleSite("ams");
            d.ToggleSite("fra");
            d.Find<ScrollViewer>("Scroll").ScrollToTop();
        }

        static void Screens(Catalog data,string dir)
        {
            Directory.CreateDirectory(dir);
            Render(Sample(data,false),Path.Combine(dir,"selector.png"));
            Render(Sample(data,true),Path.Combine(dir,"active.png"),1440,860);
            Render(Sample(data,true),Path.Combine(dir,"compact.png"),820,600);
            var update=Sample(data,false);
            update.SetVersions(ExampleVersions(true),"18:42");
            Render(update,Path.Combine(dir,"update.png"),820,600);
            Click(update,"NewRelease");
            Render(update,Path.Combine(dir,"versions.png"));
            var restore=Sample(data,false);
            restore.SetVersions(ExampleVersions(false),"18:42");
            Click(restore,"NewRelease");
            Render(restore,Path.Combine(dir,"restore.png"));
            var custom=Sample(data,true);
            MixedSelection(custom);
            Render(custom,Path.Combine(dir,"custom.png"));
            custom.Review(false);
            Render(custom,Path.Combine(dir,"review.png"));
        }

        static IEnumerable<UniformGrid> Groups(Dashboard d)
        {
            return d.Find<StackPanel>("List").Children.OfType<UniformGrid>();
        }

        static int Visible(Dashboard d)
        {
            return Groups(d).Sum(g=>g.Children.Count);
        }

        static void CheckLayout(Dashboard d,int width,int height,int columns)
        {
            Layout(d,width,height);
            Check(Visible(d)==d.Data.All.Count,"Lost sites while resizing to "+width);
            Check(Groups(d).All(g=>columns==3 ? g.Columns>=3 : g.Columns==columns),
                  "Unexpected column count at "+width+"x"+height);
            var mascot=d.Find<System.Windows.Shapes.Rectangle>("HeaderMascot");
            Check(mascot!=null && mascot.ActualWidth>0 && mascot.ActualHeight>0 &&
                  mascot.Visibility==Visibility.Visible,"Title bar mascot at "+width);
            Check(mascot.OpacityMask!=null && d.Root.FindName("Radar")==null && d.Root.FindName("Mascot")==null,
                  "Only the title bar logo should remain at "+width);
            var title=d.Find<Border>("TitleBar");
            var power=d.Find<Button>("Power");
            var profiles=d.Find<StackPanel>("Profiles");
            double powerY=power.TranslatePoint(new Point(),d.Root).Y;
            double profilesY=profiles.TranslatePoint(new Point(),d.Root).Y;
            Check(powerY>=title.ActualHeight && powerY<title.ActualHeight+48 &&
                  profilesY>powerY+power.ActualHeight && profilesY+profiles.ActualHeight<=d.Find<Button>("Browse").TranslatePoint(new Point(),d.Root).Y,
                  "Switch directly below the title and all presets above the footer at "+width);
            var maximize=d.Find<Button>("Maximize");
            Check(maximize!=null && maximize.Visibility==Visibility.Visible && maximize.IsEnabled,
                  "Maximize control at "+width);
        }

        static void CheckApply(Dashboard d,bool available,string scenario)
        {
            var apply=d.Find<Button>("Apply");
            Check((apply.Visibility==Visibility.Visible)==available && apply.IsEnabled==available,
                  "Apply visibility or enabled state: "+scenario);
        }

        static void CheckSwitch(Dashboard d,bool on,bool enabled)
        {
            var power=d.Find<Button>("Power");
            Check(power.Visibility==Visibility.Visible && power.IsEnabled==enabled,"Power availability");
            Check(d.Find<Border>("Knob").HorizontalAlignment==
                  (on ? HorizontalAlignment.Right : HorizontalAlignment.Left),"Switch position");
            Check(d.Find<TextBlock>("Status").Text==(on ? "Filter on" : "Filter off"),"English filter status");
        }

        static List<ReleaseItem> ExampleVersions(bool newer)
        {
            var hash=new string('a',64);
            var list=new List<ReleaseItem>{ new ReleaseItem("V1.1",hash,342528), new ReleaseItem(Releases.Current,hash,352000) };
            if (newer) list.Add(new ReleaseItem("V1.3",hash,353000));
            return list;
        }

        static void Click(Dashboard d,string name)
        {
            var button=d.Find<Button>(name);
            Check(button.IsEnabled && button.Visibility==Visibility.Visible,"Cannot click "+name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void UiTests(Catalog data)
        {
            var preview=Sample(data,true);
            var alert=preview.Find<Button>("NewRelease");
            Check(preview.Find<TextBlock>("AppVersion").Text==Releases.Current &&
                  alert.Visibility==Visibility.Visible &&
                  preview.Find<Border>("UpdateBadge").Visibility==Visibility.Collapsed,"Version and default update state");
            preview.Review(true);
            string dialog=preview.Find<TextBlock>("DialogBody").Text;
            preview.SetVersions(ExampleVersions(true),"18:42");
            Layout(preview,800,590);
            Check(preview.Find<Grid>("Modal").Visibility==Visibility.Visible &&
                  dialog==preview.Find<TextBlock>("DialogBody").Text && !alert.IsEnabled,
                  "A release notification must not replace the firewall dialog");
            preview.Find<Button>("Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(preview,800,590);
            var version=preview.Find<TextBlock>("AppVersion");
            Check(alert.Visibility==Visibility.Visible && alert.IsEnabled &&
                  version.TranslatePoint(new Point(version.ActualWidth,0),preview.Root).X <
                  alert.TranslatePoint(new Point(),preview.Root).X,"Release notice at minimum width");
            Check(preview.Find<Border>("UpdateBadge").Visibility==Visibility.Visible,"Update marker");
            Click(preview,"NewRelease");
            Layout(preview,800,590);
            Check(preview.Find<StackPanel>("UpdatePanel").Visibility==Visibility.Visible,"Version panel");
            Check(preview.Find<Button>("CheckAgain").IsEnabled && preview.Find<Button>("InstallRelease").Content.ToString()=="Update to V1.3","Manual and new release controls");
            Check(preview.Find<Grid>("EarlierRow").Visibility==Visibility.Visible &&
                  preview.Find<Button>("RestoreRelease").Content.ToString()=="Restore V1.1","Rollback available");
            Click(preview,"InstallRelease");
            Check(preview.Find<TextBlock>("DialogTitle").Text=="Update to V1.3?","Ask first");
            Click(preview,"Cancel");
            preview.SetVersions(ExampleVersions(false),"18:43");
            Click(preview,"NewRelease");
            Check(preview.Find<Button>("InstallRelease").Visibility==Visibility.Collapsed &&
                  preview.Find<Border>("UpdateBadge").Visibility==Visibility.Collapsed,"Already up to date");
            Click(preview,"RestoreRelease");
            Check(preview.Find<TextBlock>("DialogTitle").Text=="Restore V1.1?","Confirm rollback");
            Click(preview,"Cancel");
            preview.SetVersions(null,"18:44");
            Click(preview,"NewRelease");
            Check(preview.Find<Grid>("EarlierRow").Visibility==Visibility.Collapsed &&
                  preview.Find<Button>("CheckAgain").IsEnabled && preview.Find<TextBlock>("ReleaseHeadline").Text.Contains("Could not"),"Offline retry");
            Click(preview,"Confirm");
            Check(preview.State.Exists && !preview.Dirty && !preview.Busy,"Checks must not edit rules");
            var d=Sample(data,false);
            Check(d.Addresses==29 && d.Pick.Count==4 && !d.State.Exists && Visible(d)==data.All.Count,"Default");
            Check(d.Root.FindName("Language")==null,"English-only interface");
            CheckLayout(d,820,600,1);
            CheckLayout(d,1024,728,2);
            CheckLayout(d,1440,880,3);
            CheckLayout(d,1024,728,2);
            CheckSwitch(d,false,true);
            CheckApply(d,false,"off with a valid preset");
            Check(d.SiteStatus("dhel")=="Will block" && d.SiteStatus("ams")=="Allowed",
                  "Preview distinguishes selected and allowed sites");
            var scroll=d.Find<ScrollViewer>("Scroll");
            Check(scroll.ScrollableHeight>0,"List can scroll");
            scroll.ScrollToEnd(); d.Root.UpdateLayout();
            Check(Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<1,"Last group reachable");
            d.Find<Button>("ResetPick").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(d.Pick.Count==0 && !d.State.Exists,"Clear draft");
            CheckSwitch(d,false,false);
            CheckApply(d,false,"empty draft");
            d.Area="Oceania";
            d.Render();
            Check(Visible(d)==2,"Region filter");
            Check(d.Find<TextBlock>("RegionName").Text=="Oceania","English region name");
            d.ResetSearch();
            d.Find<TextBox>("Search").Text="Sweden";
            Check(Visible(d)==2,"Search by English country");
            d.ResetSearch();
            d.Choose(1);
            Check(d.Pick.Count==39 && !d.Pick.Contains("dfra") && !d.Pick.Contains("mad"),"Western Europe");
            d.Choose(2);
            Check(d.Pick.Count==33 && d.Pick.Contains("tyo") && !d.Pick.Contains("sto"),"Europe only");
            d.Choose(0); d.ToggleSite("ams"); d.Choose(2); d.Choose(3);
            Check(d.Mode==3 && d.Pick.Count==5 && d.Pick.Contains("ams"),"Custom restore");
            CheckApply(d,false,"custom draft while off");
            CheckSwitch(d,false,true);
            d.Find<TextBox>("Search").Text="StOcKhOlM";
            Check(Visible(d)==2,"Search by city");
            d.Find<TextBox>("Search").Text="DHEL";
            Check(Visible(d)==1,"Search by ID");
            d.ResetSearch(); d.ToggleGroup(data.All,true);
            Check(d.Pick.Count==0,"Empty set");
            CheckSwitch(d,false,false);
            d.ToggleGroup(data.All,false);
            Check(d.Pick.Count==data.All.Count,"Full set");
            CheckSwitch(d,false,false);
            CheckApply(d,false,"full draft");
            d.ToggleSite("ams");
            CheckSwitch(d,false,true);
            CheckApply(d,false,"one site open while off");

            // Exercise the review and cancellation flows without confirming a write.
            d=Sample(data,true);
            Check(!d.Dirty && d.Mode==0,"Active preset");
            CheckSwitch(d,true,true);
            CheckApply(d,false,"unchanged active filter");
            Check(d.SiteStatus("dhel")=="Blocked" && d.SiteStatus("ams")=="Allowed","Active site labels");
            MixedSelection(d);
            Check(d.Dirty && d.State.Blocked.SetEquals(Dashboard.Preset(data,0)) && d.Pick.Count==5,
                  "Mixed draft leaves active blocks unchanged");
            Check(d.SiteStatus("dhel")=="Will allow" && d.SiteStatus("ams")=="Will block" &&
                  d.SiteStatus("fra")=="Will block","Pending additions and removal");
            Check(d.SiteStatus("sto")=="Blocked" && d.SiteStatus("mad")=="Allowed",
                  "Unchanged sites retain their active labels");
            Check(Visible(d)==data.All.Count,"Mixed draft keeps the full list visible");
            CheckSwitch(d,true,true);
            CheckApply(d,true,"changed partial selection");
            d.Review(false);
            string review=d.Find<TextBlock>("DialogBody").Text;
            Check(review.Contains("ALLOW AGAIN\nHelsinki") && review.Contains("BLOCK\nAmsterdam") &&
                  review.Contains("KEEP BLOCKED\nStockholm"),"Separate new, retained and removed blocks");
            Check(!d.Find<Button>("Power").IsEnabled && d.Find<Grid>("Modal").Visibility==Visibility.Visible,"Review guard");
            d.Find<Button>("Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            d.Review(false,true);
            Check(d.Find<TextBlock>("DialogBody").Text.StartsWith("CS2 is running.") &&
                  d.Find<Button>("Confirm").Content.ToString()=="Apply while running","Running game warning");
            d.Find<Button>("Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(d.Find<Grid>("Modal").Visibility!=Visibility.Visible && d.State.Blocked.Count==4,"Cancel");
            CheckApply(d,true,"cancelled update");
            d.Find<Button>("ResetPick").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!d.Dirty && d.Pick.SetEquals(d.State.Blocked),"Revert");
            Check(d.SiteStatus("dhel")=="Blocked" && d.SiteStatus("ams")=="Allowed",
                  "Revert restores active labels");
            CheckApply(d,false,"reverted changes");
            d.Review(true);
            d.Find<Button>("Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(d.State.Exists && !d.Dirty,"Cancel removal");
            CheckSwitch(d,true,true);
            d.ToggleGroup(data.All,true);
            CheckApply(d,false,"active with empty selection");
            CheckSwitch(d,true,true);
            d.ToggleSite("ams");
            CheckApply(d,true,"single selected site");
            d.ToggleGroup(data.All,false);
            CheckApply(d,false,"active with all sites selected");
            CheckSwitch(d,true,true);
            d.ToggleSite("ams");
            CheckApply(d,true,"one site open");
            d.State.Enabled=false; d.Render();
            CheckApply(d,false,"firewall disabled");
            d.State.Enabled=true; d.Failed=true; d.Render();
            CheckApply(d,false,"firewall inspection failed");
            d.Failed=false; d.Render();
            CheckApply(d,true,"firewall available again");
            Check(d.State.Blocked.SetEquals(Dashboard.Preset(data,0)),"Active rules remain unchanged");
            d.Help();
            Check(d.Find<TextBlock>("DialogBody").Text.Contains("DSTO"),"Unavailable sites in help");
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                var data=Catalog.Bundled();
                if (args.Length==2 && args[0]=="--screens") { Screens(data,args[1]); return; }
                if (args.Length==1 && args[0]=="--inspect")
                {
                    var current=Firewall.Inspect(data.All);
                    Console.WriteLine("Read only: CS2 found = {0}, selector rules present = {1}, firewall ready = {2}",
                        Steam.Valid(Steam.Find()),current.Exists,current.Enabled);
                    return;
                }
                CatalogTests.Run();
                Console.WriteLine("Catalog: PASS");
                SteamTests.Run();
                Console.WriteLine("Steam: PASS");
                ReleaseTests.Run();
                Console.WriteLine("GitHub release feed (offline): PASS");
                PortableUpdateTests.Run();
                Console.WriteLine("EXE verification, replacement and backup (temporary copies): PASS");
                FirewallTests.Run(data.All);
                Console.WriteLine("Firewall (in-memory policy): PASS");
                UiTests(data);
                Console.WriteLine("WPF selection and confirmation: PASS");
            }
            catch(Exception e) { Console.Error.WriteLine(e); Environment.ExitCode=1; }
        }
    }
}
