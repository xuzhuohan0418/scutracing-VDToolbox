using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Text.Json;
namespace VD;

public class ParameterField : TextBox
{
}
// 取样所在位置的背景渐变，沿面板边缘略微放大。所有内容绘制在材质层上方。
public class GlassPanel : Border
{
    protected override void OnRender(DrawingContext dc)
    {
        if (Background is { Opacity: < 1 } && Window.GetWindow(this)?.Content is Panel shell && shell.Background is LinearGradientBrush backdrop && shell.IsAncestorOf(this))
        {
            var offset = TranslatePoint(new Point(), shell);
            var lens = backdrop.Clone();
            lens.MappingMode = BrushMappingMode.Absolute;
            Point Sample(Point p) => new((p.X * shell.ActualWidth - offset.X) * 1.045 - ActualWidth * .0225, (p.Y * shell.ActualHeight - offset.Y) * 1.045 - ActualHeight * .0225);
            lens.StartPoint = Sample(lens.StartPoint);
            lens.EndPoint = Sample(lens.EndPoint);
            dc.DrawRoundedRectangle(lens, null, new Rect(RenderSize), CornerRadius.TopLeft, CornerRadius.TopLeft);
        }
        base.OnRender(dc);
    }
}
public class GlassToolbar : GlassPanel
{
}
public class InspectorPanel : StackPanel
{
}
public sealed class DesignStatus : TextBlock
{
    public DesignStatus(string title, string state, Brush color)
    {
        Text = title + "    ·    " + state;
        Foreground = color;
        FontSize = 13;
        TextWrapping = TextWrapping.Wrap;
        Margin = new(0, 2, 0, 9);
    }
}
public class SegmentedControl : Grid
{
}
public static class MotionService
{
    public static bool Reduce;
    public static void Fade(UIElement t)
    {
        if (!Reduce)
            t.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.6, 1, TimeSpan.FromMilliseconds(170)));
    }
    public static void Slide(UIElement t, double x, double y)
    {
        if (Reduce || x == 0 && y == 0)
            return;
        var tr = new TranslateTransform();
        t.RenderTransform = tr;
        tr.BeginAnimation(x == 0 ? TranslateTransform.YProperty : TranslateTransform.XProperty, new DoubleAnimation(x + y, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
}
public static class FormulaView
{
    public static TextBlock Text(string s, Brush b) => new() { Text = s, Foreground = b, FontSize = 13, FontFamily = new("Cambria Math, Microsoft YaHei UI"), TextWrapping = TextWrapping.Wrap };
}
public record Preferences(string Mode = "跟随系统", double Opacity = .57, bool Contrast = false, bool Reduced = false);
public partial class Studio
{
    readonly DockPanel shell = new();
    readonly GlassPanel rail = new(); readonly GlassPanel inspector = new();
    readonly InspectorPanel checks = new();
    bool compact, hideInspector, contrast; int previous;
    double glass = .57; string appearance = "跟随系统";
    static readonly string pref = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VD Studio", "appearance.json");
    static readonly (string Name, int[] Pages)[] Workspaces =
    [
        ("项目总览", [0, 10, 12]),
        ("整车模型", [1, 13, 11]),
        ("悬架设计", [3, 2, 4, 5]),
        ("动力学试验", [7, 6, 14, 15, 8]),
        ("赛项评价", [17]),
        ("实测验证", [9])
    ];
    static int WorkspaceFor(int view) => Array.FindIndex(Workspaces, group => group.Pages.Contains(view));
    static readonly string[] paths = [
    "M2 3H9V10H2Z M13 3H22V7H13Z M2 14H9V21H2Z M13 11H22V21H13Z",
 "M2 17V12L6 5H18L22 12V17H2 M3 12H21 M6 17V20 M18 17V20 M6 14H8 M16 14H18",
 "M2 6L12 1 22 6 12 12Z M2 6V17L12 23 22 17V6 M12 12V23",
 "M5 2H19L4 7 20 11 4 15 19 20H5",
 "M3 18H21 M5 18V13 M10 18V6 M15 18V10 M20 18V3",
 "M2 8V16H22V8 M2 12H22 M6 5V19 M18 5V19",
 "M1 13H5 Q8 -8 12 12 T19 12 H23",
 "M2 12H6L10 3 14 21 18 12H22",
 "M3 6H10 M15 6H21 M3 17H6 M11 17H21 M10 6A2.5 2.5 0 1 0 15 6A2.5 2.5 0 1 0 10 6 M6 17A2.5 2.5 0 1 0 11 17A2.5 2.5 0 1 0 6 17",
 "M3 12V16 M7 7V18 M11 3V21 M15 9V15 M19 6V18 M23 10V14",
 "M3 3H10V21H3Z M14 3H21V21H14Z",
 "M2 7L12 2 22 7 12 12Z M2 12L12 17 22 12 M2 17L12 22 22 17",
 "M5 2H14L20 8V22H5Z M14 2V8H20 M9 12H16 M9 16H14",
 "M2 12A10 10 0 1 0 22 12A10 10 0 1 0 2 12 M7 12A5 5 0 1 0 17 12A5 5 0 1 0 7 12",
 "M21 12A9 9 0 1 1 17 4 M21 3V9H15 M8 12H16",
 "M2 19H22 M3 17L9 10 13 14 21 4 M14 4H21V10",
 "M2 3H22V21H2Z M9 3V21 M5 7H6 M5 11H6",
 "M2 3H22V21H2Z M15 3V21",
 "M4 9H14Q21 9 20 18 M4 9L10 3 M4 9L10 15",
 "M20 9H10Q3 9 4 18 M20 9L14 3 M20 9L14 15",
 "M12 15V2 M7 7L12 2 17 7 M4 10V21H20V10",
 "M2 12A10 10 0 1 0 22 12A10 10 0 1 0 2 12 M12 2V22 Q-2 12 12 2"];
    FrameworkElement IconView(int id, string color = "blue", double size = 17) => new System.Windows.Shapes.Path { Data = Geometry.Parse(paths[id]), Stroke = B(color), Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 1.65, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center };
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    void Backdrop()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;
        int backdrop = contrast || glass >= .99 ? 1 : 2, dark = night ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, 4);
        DwmSetWindowAttribute(handle, 38, ref backdrop, 4);
    }
    static bool DarkWindows() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
    void BuildShell()
    {
        try
        {
            if (File.Exists(pref))
            {
                var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(pref))!;
                appearance = p.Mode;
                glass = Clamp(p.Opacity, .25, 1);
                contrast = p.Contrast;
                MotionService.Reduce = p.Reduced;
            }
        }
        catch (IOException) { }
        catch (JsonException) { }
        night = appearance == "深色" || appearance == "跟随系统" && DarkWindows();
        Activated += (_, _) => { if (appearance == "跟随系统" && night != DarkWindows()) { night = !night; Theme(); ShowPage(page, true); } };
        SourceInitialized += (_, _) => Backdrop();
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 49, ResizeBorderThickness = new(6), GlassFrameThickness = new(0), CornerRadius = new(14), UseAeroCaptionButtons = false });
        Content = shell;
        void Dock(UIElement t, Dock d)
        {
            DockPanel.SetDock(t, d);
            shell.Children.Add(t);
        }
        rail.Child = new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(11, 12, 9, 10) };
        rail.BorderThickness = new(0, 0, 1, 0);
        Dock(rail, System.Windows.Controls.Dock.Left);
        top.Margin = new(16, 10, 10, 6);
        Dock(top, System.Windows.Controls.Dock.Top);
        status.Margin = new(22, 6, 20, 9);
        status.FontSize = 12;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        Dock(status, System.Windows.Controls.Dock.Bottom);
        Dock(progress, System.Windows.Controls.Dock.Bottom);
        progress.Visibility = Visibility.Collapsed;
        inspector.Width = 228;
        inspector.Padding = new(15, 15, 12, 10);
        inspector.Margin = new(0, 8, 14, 8);
        inspector.CornerRadius = new(18);
        inspector.BorderThickness = new(1);
        inspector.Child = new ScrollViewer { Content = checks, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Dock(inspector, System.Windows.Controls.Dock.Right);
        scroll.Content = main;
        main.Margin = new(22, 10, 18, 16);
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        main.MinWidth = 692;
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        shell.Children.Add(scroll);
        SizeChanged += (_, _) => { ResizePanels(); rail.InvalidateVisual(); inspector.InvalidateVisual(); };
    }
    void ResizePanels()
    {
        double width = ActualWidth > 0 ? ActualWidth : Width;
        rail.Width = compact ? 64 : 191;
        bool narrow = width - rail.Width < 760;
        main.Width = narrow ? 702 : double.NaN;
        scroll.HorizontalScrollBarVisibility = narrow ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        inspector.Visibility = hideInspector || page is 0 or 16 || width < 1190 ? Visibility.Collapsed : Visibility.Visible;
    }
    void ApplyGlass()
    {
        Backdrop();
        Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
        var bg = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.9, .65) };
        bg.GradientStops.Add(new(C(night ? "#244268" : "#B4D5FF"), 0));
        bg.GradientStops.Add(new(C(night ? "#34283F" : "#E4DDF6"), .17));
        bg.GradientStops.Add(new(C(night ? "#1B2632" : "#E5EEFB"), .31));
        bg.GradientStops.Add(new(((SolidColorBrush)B("bg")).Color, .59));
        bg.GradientStops.Add(new(C(night ? "#1B3942" : "#CAECEA"), 1));
        shell.Background = contrast || glass >= .99 ? B("bg") : bg;
        var g = new LinearGradientBrush(C(night ? "#343942" : "#FFFFFF"), C(night ? "#1C1E22" : "#E6F0FE"), 78) { Opacity = contrast ? 1 : glass };
        rail.Background = g;
        inspector.Background = g;
        var rim = new LinearGradientBrush(C(night ? "#7797ACC5" : "#EFFFFFFF"), C(night ? "#442D2E3D" : "#9092A9C7"), 65);
        Application.Current.Resources["glassRim"] = rim;
        rail.BorderBrush = inspector.BorderBrush = contrast ? B("line") : rim;
        Application.Current.Resources["menuGlass"] = new SolidColorBrush(C(night ? "#2A2D35" : "#FFFFFF")) { Opacity = contrast ? 1 : .80 + .20 * glass };
    }
    void Appearance()
    {
        var p = Card(main, "显示与辅助功能", "外观设置保存在本机，不会改变项目数据。");
        void Apply()
        {
            night = appearance == "深色" || appearance == "跟随系统" && DarkWindows();
            if (!verifying)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(pref)!);
                File.WriteAllText(pref, JsonSerializer.Serialize(new Preferences(appearance, glass, contrast, MotionService.Reduce)));
            }
            Theme();
            ShowPage(16, true);
        }
        Segments(p, ["跟随系统", "浅色", "深色"], Array.IndexOf(new[] { "跟随系统", "浅色", "深色" }, appearance), i => { appearance = new[] { "跟随系统", "浅色", "深色" }[i]; Apply(); });
        Hint(p, "玻璃着色浓度    ·    拉到最右关闭透明效果");
        var slider = Put(p, new Slider { Minimum = .25, Maximum = 1, Value = glass, Margin = new(0, 4, 0, 16) });
        slider.ValueChanged += (_, _) => { glass = slider.Value; ApplyGlass(); };
        slider.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(Apply);
        slider.KeyUp += (_, _) => Apply();
        var r = Row(p);
        Btn(r, "增强对比度   " + (contrast ? "开" : "关"), () => { contrast = !contrast; Apply(); }, contrast);
        Btn(r, "减少动态效果   " + (MotionService.Reduce ? "开" : "关"), () => { MotionService.Reduce = !MotionService.Reduce; Apply(); }, MotionService.Reduce);
        Hint(p, "VD Studio    0.9.3    •    Windows x64    /    本地离线");
    }
    void Header()
    {
        nav.Children.Clear();
        top.Children.Clear();
        ResizePanels();
        var brand = Row(nav);
        brand.Margin = new(5, 1, 0, 11);
        Put(brand, new Image { Source = new BitmapImage(new Uri("pack://application:,,,/studio.ico")), Width = 30, Height = 30 });
        if (!compact)
            Put(brand, Txt("  VD Studio", 18, "ink", true));
        void Entry(int index)
        {
            var (name, pages) = Workspaces[index];
            int j = pages[0];
            bool active = WorkspaceFor(page) == index;
            var btn = Btn(nav, "", () => ShowPage(j));
            btn.ToolTip = name;
            btn.Background = active ? B("active") : Brushes.Transparent;
            btn.Margin = new(0, 0, 2, 2);
            btn.Padding = new(10, 7, 6, 7);
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            btn.Content = pair;
            Put(pair, IconView(j == 16 ? 21 : j == 17 ? 14 : j));
            if (!compact)
                Put(pair, Txt("   " + name, 14, active ? "blue" : "ink", active));
            if (active && WorkspaceFor(previous) != index)
                MotionService.Slide(btn, 0, Math.Sign(WorkspaceFor(previous) - index) * 15);
            WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        }
        for (int index = 0; index < Workspaces.Length; index++)
            Entry(index);
        var cap = Row(top);
        DockPanel.SetDock(cap, Dock.Right);
        void Win(string s, Action act)
        {
            var bt = Btn(cap, s, act);
            bt.Background = Brushes.Transparent;
            bt.FontSize = 15;
            bt.Margin = new(0, 0, 0, 0);
            bt.Padding = new(10, 7, 10, 7);
            WindowChrome.SetIsHitTestVisibleInChrome(bt, true);
        }
        Win("─", () => WindowState = WindowState.Minimized);
        Win(WindowState == WindowState.Maximized ? "❐" : "□", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Win("×", Close);
        var logo = Put(top, new Border { Background = new SolidColorBrush(Color.FromRgb(16, 36, 63)), Padding = new(13, 7, 13, 7), CornerRadius = new(14), Margin = new(2, 0, 8, 4), VerticalAlignment = VerticalAlignment.Center, Child = new Image { Width = 126, Source = new BitmapImage(new Uri("pack://application:,,,/Formax.png")) } });
        DockPanel.SetDock(logo, Dock.Right);
        var right = Row(top);
        DockPanel.SetDock(right, Dock.Right);
        var left = Row(top);
        WrapPanel Group(Panel p)
        {
            var bar = new WrapPanel();
            var border = Put(p, new GlassToolbar { Background = (Brush)FindResource("menuGlass"), Child = bar, CornerRadius = new(21), Padding = new(4, 3, 4, 3), BorderThickness = new(1), BorderBrush = B("glassRim"), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 1, Opacity = .11 }, Margin = new(0, 0, 7, 3) });
            WindowChrome.SetIsHitTestVisibleInChrome(border, true);
            return bar;
        }
        Button Tool(Panel p, string tip, Action go, int id = -1)
        {
            var bt = Btn(p, tip, go);
            bt.Background = Brushes.Transparent;
            bt.Margin = new(0);
            bt.Padding = new(9, 6, 9, 6);
            bt.ToolTip = tip;
            bt.Height = 31;
            if (id >= 0)
                bt.Content = IconView(id, "ink", 16);
            return bt;
        }
        var a = Group(left);
        Tool(a, "切换导航", () => { compact = !compact; Header(); }, 16);
        var menu = Tool(a, project.Name.Length > 12 ? project.Name[..12] + "… ⌄" : project.Name + "  ⌄", () => { });
        menu.MaxWidth = 178;
        menu.FontWeight = FontWeights.SemiBold;
        menu.Click += (_, _) =>
        {
            var popup = new System.Windows.Controls.Primitives.Popup { PlacementTarget = menu, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            var panel = new StackPanel();
            popup.Child = new GlassPanel { Child = panel, Background = (Brush)FindResource("menuGlass"), BorderBrush = B("line"), BorderThickness = new(1), Padding = new(8), CornerRadius = new(16) };
            void Add(string title, Action go)
            {
                var button = Btn(panel, title, () => { popup.IsOpen = false; go(); });
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            Add("新建项目", () => { if (Leave()) Reset(new(), null); });
            Add("打开项目    Ctrl+O", Open);
            Add("另存为…", () => Save(true));
            Add("复制当前方案", Duplicate);
            Add("方案对比", () => ShowPage(10));
            Add("外观设置", () => ShowPage(16));
            var search = Put(panel, new TextBox { MinWidth = 200, Height = 32, Margin = new(0, 6, 0, 4), ToolTip = "输入原页面名称" });
            var matches = Put(panel, new StackPanel());
            System.Windows.Automation.AutomationProperties.SetName(search, "搜索页面");
            search.TextChanged += (_, _) =>
            {
                matches.Children.Clear();
                if (string.IsNullOrWhiteSpace(search.Text))
                    return;
                foreach (int index in Enumerable.Range(0, titles.Length).Where(i => titles[i].Contains(search.Text.Trim())).Take(6))
                {
                    var open = Btn(matches, titles[index], () => { popup.IsOpen = false; ShowPage(index); });
                    open.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
            };
            popup.IsOpen = true;
        };
        var combo = Combo(a, project.Cases.Select((x, i) => $"{i + 1}  {x.Name}"), $"{project.Active + 1}  {D.Name}", s => { project.Active = int.Parse(s.Split(' ')[0]) - 1; ShowPage(page); }, 134);
        combo.Height = 31;
        combo.Margin = new(0);
        void Adapt()
        {
            double room = (ActualWidth > 0 ? ActualWidth : Width) - rail.Width;
            logo.Visibility = room < 840 ? Visibility.Collapsed : Visibility.Visible;
            if (room >= 840)
                room -= 162;
            combo.Width = room < 670 ? 99 : 134;
            menu.MaxWidth = Clamp(room - 520, 76, 178);
        }
        Adapt();
        left.SizeChanged += (_, _) => Adapt();
        var h = Group(right);
        Tool(h, "撤销", () => History(true), 18);
        Tool(h, "重做", () => History(false), 19);
        var r = Group(right);
        Tool(r, "对比", () => ShowPage(10));
        Tool(r, "保存", () => Save()).Foreground = B("blue");
        Tool(r, "导出", () => ShowPage(12), 20);
        Tool(r, "参数检查器", () => { hideInspector = !hideInspector; ResizePanels(); if (inspector.Visibility != Visibility.Visible && !hideInspector) Say("检查器需要至少 1190 DIP 的窗口宽度"); }, 17);
    }
    double segmentOffset;
    void Segments(Panel p, string[] options, int selected, Action<int> change)
    {
        var g = new SegmentedControl { HorizontalAlignment = HorizontalAlignment.Left };
        Put(p, new Border { Child = g, HorizontalAlignment = HorizontalAlignment.Left, Background = B("chip"), Padding = new(3), CornerRadius = new(13), Margin = new(0, 0, 0, 12) });
        var indicator = Put(g, new Border { Background = B("card"), CornerRadius = new(10), IsHitTestVisible = false });
        Grid.SetColumn(indicator, Max(0, selected));
        MotionService.Slide(indicator, segmentOffset, 0);
        segmentOffset = 0;
        for (int j = 0; j < options.Length; j++)
        {
            int k = j;
            g.ColumnDefinitions.Add(new()
            {
                Width = GridLength.Auto
            });
            var b = Btn(g, options[k], () =>
            {
                segmentOffset = g.ColumnDefinitions[Max(0, selected)].Offset - g.ColumnDefinitions[k].Offset;
                try
                {
                    change(k);
                }
                finally { segmentOffset = 0; }
            });
            Grid.SetColumn(b, k);
            b.Padding = new(18, 6, 18, 6);
            b.Margin = new(0);
            b.Background = Brushes.Transparent;
            b.Foreground = k == selected ? B("blue") : B("muted");
            if (k == selected)
                b.FontWeight = FontWeights.SemiBold;
        }
    }
    void AxisPicker(Panel p)
    {
        corner &= 2;
        Segments(p, ["前悬架", "后悬架"], corner / 2, i => { corner = i * 2; ShowPage(page, true); });
    }
    void Inspect()
    {
        checks.Children.Clear();
        Teach();
        Put(checks, Txt("设计检查", 16, "ink", true)).Margin = new(0, 1, 0, 14);
        void Value(string key, string value, string col = "ink")
        {
            Put(checks, Txt(key, 12, "muted"));
            Put(checks, Txt(value, 16, col, true)).Margin = new(0, 2, 0, 12);
        }
        try
        {
            int i = corner;
            var w = Corners.Select(c => D.N(c + "w")).ToArray();
            Value("前轴静载占比", F(100 * (w[0] + w[1]) / w.Sum()) + " %");
            Value(CN[i] + "簧上质量", F(Mass(D, i)) + " kg");
            var v = Spring(D, i);
            foreach (int j in new[] { 5, 2, 11, 15, 17 })
                Value(v[j].Label, F(v[j].Value) + " " + v[j].Unit, (j == 15 && v[j].Value < 0 || j == 17 && v[j].Value < D.N("minclear")) ? "bad" : "ink");
            if (w.Any(z => !double.IsFinite(z)))
                Btn(checks, "补齐轴荷  ›", () => ShowPage(1));
            if (!double.IsFinite(v[2].Value))
                Btn(checks, "录入弹簧参数  ›", () => ShowPage(3));
            if (!double.IsFinite(v[11].Value))
                Btn(checks, "匹配减振器  ›", () => ShowPage(4));
            Put(checks, new Border { Height = 1, Background = B("line"), Margin = new(0, 9, 0, 12) });
            foreach (var k in D.Results.TakeLast(4))
            {
                bool valid = D.Current(k.Key, k.Value);
                Put(checks, new DesignStatus(k.Key, valid ? "当前" : "待复算", B(valid ? "ok" : "warn")));
            }
        }
        catch (ArgumentException e) { Hint(checks, e.Message, "warn"); }
    }
    (StackPanel input, StackPanel output) Split()
    {
        var grid = Put(main, new Grid());
        grid.ColumnDefinitions.Add(new()
        {
            Width = new(331),
            MinWidth = 308,
            MaxWidth = 470
        });
        grid.ColumnDefinitions.Add(new()
        {
            Width = new(13)
        });
        grid.ColumnDefinitions.Add(new()
        {
            MinWidth = 340
        });
        grid.SizeChanged += (_, _) => grid.ColumnDefinitions[0].MaxWidth = Clamp(grid.ActualWidth - 353, 308, 470);
        var left = Put(grid, new StackPanel());
        var splitter = Put(grid, new GridSplitter { Background = B("line"), HorizontalAlignment = HorizontalAlignment.Center, Width = 3, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Margin = new(0, 10, 0, 10) });
        Grid.SetColumn(splitter, 1);
        var right = Put(grid, new StackPanel());
        Grid.SetColumn(right, 2);
        return (left, right);
    }
    void Formula(Panel p, string formula, string detail = "")
    {
        var lines = new StackPanel();
        Put(p, new Border { Child = lines, Background = B("field"), Padding = new(11, 9, 11, 8), CornerRadius = new(10), Margin = new(0, 0, 0, 9) });
        Put(lines, FormulaView.Text(formula, B("blue"))).FontSize = 16;
        if (detail != "")
            Put(lines, Txt(detail, 12, "muted")).Margin = new(0, 3, 0, 0);
    }
}
