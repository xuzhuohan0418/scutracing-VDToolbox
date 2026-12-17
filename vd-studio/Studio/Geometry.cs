using V = System.Windows.Media.Media3D.Vector3D;
namespace VD;

public class Blueprint : FrameworkElement
{
    public Brush Muted = Brushes.Gray, Accent = Brushes.Blue, Fill = Brushes.LightBlue;
    protected override void OnRender(DrawingContext d)
    {
        double scale = Min(ActualWidth / 410, ActualHeight / 180);
        if (scale <= 0)
            return;
        d.PushTransform(new TranslateTransform((ActualWidth - scale * 410) / 2, (ActualHeight - scale * 180) / 2));
        d.PushTransform(new ScaleTransform(scale, scale));
        var thin = new Pen(Muted, 1) { DashStyle = DashStyles.Dot };
        var pen = new Pen(Accent, 2);
        d.PushOpacity(.21);
        for (int x = 5; x < 410; x += 16)
            d.DrawLine(thin, new(x, 10), new(x, 170));
        for (int y = 10; y < 180; y += 16)
            d.DrawLine(thin, new(5, y), new(405, y));
        d.Pop();
        void Path(string path, Brush? fill = null, Pen? p = null) => d.DrawGeometry(fill, p ?? pen, Geometry.Parse(path));
        Path("M13 144 H398 M84 65 V169 M317 65 V169 M84 160 H317 M79 156 L84 160 L79 164 M322 156 L317 160 L322 164", null, thin);
        Path("M22 125 L37 106 L110 88 L171 78 Q193 77 199 87 L215 88 L233 55 L266 65 L307 88 L354 95 L364 127 L332 133 L110 135 L85 119 L58 121 L49 130 Z", Fill);
        Path("M177 80 L184 66 L196 66 L201 85 M215 88 L218 37 Q219 23 227 29 L261 70 M220 38 L242 59 M165 107 L245 87 L288 122 L146 126 Z M35 121 L107 96 L199 87 M115 136 H355 M327 102 L367 66 L366 46 M346 43 L390 35 V65 L350 66 Z M348 51 L389 43 M15 127 H59 L48 139 H12 Z");
        Path("M144 125 L164 106 L226 93 L208 117 Z", Accent);
        foreach (double x in new[] { 84d, 317d })
        {
            d.DrawEllipse(Fill, pen, new(x, 110), 34, 34);
            d.DrawEllipse(null, new(Muted, 6), new(x, 110), 29, 29);
            for (int i = 0; i < 10; i++)
            {
                double a = Tau * i / 10;
                d.DrawLine(pen, new(x, 110), new(x + 23 * Cos(a), 110 + 23 * Sin(a)));
            }
            d.DrawEllipse(Accent, null, new(x, 110), 6, 6);
        }
        d.Pop();
        d.Pop();
    }
}
public class RigView : FrameworkElement
{
    public double Radius;
    public List<V[]> Frames = [];
    public List<V> Trail = [];
    public List<V[]> Baseline = [];
    public List<(V a, V b)> Guides = []; public int Highlight = -1; public double Yaw = .62, Pitch = .43, Zoom = 1;
    Point last; double dx, dy;
    public RigView()
    {
        ClipToBounds = true;
        Cursor = Cursors.Hand;
        MouseDown += (_, e) => { last = e.GetPosition(this); CaptureMouse(); };
        MouseUp += (_, _) => ReleaseMouseCapture();
        MouseMove += (_, e) => { if (!IsMouseCaptured) return; var p = e.GetPosition(this); var v = p - last; last = p; if (e.LeftButton == MouseButtonState.Pressed) { Yaw += v.X * .01; Pitch += v.Y * .01; } else { dx += v.X; dy += v.Y; } InvalidateVisual(); };
        MouseWheel += (_, e) => { Zoom = Clamp(Zoom * Exp(e.Delta * .001), .1, 15); InvalidateVisual(); e.Handled = true; };
    }
    public void Reset(double y, double p)
    {
        Yaw = y;
        Pitch = p;
        Zoom = 1;
        dx = dy = 0;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle((Brush)FindResource("field"), null, new Rect(RenderSize));
        if (Frames.Count == 0)
            return;
        var all = (Baseline.Count > 0 ? Baseline : Frames).SelectMany(p => p).ToList();
        V center = new((all.Max(p => p.X) + all.Min(p => p.X)) / 2, (all.Max(p => p.Y) + all.Min(p => p.Y)) / 2, (all.Max(p => p.Z) + all.Min(p => p.Z)) / 2);
        double s = Zoom * .44 * Min(ActualWidth, ActualHeight) / Max(1, all.Max(p => (p - center).Length));
        V right = new(-Sin(Yaw), Cos(Yaw), 0), up = new(-Cos(Yaw) * Sin(Pitch), -Sin(Yaw) * Sin(Pitch), Cos(Pitch)), eye = V.CrossProduct(right, up);
        Point Project(V v) => new(ActualWidth / 2 + dx + s * V.DotProduct(v - center, right), ActualHeight / 2 + dy - s * V.DotProduct(v - center, up));
        var blue = (Brush)FindResource("blue");
        var muted = (Brush)FindResource("muted");
        var dash = new Pen(muted, 1.2) { DashStyle = DashStyles.Dash };
        foreach (var (a, b) in Guides)
        {
            d.DrawLine(dash, Project(a), Project(b));
            d.DrawEllipse(Brushes.Red, null, Project(b), 4, 4);
        }
        for (int i = 1; i < Trail.Count; i++)
            d.DrawLine(new Pen(Brushes.MediumSeaGreen, 2), Project(Trail[i - 1]), Project(Trail[i]));
        foreach (var p in Frames)
        {
            V axis = p[9] - p[8];
            axis.Normalize();
            V x = V.CrossProduct(axis, new V(0, 0, 1));
            x.Normalize();
            V z = V.CrossProduct(x, axis);
            for (int i = 0; i < 64; i++)
            {
                V Rim(double t) => p[8] + Radius * (x * Cos(t) + z * Sin(t));
                d.DrawLine(new Pen(muted, 1.2), Project(Rim(Tau * i / 64)), Project(Rim(Tau * (i + 1) / 64)));
            }
            foreach (var (a, b) in Rig.Links.Where(l => l.a < p.Length && l.b < p.Length).OrderBy(j => V.DotProduct(p[j.a] + p[j.b], eye)))
            {
                var ink = a == Highlight || b == Highlight ? Brushes.OrangeRed : a >= 16 ? Brushes.MediumSeaGreen : a >= 10 ? Brushes.DarkOrange : a == 2 ? muted : blue;
                d.DrawLine(new(ink, 4), Project(p[a]), Project(p[b]));
            }
            var k = p[2] - p[5];
            d.DrawLine(new(muted, 1)
            {
                DashStyle = DashStyles.Dash
            }, Project(p[5] - k), Project(p[2] + k));
            for (int i = 0; i < p.Length; i++)
            {
                double r = i == Highlight ? 6 : 3;
                d.DrawEllipse(i == Highlight ? Brushes.OrangeRed : Brushes.White, new(muted, 1), Project(p[i]), r, r);
            }
        }
    }
}
public partial class Studio
{
    void GeometryPage()
    {
        Corner(main);
        int idx = corner;
        string c = Corners[idx], key = "运动学 " + c;
        var sp = Card(main, "双横臂   /   " + CN[idx], "左键旋转，右键平移，滚轮缩放。轴线外点指向轮外。硬点使用统一地面坐标，左右镜像以 Y = 0 为准。");
        var r = Row(sp);
        Choice(r, c + "mount", "推 / 拉杆外点", ["立柱", "下横臂"]);
        Choice(r, "scope", "显示范围", ["当前角", "前轴", "后轴", "整车"]);
        Choice(r, "bump", "轮跳模式", ["同跳", "侧倾", "单轮"]);
        Field(r, "loaded", "静载半径 mm");
        Field(r, "range", "扫描半程 mm", "25");
        Field(r, "rack", "齿条沿 Y 位移 mm", "0");
        Choice(r, "animate", "动画模式", ["轮跳", "转向", "组合"]);
        Formula(sp, "‖Pᵢ − Pⱼ‖ = Lᵢⱼ    ·    MR = | dzᵥ / ds |", "固定连杆长度，求解立柱姿态和摇臂转角。MR 为轮跳相对弹簧压缩的瞬时比值。");
        Field(r, "steerRange", "转向半程 mm");
        Field(r, "brakeShare", "前制动力占比 %");
        Field(r, "driveShare", "后驱动力占比 %");
        var view = Put(sp, new RigView { Height = 335 });
        var pos = Put(sp, Txt("", 13, "muted"));
        pos.Margin = new(0, 8, 0, 5);
        var slider = Put(sp, new Slider { Minimum = -1, Maximum = 1, Value = 0, Margin = new(4, 4, 4, 10) });
        void Render()
        {
            view.Frames.Clear();
            view.Baseline.Clear();
            view.Guides.Clear();
            view.Trail.Clear();
            view.Radius = D.N("loaded");
            view.InvalidateVisual();
            int[] axes = D.S("scope") switch
            {
                "前轴" => [0, 1],
                "后轴" => [2, 3],
                "整车" => [0, 1, 2, 3],
                _ => [idx]
            };
            try
            {
                double dz = D.S("animate") == "转向" ? 0 : slider.Value * D.N("range", 25);
                List<string> texts = [];
                List<V[]> frames = [];
                foreach (int i in axes)
                {
                    var rig = new Rig(D, i);
                    view.Baseline.Add(rig.P);
                    double z = D.S("bump") switch
                    {
                        "侧倾" => i % 2 == 0 ? dz : -dz,
                        "单轮" => i == idx ? dz : 0,
                        _ => dz
                    };
                    double rack = i < 2 ? D.N("rack", 0) + (D.S("animate") is "转向" or "组合" ? D.Need("steerRange", "转向半程") * slider.Value : 0) : 0;
                    Check(double.IsFinite(z + rack), "检查行程与齿条位移");
                    var sol = rig.Solve(z, rack);
                    var row = rig.Measure(z, rack, sol);
                    frames.Add(sol.p);
                    var contact = sol.p[8] - new V(0, 0, view.Radius);
                    if (double.IsFinite(row[12] + row[13]))
                        view.Guides.Add((contact, new(contact.X, row[12], row[13])));
                    if (i == idx && D.Results.TryGetValue(key, out var history) && history.Revision == D.Revision)
                        view.Trail = history.Rows.Select(z => rig.P[8] + new V(z[8], z[7] * (idx % 2 == 0 ? 1 : -1), z[0])).ToList();
                    if (i % 2 == 1 && frames.Count >= 2)
                    {
                        var rc = Rig.Center(frames[^2], frames[^1], view.Radius);
                        if (double.IsFinite(rc.y + rc.z))
                            view.Guides.Add((contact, new(contact.X, rc.y, rc.z)));
                    }
                    texts.Add($"{Corners[i]}   轮跳 {F(z)} mm    外倾 {F(row[1])}°    前束 {F(row[2])}°    MR {F(row[10])}");
                }
                if (frames.Count == 4)
                    texts.Add($"动态轴距 mm    左 {F(frames[0][8].X - frames[2][8].X)}   右 {F(frames[1][8].X - frames[3][8].X)}");
                view.Frames = frames;
                pos.Text = string.Join("\n", texts);
            }
            catch (Exception ex) { pos.Text = ex.Message; }
        }
        recalc = Render;
        slider.ValueChanged += (_, _) => Render();
        r = Row(sp);
        Btn(r, "等轴测", () => view.Reset(.62, .43));
        Btn(r, "前视", () => view.Reset(0, 0));
        Btn(r, "侧视", () => view.Reset(PI / 2, 0));
        Btn(r, "俯视", () => view.Reset(0, PI / 2));
        double phase = 0;
        animation = new()
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        animation.Tick += (_, _) => slider.Value = Sin(phase += .06);
        Btn(r, "播放 / 暂停", () => animation!.IsEnabled = !animation.IsEnabled, true);
        Btn(r, "归零", () => { animation!.Stop(); slider.Value = 0; });
        Controls(sp, "计算当前角行程", () => Job(key, (s, w) => new Rig(s, idx).Sweep(s.N("range", 25), idx < 2 ? s.N("rack", 0) : 0, w)));
        string pair = idx < 2 ? "前轴运动学" : "后轴运动学";
        var actions = Row(sp);
        Btn(actions, "同轴轮跳扫描", () => Job(pair, (s, w) => Rig.PairSweep(s, idx, false, w)));
        if (idx < 2)
            Btn(actions, "齿条与阿克曼扫描", () => Job(pair, (s, w) => Rig.PairSweep(s, idx, true, w)));
        if (Result(pair, out var pairResult))
            Graph(Card(main, pair), pairResult);
        if (Result(key, out var t))
        {
            var box = Card(main, "特性曲线");
            Graph(box, t);
            Btn(box, "将 MR 曲线写入弹簧设计", () => { Check(t.Revision == D.Revision, "请重新求解"); Edit(() => { D.Set(c + "motion", string.Join("\n", t.Rows.Select(z => $"{z[0]:R}\t{z[10]:R}"))); D.Set(c + "r", t.Rows[40][10].ToString("R")); }); });
        }
        sp = Card(main, "硬点坐标   /   mm", "按顺序粘贴 XYZ 或带名称的四列。基础机构 16 行，防倾杆可再填 4 行。推杆和拉杆使用相同杆长约束。");
        r = Row(sp);
        Btn(r, "粘贴 Excel", () => FillPoints(Clipboard.GetText().Trim().Split('\n').Select(s => s.Trim().Split('\t')).ToArray()));
        Btn(r, "导入文件", () => { var a = ReadFile(); if (a != null) FillPoints(a.Skip(1).ToArray()); });
        Btn(r, "镜像至另一侧", () => Edit(() =>
        {
            string other = Corners[idx ^ 1];
            for (int i = 0; i < 20; i++)
                for (int j = 0; j < 3; j++)
                {
                    string k = "p" + i + "_" + j;
                    if (i >= 16 && D.S(c + k) == "")
                    {
                        D.Set(other + k, "");
                        continue;
                    }
                    double v = D.Need(c + k, Rig.Points[i], false);
                    D.Set(other + k, (j == 1 ? -v : v).ToString("R"));
                }
            D.Set(other + "mount", D.S(c + "mount"));
        }));
        void FillPoints(string[][] a)
        {
            if (a.Length == 21 && a[0][0] == "硬点")
                a = a.Skip(1).ToArray();
            if (a.Length == 20 && a.Skip(16).All(row => row.Skip(row.Length == 4 ? 1 : 0).All(string.IsNullOrWhiteSpace)))
                a = a.Take(16).ToArray();
            Check(a.Length == 16 || a.Length == 20, "需 16 或 20 行坐标");
            Edit(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    if (i >= a.Length)
                    {
                        for (int k = 0; k < 3; k++)
                            D.Set(c + "p" + i + "_" + k, "");
                        continue;
                    }
                    Check(a[i].Length == 3 || a[i].Length == 4, "列数应为 3 或 4");
                    if (a[i].Length == 4)
                        Check(a[i][0] == Rig.Points[i], "点名或顺序与模板不符");
                    for (int j = 0; j < 3; j++)
                    {
                        string v = a[i][a[i].Length - 3 + j];
                        Check(double.IsFinite(Parse(v)), "无效坐标 " + Rig.Points[i]);
                        D.Set(c + "p" + i + "_" + j, v);
                    }
                }
            });
        }
        for (int i = -1; i < 20; i++)
        {
            int point = i;
            var row = Row(sp);
            Put(row, Txt(i < 0 ? "硬点" : Rig.Points[i], 13)).Width = 140;
            for (int k = 0; k < 3; k++)
            {
                if (i < 0)
                {
                    Put(row, Txt("XYZ"[k].ToString(), 13, "blue", true)).Width = 150;
                    continue;
                }
                var f = Field(row, c + "p" + i + "_" + k, "", "", 135);
                var host = (StackPanel)f.Parent;
                host.Children.RemoveAt(0);
                host.Margin = new(0, 0, 15, 4);
                f.GotFocus += (_, _) => { view.Highlight = point; view.InvalidateVisual(); };
            }
        }
    }
}
