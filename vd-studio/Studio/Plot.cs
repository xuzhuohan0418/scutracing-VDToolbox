using System.Text;
using System.Windows.Media.Imaging;
namespace VD;

public class EngineeringChart : FrameworkElement
{
    public double Marker = double.NaN; public Action<double>? PointChanged;
}
public class Plot : EngineeringChart
{
    public Table Data; public int X, Y, Second = -1; public double Left, Right; public bool Paper, Transparent, Scatter, Heat, Contours;
    public string? SelectText;
    public Plot(Table t, int y)
    {
        Data = t;
        Y = y;
        Height = 305;
        ClipToBounds = true;
        Range();
        MouseWheel += (_, e) =>
        {
            double u = Clamp((e.GetPosition(this).X - 74) / (ActualWidth - 100), 0, 1), span = Right - Left, c = Left + span * u;
            span *= e.Delta > 0 ? .72 : 1.4;
            if (span < 1e-10)
                return;
            Left = c - u * span;
            Right = Left + span;
            InvalidateVisual();
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (Data.Rows.Count == 0)
                return;
            if (Heat)
            {
                var pt = e.GetPosition(this);
                var a = Data.Rows.Where(r => r[0] >= Left && r[0] <= Right).ToArray();
                if (a.Length == 0)
                    return;
                double x = Left + (Right - Left) * (pt.X - 74) / (ActualWidth - 100), lo = a.Min(z => z[1]), hi = a.Max(z => z[1]), y = hi - (hi - lo) * (pt.Y - 31) / (ActualHeight - 76);
                var pick = a.MinBy(r => Sq((r[0] - x) / (Right - Left)) + Sq((r[1] - y) / Max(hi - lo, 1e-9)))!;
                ToolTip = $"{Data.Head[0]} {F(pick[0])}   {Data.Head[1]} {F(pick[1])}\n{Data.Head[Y]} {F(pick[Y])}";
                return;
            }
            double target = Left + (Right - Left) * (e.GetPosition(this).X - 74) / (ActualWidth - 100);
            var row = Data.Rows.MinBy(r => Abs(r[X] - target))!;
            Marker = row[X];
            InvalidateVisual();
            PointChanged?.Invoke(Marker);
            ToolTip = $"{Data.Head[X]}  {F(row[X])}\n{Data.Head[Y]}  {F(row[Y])}" + (Second < 0 ? "" : $"\n{Data.Head[Second]}  {F(row[Second])}");
        };
        ToolTipService.SetInitialShowDelay(this, 0);
        MouseDown += (_, e) => { if (e.ClickCount == 2) Range(); };
    }
    public void Range()
    {
        var x = Data.Rows.Select(r => r[X]).Where(double.IsFinite).ToList();
        Left = x.DefaultIfEmpty(0).Min();
        Right = x.DefaultIfEmpty(1).Max();
        if (Right <= Left)
            Right = Left + 1;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d) => Draw(d, ActualWidth, ActualHeight, null);
    public void Svg(string path)
    {
        var s = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1000 360'>");
        using (var dc = new DrawingVisual().RenderOpen())
            Draw(dc, 1000, 360, s);
        File.WriteAllText(path, s.Append("</svg>").ToString());
    }
    public byte[] Png()
    {
        DrawingVisual v = new();
        using (var d = v.RenderOpen())
            Draw(d, 1000, 360, null);
        var bmp = new RenderTargetBitmap(2500, 900, 240, 240, PixelFormats.Pbgra32);
        bmp.Render(v);
        PngBitmapEncoder enc = new();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
    void Draw(DrawingContext d, double width, double height, StringBuilder? svg)
    {
        if (width < 180 || height < 120 || Data.Rows.Count == 0)
            return;
        Brush fg = Paper ? Brushes.Black : (Brush)FindResource("muted"), blue = Paper ? Brushes.Black : (Brush)FindResource("blue"), orange = Brushes.DarkOrange;
        string Color(Brush b) => "#" + b.ToString()[3..];
        void RectD(Brush b, double x, double y, double w, double h)
        {
            d.DrawRectangle(b, null, new(x, y, w, h));
            svg?.Append($"<rect x='{x}' y='{y}' width='{w}' height='{h}' fill='{Color(b)}'/>");
        }
        if (!Transparent)
            RectD(Paper ? Brushes.White : (Brush)FindResource("card"), 0, 0, width, height);
        else
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        void Text(string text, double x, double y, Brush b)
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Paper ? "Times New Roman, SimSun" : "Segoe UI, Microsoft YaHei UI"), 12, b, 1);
            d.DrawText(ft, new(x, y));
            svg?.Append($"<text x='{x}' y='{y + 12}' font-size='12' fill='{Color(b)}'>{System.Security.SecurityElement.Escape(text)}</text>");
        }
        double w = width - 100, h = height - 76;
        var a = Data.Rows.Where(r => r[X] >= Left && r[X] <= Right && double.IsFinite(r[Y])).ToList();
        if (a.Count == 0)
            return;
        int col = Heat ? 1 : Y;
        double min = a.Min(r => r[col]), max = a.Max(r => r[col]);
        if (Second >= 0 && !Heat)
        {
            foreach (var r in a)
                if (double.IsFinite(r[Second]))
                {
                    min = Min(min, r[Second]);
                    max = Max(max, r[Second]);
                }
        }
        double pad = Max(1e-8, (max - min) * .07);
        min -= pad;
        max += pad;
        double px(double x) => 74 + w * (x - Left) / (Right - Left);
        double py(double y) => 31 + h * (max - y) / (max - min);
        Text(Data.Head[Y], 74, 4, blue);
        if (Second >= 0 && !Heat)
            Text(Data.Head[Second], width / 2, 4, orange);
        Text(Data.Head[X], width / 2, height - 17, fg);
        for (int i = 0; i <= 5; i++)
        {
            double f = i / 5d;
            RectD(Paper ? Brushes.LightGray : (Brush)FindResource("line"), 74, 31 + f * h, w, 1);
            Text((max - f * (max - min)).ToString("G5"), 2, 23 + f * h, fg);
            Text((Left + f * (Right - Left)).ToString("G4"), 62 + f * w, height - 40, fg);
        }
        if (Heat)
        {
            double lo = a.Min(r => r[Y]), hi = a.Max(r => r[Y]);
            double dx = w / Max(1, a.Select(r => r[0]).Distinct().Count()), dy = h / Max(1, a.Select(r => r[1]).Distinct().Count());
            foreach (var r in a)
            {
                double f = (r[Y] - lo) / Max(1e-12, hi - lo);
                RectD(new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(215 - 200 * f), (byte)(232 - 130 * f), 239)), 74 + (px(r[0]) - 74) * (w - dx) / w, 31 + (py(r[1]) - 31) * (h - dy) / h, dx, dy);
            }
            if (Contours)
            {
                // 按规则网格计算等值线，单元内分成两个三角形，避免鞍点歧义。
                var grid = a.GroupBy(q => q[0]).OrderBy(g => g.Key).Select(g => g.OrderBy(q => q[1]).ToArray()).ToArray();
                void Iso(double[] a, double[] b, double[] c, double level)
                {
                    var points = new List<Point>();
                    void Cross(double[] u, double[] v)
                    {
                        if ((u[Y] >= level) == (v[Y] >= level))
                            return;
                        double t = (level - u[Y]) / (v[Y] - u[Y]);
                        points.Add(new(74 + dx / 2 + (px(u[0] + (v[0] - u[0]) * t) - 74) * (w - dx) / w, 31 + dy / 2 + (py(u[1] + (v[1] - u[1]) * t) - 31) * (h - dy) / h));
                    }
                    Cross(a, b);
                    Cross(b, c);
                    Cross(c, a);
                    if (points.Count != 2)
                        return;
                    d.DrawLine(new Pen(Brushes.Navy, 1.2), points[0], points[1]);
                    svg?.Append($"<line x1='{points[0].X}' x2='{points[1].X}' y1='{points[0].Y}' y2='{points[1].Y}' stroke='navy'/>");
                }
                for (int r = 1; r < grid.Length; r++)
                    for (int c = 1; c < Min(grid[r].Length, grid[r - 1].Length); c++)
                        for (int j = 1; j <= 7; j++)
                        {
                            double level = lo + j * (hi - lo) / 8;
                            var a0 = grid[r - 1][c - 1];
                            var a1 = grid[r][c - 1];
                            var a2 = grid[r][c];
                            var a3 = grid[r - 1][c];
                            Iso(a0, a1, a2, level);
                            Iso(a0, a2, a3, level);
                        }
            }
            Text(Data.Head[1] + "    浅 " + F(lo) + " → 深 " + F(hi), width * .4, 4, fg);
            return;
        }
        foreach (int k in new[] { Y, Second }.Where(k => k >= 0))
        {
            Brush b = k == Y ? blue : orange;
            var g = new StreamGeometry();
            bool open = false;
            using (var ctx = g.Open())
            {
                foreach (var r in a)
                {
                    if (!double.IsFinite(r[k]))
                    {
                        open = false;
                        continue;
                    }
                    var p = new Point(px(r[X]), py(r[k]));
                    if (Scatter)
                    {
                        RectD(r[^1] > 0 ? orange : b, p.X - 2, p.Y - 2, 4, 4);
                        continue;
                    }
                    if (!open)
                    {
                        ctx.BeginFigure(p, false, false);
                        open = true;
                    }
                    else
                        ctx.LineTo(p, true, false);
                }
            }
            if (!Scatter)
            {
                if (k == Y && Second < 0 && !Paper && !Transparent && svg == null && a.Count > 1 && a.Zip(a.Skip(1)).All(z => z.First[X] <= z.Second[X]))
                {
                    var under = new StreamGeometry();
                    using (var ctx = under.Open())
                    {
                        ctx.BeginFigure(new Point(px(a[0][X]), h + 31), true, true);
                        foreach (var q in a)
                            ctx.LineTo(new Point(px(q[X]), py(q[Y])), true, false);
                        ctx.LineTo(new Point(px(a[^1][X]), h + 31), true, false);
                    }
                    var tint = ((SolidColorBrush)b).Color;
                    tint.A = 47;
                    d.DrawGeometry(new LinearGradientBrush(tint, Colors.Transparent, 90), null, under);
                }
                var pen = new Pen(b, 2.15) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                d.DrawGeometry(null, pen, g);
                if (double.IsFinite(Marker) && Marker >= Left && Marker <= Right)
                {
                    var near = a.MinBy(r => Abs(r[X] - Marker))!;
                    if (double.IsFinite(near[k]))
                    {
                        var dot = new Point(px(near[X]), py(near[k]));
                        d.DrawLine(new Pen(fg, .7) { DashStyle = DashStyles.Dash }, new(dot.X, 31), new(dot.X, h + 31));
                        d.DrawEllipse(b, new Pen(Brushes.White, 1.5), dot, 4.8, 4.8);
                    }
                }
                svg?.Append($"<path fill='none' stroke='{Color(b)}' stroke-width='1.9' d='{g.ToString(CultureInfo.InvariantCulture)}'/>");
            }
        }
    }
}
public partial class Studio
{
    void Mini(Panel p, string title, Table t, int y = 1, int second = -1, double marker = double.NaN)
    {
        var q = Card(p, title);
        Graph(q, t, y, second, marker, true);
    }
    void Graph(Panel p, Table t, int y = 1, int second = -1, double marker = double.NaN, bool small = false)
    {
        if (t.Rows.Count == 0)
            return;
        if (t.Note != "")
            Hint(p, t.Note);
        var bar = Row(p);
        var plot = new Plot(t, y) { Second = second, Marker = marker, Height = small ? 216 : 305 };
        MotionService.Fade(plot);
        Combo(bar, t.Head.Skip(1), t.Head[y], s => { plot.Y = Array.IndexOf(t.Head, s); plot.InvalidateVisual(); }, 180);
        Combo(bar, new[] { "不叠加" }.Concat(t.Head.Skip(1)), second >= 0 ? t.Head[second] : "不叠加", s => { plot.Second = Array.IndexOf(t.Head, s); plot.InvalidateVisual(); }, 154);
        Combo(bar, ["默认", "透明", "论文"], "默认", s => { plot.Paper = s == "论文"; plot.Transparent = s == "透明"; plot.InvalidateVisual(); }, 90);
        if (t.Head[^1] == "前沿")
        {
            if (t.Input!.GetValueOrDefault("method") == "二维网格")
            {
                plot.Heat = true;
                Btn(bar, "等高线", () => { plot.Heat = true; plot.Contours = !plot.Contours; plot.Scatter = false; plot.X = 0; plot.Range(); });
                Btn(bar, "网格热图", () => { plot.Heat = true; plot.Contours = false; plot.Scatter = false; plot.X = 0; plot.Range(); });
            }
            else if (t.Input!.GetValueOrDefault("method") == "NSGA-II")
                plot.Scatter = true;
            Btn(bar, "目标散点", () => { plot.Heat = false; plot.Scatter = true; plot.X = Array.IndexOf(t.Head, t.Input!.GetValueOrDefault("goal1", t.Head[2])); plot.Y = Array.IndexOf(t.Head, t.Input!.GetValueOrDefault("goal2", t.Head[3])); plot.Range(); });
        }
        Put(p, plot);
        var bottom = Row(p);
        Btn(bottom, "放大", () =>
        {
            var popup = new Window { Owner = this, Title = t.Head[plot.Y], Width = Min(1160, SystemParameters.WorkArea.Width), Height = Min(760, SystemParameters.WorkArea.Height), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("card") };
            popup.Content = new Plot(t, plot.Y) { X = plot.X, Second = plot.Second, Height = double.NaN, Margin = new(22), Scatter = plot.Scatter, Heat = plot.Heat, Contours = plot.Contours, Left = plot.Left, Right = plot.Right };
            popup.ShowDialog();
        });
        Btn(bottom, "PNG", () => Output("png", f => File.WriteAllBytes(f, plot.Png())));
        Btn(bottom, "SVG", () => Output("svg", plot.Svg));
        Btn(bottom, "CSV", () => Output("csv", f => DataFiles.Csv(f, t)));
        Btn(bottom, "Excel", () => Output("xlsx", f => DataFiles.Excel(f, new() { ["分析"] = t })));
        if (!small)
            Put(bottom, Txt("   滚轮缩放 · 双击重置 · 悬停读数", 12, "muted"));
    }
    void Output(string ext, Action<string> save)
    {
        var dialog = new SaveFileDialog { Filter = ext.ToUpper() + "|*." + ext, FileName = project.Name + "-" + titles[page] };
        if (dialog.ShowDialog() != true)
            return;
        save(dialog.FileName);
        Say("已导出   " + dialog.FileName);
    }
}

