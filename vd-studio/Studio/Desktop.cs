global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.Windows.Threading;
global using Microsoft.Win32;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace VD;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        DispatcherUnhandledException += (_, a) => { a.Handled = true; MessageBox.Show(a.Exception.Message, "VD Studio"); };
        try
        {
            var main = new Studio();
            if (e.Args.Length > 0 && e.Args[0] == "--verify")
            {
                main.Verify(e.Args[1]);
                Shutdown();
                return;
            }
            main.Show();
            main.Restore();
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "VD-Studio-error.log"), ex.ToString()); if (!e.Args.Contains("--verify")) MessageBox.Show(ex.Message); Shutdown(1); }
    }
}
public partial class Studio : Window
{
    Project project = new(); Design D => project.D;
    string? path; int page, corner; bool night, dirty; RunControl? running;
    StackPanel nav = new(), main = new(), side = new(); DockPanel top = new();
    ScrollViewer scroll = new(); TextBlock status = new(); ProgressBar progress = new() { Height = 3, Maximum = 1 };
    Action? recalc; DispatcherTimer? animation;
    readonly List<(Design d, Dictionary<string, string> before, Dictionary<string, string> after)> undo = [], redo = [];
    readonly string recovery = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VD Studio", "recovery.vdproj");
    readonly DispatcherTimer autosave = new() { Interval = TimeSpan.FromSeconds(20) };
    static readonly string[] titles = ["设计总览", "整车参数", "硬点运动学", "弹簧设计", "减振器匹配", "防倾杆", "频域分析", "垂向仿真", "参数优化", "数据标定", "方案对比", "零件库", "工程报告", "轮胎模型", "稳态分析", "瞬态分析", "外观设置", "赛项评价"];
    static readonly string[] english = ["Overview", "Vehicle", "Kinematics", "Springs", "Dampers", "Anti-roll bar", "Frequency", "Simulation", "Optimization", "Calibration", "Comparison", "Library", "Report", "Tire Lab", "Steady State", "Transient", "Appearance", "Performance Events"];
    public Studio()
    {
        Title = "VD Studio   /   Suspension";
        Width = Min(1420, SystemParameters.WorkArea.Width);
        Height = Min(930, SystemParameters.WorkArea.Height);
        MinWidth = 780;
        MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new("Segoe UI Variable, Microsoft YaHei UI");
        FontSize = 14;
        UseLayoutRounding = true;
        BuildShell();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11)
            {
                WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            if (e.Key == Key.S)
                Save();
            else if (e.Key == Key.O)
                Open();
            else if (e.Key == Key.Z || e.Key == Key.Y)
                History(e.Key == Key.Z);
            else
                return;
            e.Handled = true;
        };
        autosave.Tick += (_, _) => { if (dirty) Backup(); };
        autosave.Start();
        Closing += (_, e) => { if (!Leave()) { e.Cancel = true; return; } running?.Cancel.Cancel(); if (ownedBackup && File.Exists(recovery)) File.Delete(recovery); };
        Theme();
        ShowPage(0);
    }
    bool ownedBackup;
    void Backup()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(recovery)!);
            project.Save(recovery);
            ownedBackup = true;
        }
        catch (Exception e) { Say("恢复副本写入失败 · " + e.Message, true); }
    }
    public void Restore()
    {
        if (File.Exists(recovery) && MessageBox.Show("找到未关闭工程的恢复副本，是否恢复？", "VD Studio", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            Reset(Project.Load(recovery), null);
            Touch();
            ownedBackup = true;
        }
    }
    void Reset(Project p, string? file)
    {
        if (ownedBackup && File.Exists(recovery))
            File.Delete(recovery);
        ownedBackup = false;
        running?.Cancel.Cancel();
        project = p;
        path = file;
        undo.Clear();
        redo.Clear();
        dirty = false;
        corner = 0;
        ShowPage(0);
    }
    bool Leave()
    {
        if (!dirty)
            return true;
        var r = MessageBox.Show("保存当前项目的更改？", "VD Studio", MessageBoxButton.YesNoCancel);
        return r == MessageBoxResult.No || r == MessageBoxResult.Yes && Save();
    }
    void Open()
    {
        var d = new OpenFileDialog { Filter = "VD 工程|*.vdproj" };
        if (d.ShowDialog() != true || !Leave())
            return;
        var p = Project.Load(d.FileName);
        Reset(p, d.FileName);
    }
    bool Save(bool copy = false)
    {
        string? file = path;
        if (copy || file == null)
        {
            var d = new SaveFileDialog { Filter = "VD 工程|*.vdproj", FileName = project.Name };
            if (d.ShowDialog() != true)
                return false;
            file = d.FileName;
        }
        project.Save(file);
        path = file;
        dirty = false;
        if (ownedBackup && File.Exists(recovery))
            File.Delete(recovery);
        ownedBackup = false;
        Title = "VD Studio   /   " + project.Name;
        Say("已保存   " + file);
        return true;
    }
    void Touch()
    {
        dirty = true;
        Title = "VD Studio   /   " + project.Name + "  •";
    }
    void Edit(Action a, bool refresh = true)
    {
        var prev = new Dictionary<string, string>(D.V);
        int rev = D.Revision;
        try
        {
            a();
        }
        catch { D.V = prev; D.Revision = rev; throw; }
        if (!prev.OrderBy(p => p.Key).SequenceEqual(D.V.OrderBy(p => p.Key)))
        {
            undo.Add((D, prev, new(D.V)));
            if (undo.Count > 90)
                undo.RemoveAt(0);
            redo.Clear();
            Touch();
        }
        if (refresh)
            ShowPage(page, true);
        else
        {
            Update();
            if (D.Results.Any(kv => !D.Current(kv.Key, kv.Value)) && page is 2 or 4 or 5 or 6 or 7 or 8 or 9 or 14 or 15 or 17)
                Say("输入已改变，已有结果需重新计算。", true);
        }
    }
    void History(bool back)
    {
        var src = back ? undo : redo;
        if (src.Count == 0)
            return;
        var h = src[^1];
        src.RemoveAt(src.Count - 1);
        project.Active = project.Cases.IndexOf(h.d);
        D.V = new(back ? h.before : h.after);
        D.Revision++;
        (back ? redo : undo).Add(h);
        Touch();
        ShowPage(page, true);
    }
    void Theme()
    {
        var res = Application.Current.Resources;
        void Set(string key, string light, string dark) => res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(night ? dark : light));
        Set("ink", "#192332", "#F4F6FA");
        Set("muted", "#617087", "#A1AEC1");
        Set("bg", "#F5F6F9", "#14161A");
        Set("chip", "#E7ECF3", "#323A48");
        Set("card", "#FFFFFF", "#20242B");
        Set("field", "#F7F9FC", "#181C24");
        Set("rail", "#ECF0F6", "#191E26");
        Set("blue", "#0966DA", "#61ACFF");
        Set("active", "#D8E7FC", "#203E65");
        Set("line", "#E2E7EF", "#343B47");
        Set("ok", "#078260", "#50D6A0");
        Set("warn", "#B35212", "#FFAD60");
        Set("bad", "#B62926", "#FF827A");
        Set("ink", "#18191F", "#FAFAFC");
        Set("muted", contrast ? "#343646" : "#626571", contrast ? "#E6E8F0" : "#A9ADBA");
        Set("line", contrast ? "#767680" : "#E4E6EB", contrast ? "#91939B" : "#393941");
        Set("field", "#F5F6F8", "#191A20");
        Set("bg", "#F5F5F7", "#141418");
        Set("blue", "#0066DB", "#63B2FF");
        Background = B("bg");
        ApplyGlass();
        Foreground = B("ink");
        status.Foreground = B("muted");
    }
    Brush B(string key) => (Brush)FindResource(key);
    TextBlock Txt(string s, double size = 14, string ink = "ink", bool bold = false) => new() { Text = s, Foreground = B(ink), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    static T Put<T>(Panel p, T e) where T : UIElement
    {
        p.Children.Add(e);
        return e;
    }
    static WrapPanel Row(Panel p) => Put(p, new WrapPanel());
    Button Btn(Panel p, string name, Action action, bool primary = false)
    {
        var btn = Put(p, new Button { Content = name, HorizontalAlignment = HorizontalAlignment.Left });
        if (primary)
        {
            btn.Foreground = Brushes.White;
            btn.Background = new SolidColorBrush(Color.FromRgb(14, 108, 233));
        }
        btn.Click += (_, _) => Try(action);
        return btn;
    }
    bool verifying;
    void Try(Action a)
    {
        try
        {
            a();
        }
        catch (Exception e) { if (verifying) throw; Say(e.Message, true); }
    }
    void Say(string s, bool err = false)
    {
        status.Text = s;
        status.ToolTip = s;
        status.Foreground = B(err ? "warn" : "muted");
    }
    StackPanel Card(Panel p, string title = "", string note = "")
    {
        var sp = new StackPanel();
        Put(p, new Border { Child = sp, Background = B("card"), BorderBrush = B("line"), BorderThickness = new(1), Padding = new(19, 16, 19, 15), CornerRadius = new(15), Margin = new(0, 0, 0, 14) });
        if (title != "")
            Put(sp, Txt(title, 17, "ink", true)).Margin = new(0, 0, 0, 10);
        if (note != "")
            Hint(sp, note);
        return sp;
    }
    void Hint(Panel p, string s, string color = "muted") => Put(p, Txt(s, 13, color)).Margin = new(0, 1, 0, 10);
    TextBox Box(Panel p, string value, Action<string> change, int lines = 1)
    {
        var t = Put(p, new ParameterField { Style = (Style)FindResource(typeof(TextBox)), Text = value, AcceptsReturn = lines > 1, AcceptsTab = false, IsUndoEnabled = false, Height = lines == 1 ? 34 : lines * 22 + 12, VerticalScrollBarVisibility = lines == 1 ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto, FontFamily = new("Cascadia Mono, Consolas, Microsoft YaHei UI"), VerticalContentAlignment = lines == 1 ? VerticalAlignment.Center : VerticalAlignment.Top });
        t.TextChanged += (_, _) => Try(() => change(t.Text));
        return t;
    }
    StackPanel Label(Panel p, string title, double width)
    {
        var sp = Put(p, new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 10, 10), Width = width });
        Put(sp, Txt(title, 12, "muted")).Margin = new(1, 0, 0, 5);
        return sp;
    }
    TextBox Field(Panel p, string key, string title, string def = "", double width = 149, int lines = 1)
    {
        var box = Box(Label(p, title, width), D.S(key, def), s => Edit(() => D.Set(key, s), false), lines);
        box.Tag = key;
        FocusGuide(box, key, title);
        box.ToolTip = title;
        return box;
    }
    void Fields(Panel p, string spec)
    {
        var row = Row(p);
        foreach (var s in spec.Split('|'))
        {
            var a = s.Split(':');
            Field(row, a[0], a[1], a.Length > 2 ? a[2] : "");
        }
    }
    ComboBox Combo(Panel p, IEnumerable<string> options, string current, Action<string> action, double width = 140)
    {
        var values = options.ToList();
        var cb = Put(p, new ComboBox { ItemsSource = values, SelectedIndex = Max(0, values.IndexOf(current)), Width = width, Height = 34, Margin = new(0, 0, 7, 5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string s) Try(() => action(s)); };
        return cb;
    }
    void Choice(Panel p, string k, string title, string[] opts, double width = 148, bool refresh = true)
    {
        var choice = Combo(Label(p, title, width), opts, D.S(k, opts[0]), s => Edit(() => D.Set(k, s), refresh), width);
        choice.Margin = new(0, 0, 0, 5);
        FocusGuide(choice, k, title);
    }
    void Update()
    {
        try
        {
            recalc?.Invoke();
            Inspect();
            Say(dirty ? "已编辑   ·   Ctrl + S 保存项目" : "本地项目   /   " + D.Name);
        }
        catch (Exception e) { if (verifying) throw; Say(e.Message, true); }
    }
    void Duplicate()
    {
        var d = D.Clone();
        d.Name = "方案 " + (project.Cases.Count + 1);
        project.Cases.Add(d);
        project.Active = project.Cases.Count - 1;
        Touch();
        ShowPage(10);
    }
    void Corner(Panel sp)
    {
        if (D.Symmetric && page != 2)
        {
            AxisPicker(sp);
            return;
        }
        var r = Row(sp);
        r.Margin = new(0, 0, 0, 10);
        for (int j = 0; j < 4; j++)
        {
            int k = j;
            Btn(r, Corners[j] + "  " + CN[j], () => { corner = k; ShowPage(page, true); }, j == corner);
        }
    }
    void ShowPage(int i, bool keep = false)
    {
        animation?.Stop();
        animation = null;
        if (page != i)
        {
            pinned = false;
            focusKey = focusTitle = "";
        }
        previous = page;
        page = i;
        recalc = null;
        main.Children.Clear();
        Header();
        if (!keep)
            scroll.ScrollToTop();
        int workspace = WorkspaceFor(i);
        if (workspace >= 0 && Workspaces[workspace].Pages.Length > 1)
        {
            var tabs = Row(main);
            tabs.Margin = new(0, 0, 0, 11);
            foreach (int target in Workspaces[workspace].Pages)
                Btn(tabs, titles[target], () => ShowPage(target), target == i);
        }
        var title = Row(main);
        title.Margin = new(0, 0, 0, 18);
        Put(title, Txt(titles[i], 28, "ink", true));
        Put(title, Txt("    " + english[i], 15, "muted")).Margin = new(0, 9, 0, 0);
        Action[] views = [Overview, VehiclePage, GeometryPage, () => PartsPage(false), () => PartsPage(true), BarPage, Frequency, Simulation, Optimization, Calibration, Compare, Library, Report, TirePage, () => DrivePage(false), () => DrivePage(true), Appearance, EventPage];
        Try(() => { views[i](); Update(); });
        MotionService.Fade(main);
    }
    void Items(Panel p, IEnumerable<Item> values)
    {
        var grid = Put(p, new UniformGrid { Columns = 3 });
        foreach (var v in values)
        {
            var box = new StackPanel();
            Put(box, Txt(v.Label, 13, "muted"));
            var val = Put(box, Txt(F(v.Value) + "  " + v.Unit, 18, double.IsFinite(v.Value) ? "ink" : "muted", true));
            val.Margin = new(0, 4, 0, 0);
            if (v.Detail.Length > 0)
                Put(box, FormulaView.Text(v.Detail, B("muted"))).Margin = new(0, 4, 0, 0);
            var btn = Btn(grid, "", () => MessageBox.Show(v.Detail + "\n\n" + F(v.Value) + " " + v.Unit, v.Label));
            btn.VerticalContentAlignment = VerticalAlignment.Top;
            btn.Content = box;
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.Background = B("field");
            btn.Padding = new(13, 10, 8, 10);
            btn.ToolTip = v.Detail;
        }
    }
    void Job(string key, Func<Design, RunControl, Table> work)
    {
        if (running != null)
        {
            Say("已有计算运行中", true);
            return;
        }
        var source = D;
        int rev = D.Revision;
        var copy = D.Clone();
        var control = running = new();
        progress.Visibility = Visibility.Visible;
        progress.Value = 0;
        control.Progress = p => Dispatcher.BeginInvoke(() => { if (running != control) return; progress.Value = p; Say($"{key}   {p:P0}"); });
        Task.Run(() => work(copy, control)).ContinueWith(t => Dispatcher.Invoke(() =>
        {
            progress.Visibility = Visibility.Collapsed;
            running = null;
            if (t.IsFaulted)
            {
                Say(t.Exception!.GetBaseException().Message, true);
                return;
            }
            if (control.Cancel.IsCancellationRequested || source.Revision != rev || !project.Cases.Contains(source))
            {
                Say("已取消或输入已改变，结果未写入");
                return;
            }
            source.Record(key, t.Result);
            Touch();
            ShowPage(page, true);
            Say(key + "已完成");
        }));
    }
    void Controls(Panel p, string text, Action run)
    {
        var r = Row(p);
        Btn(r, text, run, true);
        Btn(r, "暂停 / 继续", () => { if (running is { } w) { if (w.Gate.IsSet) { w.Gate.Reset(); Say("已暂停"); } else w.Gate.Set(); } });
        Btn(r, "取消", () => running?.Cancel.Cancel());
    }
}


