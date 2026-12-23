using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Selector
{
    internal sealed partial class Dashboard
    {
        bool lookingUp, checkedOnce;
        ReleaseItem available, previous;
        string pendingVersion;
        string checkTime;
        List<ReleaseItem> versions;

        void BindUpdates()
        {
            Btn("NewRelease").Click+=delegate { ShowVersions(); };
            Btn("CheckAgain").Click+=delegate { CheckForUpdate(); };
            Btn("InstallRelease").Click+=delegate { ConfirmVersion(available, false); };
            Btn("RestoreRelease").Click+=delegate { ConfirmVersion(previous, true); };
            Btn("Versions").Click+=delegate { OpenReleasePage(); };
            PaintVersions();
        }

        // Runs after the first frame and on demand. A completed check only updates
        // controls. It must not open or close a pending firewall confirmation.
        internal async void CheckForUpdate()
        {
            if (lookingUp || pendingVersion!=null) return;
            lookingUp=true;
            PaintVersions();
            List<ReleaseItem> result=null;
            try { result=await Releases.Lookup(); }
            catch (Exception) { }
            if (window!=null && !window.IsVisible) return;
            SetVersions(result, DateTime.Now.ToString("HH:mm"));
        }

        internal void SetVersions(List<ReleaseItem> items,string time)
        {
            checkedOnce=true;
            lookingUp=false;
            versions=items;
            checkTime=time;
            available=Releases.Newer(items);
            previous=Releases.Previous(items);
            PaintVersions();
        }

        void PaintVersions()
        {
            bool installed=pendingVersion!=null;
            bool notify=!installed && available!=null;
            var button=Btn("NewRelease");
            button.Background=Ink(notify?245:27);
            Text("NewReleaseText").Foreground=Ink(notify?16:244);
            Text("NewReleaseText").Text=installed ? "Reopen app" : notify ?
                available.Tag+(available.Tag.Length<=6 ? " available" : "") : "App updates";
            button.ToolTip=notify ? "App updates • "+available.Tag+" available" : "App updates and previous versions";
            AutomationProperties.SetName(button,button.ToolTip.ToString());
            Find<Border>("UpdateBadge").Visibility=notify?Visibility.Visible:Visibility.Collapsed;
            Find<System.Windows.Shapes.Path>("DownloadIcon").Visibility=notify?Visibility.Collapsed:Visibility.Visible;
            Text("Installed").Text="Running "+Releases.Current;
            Text("Checked").Text=lookingUp ? "Contacting GitHub…" : !checkedOnce ? "GitHub releases" :
                (versions==null ? "Last attempt at " : "Last checked at ")+checkTime;
            Btn("CheckAgain").IsEnabled=!lookingUp && !installed;
            Btn("CheckAgain").Content=lookingUp ? "Checking…" : "Check now";
            Btn("InstallRelease").Visibility=notify && !lookingUp ? Visibility.Visible : Visibility.Collapsed;
            Btn("InstallRelease").Content=notify ? "Update to "+available.Tag : "";
            Find<Grid>("EarlierRow").Visibility=previous!=null && !lookingUp && !installed ? Visibility.Visible : Visibility.Collapsed;
            Btn("RestoreRelease").Content=previous==null ? "" : "Restore "+previous.Tag;
            string title, detail;
            if (installed)
            {
                title=pendingVersion+" is ready";
                detail="Close this window and open the same EXE again.";
            }
            else if (lookingUp || !checkedOnce)
            {
                title=lookingUp ? "Checking for updates…" : "Ready to check";
                detail="Looking for stable Windows releases on GitHub.";
            }
            else if (versions==null)
            {
                title="Could not check for updates";
                detail="Check your connection or try again later. You can keep using the app.";
            }
            else if (notify)
            {
                title="Update available";
                detail=available.Tag+"  /  Windows x64";
            }
            else if (versions.Any(x=>x.Tag==Releases.Current))
            {
                title="You’re up to date";
                detail=Releases.Current+" is the latest stable version.";
            }
            else
            {
                title="No newer version found";
                detail="No newer stable Windows download could be verified.";
            }
            Text("ReleaseHeadline").Text=title;
            Text("ReleaseDetail").Text=detail;
        }

        void ShowVersions()
        {
            if (Busy || Find<Grid>("Modal").Visibility==Visibility.Visible) return;
            Notice("App updates","");
            Find<ScrollViewer>("DialogScroll").Visibility=Visibility.Collapsed;
            Find<StackPanel>("UpdatePanel").Visibility=Visibility.Visible;
            Btn("Versions").Visibility=Visibility.Visible;
            if (!checkedOnce && !lookingUp) CheckForUpdate();
        }

        void ConfirmVersion(ReleaseItem item, bool restore)
        {
            if (item==null || pendingVersion!=null || lookingUp || Busy) return;
            var title=restore ? "Restore "+item.Tag+"?" : "Update to "+item.Tag+"?";
            var body="Download "+item.Tag+" from GitHub and replace this portable EXE after checking its SHA-256 checksum. "+
                "The EXE is unsigned. A backup of "+Releases.Current+" stays in the same folder."+
                (restore ? "\n\nOlder releases can lack fixes and features, including in-app updates." : "")+
                "\n\nYour firewall rules stay unchanged. Reopen the app to run "+item.Tag+".";
            Modal(title,body,restore ? "Restore version" : "Update app",()=>ApplyVersion(item));
        }

        async void ApplyVersion(ReleaseItem item)
        {
            if (Busy || pendingVersion!=null) return;
            WaitFor("Downloading and verifying "+item.Tag);
            try
            {
                await Task.Run(()=>PortableUpdate.Install(item));
                pendingVersion=item.Tag;
            }
            catch (Exception)
            {
                Finished();
                Notice("Could not install "+item.Tag,
                    "Check your connection and use a writable local folder. If the EXE is missing, the original is saved next to it as a .bak file. You can also download the EXE from GitHub.");
                Btn("Versions").Visibility=Visibility.Visible;
                return;
            }
            Finished();
            PaintVersions();
            Notice(item.Tag+" is ready","Close the selector and reopen the same EXE. Your CS2 filter stays in place. The previous EXE is saved beside it as a .bak file.");
            Btn("Confirm").Content="Close app";
            accepted=()=>window.Close();
        }

        void OpenReleasePage()
        {
            try { Process.Start(new ProcessStartInfo(Releases.Page) { UseShellExecute=true }); }
            catch (Exception) { Notice("GitHub releases","Open this address in your browser\n\n"+Releases.Page); }
        }
    }
}
