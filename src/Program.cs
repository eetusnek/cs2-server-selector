using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

[assembly: AssemblyTitle("CS2 Server Selector")]
[assembly: AssemblyProduct("CS2 Server Selector")]
[assembly: AssemblyDescription("Steam relay selection for Counter-Strike 2")]
[assembly: AssemblyVersion("1.1.2.0")]
[assembly: AssemblyFileVersion("1.1.2.0")]
[assembly: AssemblyInformationalVersion(Selector.Releases.Current)]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Selector
{
    internal static class Program
    {
        [STAThread]
        internal static void Main()
        {
            CultureInfo.DefaultThreadCurrentUICulture=CultureInfo.GetCultureInfo("en-US");
            using (var mutex=new Mutex(false,@"Local\CS2ServerSelector.UI.v1"))
            {
                try
                {
                    bool entered;
                    try { entered=mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { entered=true; }
                    if (!entered)
                    {
                        MessageBox.Show("The selector is already open.", "CS2 Server Selector");
                        return;
                    }
                    var app=new Application();
                    var dashboard=new Dashboard(Catalog.Bundled());
                    RuleState initial;
                    try { initial=Firewall.Inspect(dashboard.Data.All); }
                    catch (Exception) { dashboard.Failed=true; initial=new RuleState(); }
                    string path=Steam.Valid(initial.Path) ? initial.Path : Steam.Find();
                    var area=SystemParameters.WorkArea;
                    var host=new Window { Title="CS2 Server Selector",
                        Width=Math.Min(1024,area.Width-12), Height=Math.Min(728,area.Height-12),
                        MinWidth=Math.Min(800,area.Width-12), MinHeight=Math.Min(590,area.Height-12),
                        WindowStartupLocation=WindowStartupLocation.CenterScreen,
                        Background=Brushes.Black, ResizeMode=ResizeMode.CanResize };
                    // Let Windows handle dragging, snapping, border resizing and double-click.
                    var chrome=new WindowChrome {
                        CaptionHeight=58, ResizeBorderThickness=new Thickness(6),
                        CornerRadius=new CornerRadius(0), GlassFrameThickness=new Thickness(0),
                        UseAeroCaptionButtons=false
                    };
                    WindowChrome.SetWindowChrome(host,chrome);
                    WindowChrome.SetIsHitTestVisibleInChrome(dashboard.Find<StackPanel>("WindowTools"),true);
                    var frame=new Border { Child=dashboard.Root };
                    host.Content=frame;
                    frame.SizeChanged+=delegate {
                        // On small displays with high scaling, keep the dialog and controls reachable.
                        double scale=Math.Min(1,Math.Min(frame.ActualWidth/800,frame.ActualHeight/590));
                        if (scale<=0 || Math.Abs(scale-dashboard.Root.LayoutTransform.Value.M11)<0.001) return;
                        dashboard.Root.LayoutTransform=scale==1 ? Transform.Identity : new ScaleTransform(scale,scale);
                        chrome.CaptionHeight=64*scale-6;
                    };
                    host.StateChanged+=delegate {
                        // Keep the content clear of the maximized window's non-client frame.
                        frame.Padding=host.WindowState==WindowState.Maximized
                            ? new Thickness(SystemParameters.WindowNonClientFrameThickness.Left)
                            : new Thickness(0);
                    };
                    dashboard.Initialize(host,initial,path);
                    EventHandler firstFrame = null;
                    firstFrame = delegate {
                        host.ContentRendered -= firstFrame;
                        dashboard.CheckForUpdate(host);
                    };
                    host.ContentRendered += firstFrame;
                    host.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { e.Cancel=dashboard.Busy; };
                    app.Run(host);
                }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message,"CS2 Server Selector",MessageBoxButton.OK,MessageBoxImage.Error);
                }
            }
        }
    }
}
