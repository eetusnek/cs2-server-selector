using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Selector
{
    internal sealed partial class Dashboard
    {
        // Change only the number of columns during resize, keeping focus and selection.
        sealed class SiteGrid : UniformGrid
        {
            protected override Size MeasureOverride(Size constraint)
            {
                if (!Double.IsInfinity(constraint.Width))
                {
                    int count=Math.Max(1,Math.Min(6,(int)(constraint.Width/276)));
                    if (Columns!=count) Columns=count;
                }
                return base.MeasureOverride(constraint);
            }
        }
        internal readonly Grid Root;
        internal Catalog Data;
        internal HashSet<string> Pick;
        internal bool Only;
        internal string Area = "";
        internal int Mode;
        static readonly string[] Regions = { "Europe", "North America", "South America", "Asia", "Middle East", "Oceania", "Africa", "Other" };
        internal static readonly string[] Baltic = { "dhel", "sto", "sto2", "waw", "hel", "dsto" };
        static readonly string[] West = { "fra", "dfra", "ams", "par", "mad", "lhr", "dlhr" };
        internal static HashSet<string> Preset(Catalog data, int index)
        {
            return new HashSet<string>(data.All.Where(p => index == 0 ? Baltic.Contains(p.Id)
                : index == 1 ? !West.Contains(p.Id) : index == 2 && p.Region != "Europe").Select(p => p.Id));
        }
        string AreaLabel(string s) { return s == "" ? "All regions" : s; }
        internal T Find<T>(string name) where T : FrameworkElement { return (T)Root.FindName(name); }
        Button Btn(string name) { return Find<Button>(name); }
        TextBlock Text(string name) { return Find<TextBlock>(name); }
        static readonly Dictionary<int, SolidColorBrush> Palette = new Dictionary<int, SolidColorBrush>();
        static SolidColorBrush Ink(int value)
        {
            if (!Palette.ContainsKey(value))
            {
                byte c = (byte)value;
                var brush = new SolidColorBrush(Color.FromRgb(c,c,c));
                brush.Freeze();
                Palette.Add(value, brush);
            }
            return Palette[value];
        }

        static TextBlock Label(string s, int size, int color, bool bold, bool mono)
        {
            var label = new TextBlock { Text=s, FontSize=size, Foreground=Ink(color),
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis };
            if (mono) label.FontFamily = new FontFamily("Consolas");
            return label;
        }

        static Path Icon(string d, int color, double weight)
        {
            return new Path { Data=Geometry.Parse(d), Stroke=Ink(color), StrokeThickness=weight,
                StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round,
                StrokeEndLineCap=PenLineCap.Round, VerticalAlignment=VerticalAlignment.Center };
        }

        internal Dashboard(Catalog data)
        {
            Data = data;
            Pick = Preset(data, 0);
            using (var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("View.xaml"))
                Root = (Grid)XamlReader.Load(stream);
            using (var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("mascot.png"))
            {
                var png = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var art=new ImageBrush(png);
                art.Freeze();
                Find<Rectangle>("HeaderMascot").OpacityMask=art;
            }
        }

        internal void DrawProfiles()
        {
            var stack = Find<StackPanel>("Profiles");
            stack.Children.Clear();
            string[] names = { "Skip Baltic", "Western Europe", "Europe only", "Custom" };
            string[] details = { "Helsinki, Stockholm, Warsaw",
                "Keep five western cities", "Block non-European routes",
                "Choose individual sites" };
            string[] icons = { "M1,3 H14 L10,0 M14,3 L11,6 M1,14 H14 L11,11 M14,14 L10,17 M1,19 L17,0",
                "M1,9 H19 M8,2 L1,9 8,16", "M1,10 A9,9 0 1 1 19,10 A9,9 0 1 1 1,10 M1,10 H19 M10,1 Q1,10 10,19 Q19,10 10,1",
                "M1,5 H6 M10,5 H19 M6,3 H10 V7 H6 Z M1,15 H12 M16,15 H19 M12,13 H16 V17 H12 Z" };
            for (int i=0; i<4; i++)
            {
                int index = i;
                bool selected = Mode==i;
                var b = new Button { Height=60, Padding=new Thickness(13,0,9,0), Margin=new Thickness(0,0,0,6),
                    BorderBrush=Ink(selected?102:20), BorderThickness=new Thickness(1),
                    Background=Ink(selected?45:20), HorizontalContentAlignment=HorizontalAlignment.Stretch };
                var row = new Grid();
                var icon = Icon(icons[i], selected?255:181,1.5);
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(icon);
                var labels = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(34,0,12,0) };
                labels.Children.Add(Label(names[i],15,selected?255:224,true,false));
                labels.Children.Add(Label(details[i],12,selected?206:170,false,false));
                row.Children.Add(labels);
                if (selected) row.Children.Add(new Ellipse { Width=6, Height=6, Fill=Brushes.White, HorizontalAlignment=HorizontalAlignment.Right });
                b.Content=row;
                System.Windows.Automation.AutomationProperties.SetName(b,names[i]+" "+details[i]);
                b.Click += delegate { Choose(index); };
                stack.Children.Add(b);
            }
        }

        internal void DrawList()
        {
            var stack = Find<StackPanel>("List");
            string q = Find<TextBox>("Search").Text.Trim();
            stack.Children.Clear();
            foreach (string region in Regions)
            {
                if (Area!="" && Area!=region) continue;
                var sites = Data.All.Where(p => p.Region==region && (!Only || Pick.Contains(p.Id)) &&
                    (p.Description+" "+p.City+" "+p.Id+" "+p.Detail+" "+p.Region)
                    .IndexOf(q, StringComparison.OrdinalIgnoreCase)>=0)
                    .OrderBy(p=>Baltic.Contains(p.Id)?0:1).ToList();
                if (sites.Count==0) continue;
                var header = new Grid { Margin=new Thickness(0,14,0,10) };
                var title = Label(AreaLabel(region).ToUpperInvariant()+"   /   "+sites.Count.ToString("00"),13,197,true,true);
                title.VerticalAlignment=VerticalAlignment.Center;
                header.Children.Add(title);
                bool all = sites.All(p=>Pick.Contains(p.Id));
                var group = new Button { Content = all ? "Allow group" : "Block group",
                    Padding=new Thickness(6,1,1,1), FontSize=12, Foreground=Ink(200), HorizontalAlignment=HorizontalAlignment.Right };
                group.Click+=delegate { ToggleGroup(sites,all); };
                header.Children.Add(group);
                stack.Children.Add(header);
                var grid = new SiteGrid { Columns=2, Margin=new Thickness(-4,0,-4,0) };
                foreach (var p in sites) grid.Children.Add(Tile(p));
                stack.Children.Add(grid);
            }
            if (stack.Children.Count==0)
            {
                var label=Label("No matching sites",17,210,true,false);
                label.Margin=new Thickness(0,40,0,12); label.HorizontalAlignment=HorizontalAlignment.Center;
                stack.Children.Add(label);
                var reset=new Button { Content="Reset filters", BorderThickness=new Thickness(1), Padding=new Thickness(14,7,14,7),HorizontalAlignment=HorizontalAlignment.Center };
                reset.Click+=delegate { ResetSearch(); };
                stack.Children.Add(reset);
            }
        }

        static readonly Brush Red=new SolidColorBrush(Color.FromRgb(255,123,126));
        static readonly Brush Green=new SolidColorBrush(Color.FromRgb(114,217,163));
        static readonly Brush RedBackground=new SolidColorBrush(Color.FromRgb(65,35,38));
        static readonly Brush GreenBackground=new SolidColorBrush(Color.FromRgb(26,52,40));

        Button Tile(Pop p)
        {
            bool block=Pick.Contains(p.Id);
            bool pending=State.Exists && !Unverified && block!=State.Blocked.Contains(p.Id);
            Brush accent=block ? Red : Green;
            string status=SiteStatus(p.Id);
            var b = new Button { Tag=p.Id, Height=63, Margin=new Thickness(4,0,4,8), BorderThickness=new Thickness(1),
                Background=Ink(pending?40:block?34:26), BorderBrush=pending ? accent : Ink(block?81:50), Padding=new Thickness(12,0,12,0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch };
            var row = new Grid();
            var box = new Border { Width=26, Height=26, CornerRadius=new CornerRadius(6),
                Background=block ? RedBackground : GreenBackground, HorizontalAlignment=HorizontalAlignment.Left };
            box.Child = new Path { Data=Geometry.Parse(block ? "M0,0 L10,10 M0,10 L10,0" : "M0,5 L4,9 12,0"), Stroke=accent, StrokeThickness=2.2,
                StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center };
            row.Children.Add(box);
            var left=new StackPanel {Margin=new Thickness(36,0,82,0), VerticalAlignment=VerticalAlignment.Center};
            left.Children.Add(Label(p.City,16,242,true,false));
            left.Children.Add(Label(p.Detail,12,179,false,false));
            row.Children.Add(left);
            var right=new StackPanel { HorizontalAlignment=HorizontalAlignment.Right, VerticalAlignment=VerticalAlignment.Center };
            var state=Label(status,13,244,true,false);
            state.Foreground=accent;
            state.HorizontalAlignment=HorizontalAlignment.Right;
            right.Children.Add(state);
            var count=Label(p.Id.ToUpperInvariant()+" · "+p.Relays.Count+" IP",12,170,false,true);
            count.Margin=new Thickness(0,3,0,0); count.HorizontalAlignment=HorizontalAlignment.Right;
            right.Children.Add(count);
            row.Children.Add(right);
            b.Content=row;
            string detail=pending ? (block ? "Currently allowed. Will block when applied." : "Currently blocked. Will allow when applied.") : status;
            b.ToolTip=p.Description+"\n"+detail+"\n"+String.Join("\n",p.Relays.Select(r=>r.Ip+"   UDP "+r.Low+"–"+r.High));
            System.Windows.Automation.AutomationProperties.SetName(b,p.Description+" "+p.Id+", "+detail);
            b.Click+=delegate { ToggleSite(p.Id); };
            return b;
        }
    }
}
