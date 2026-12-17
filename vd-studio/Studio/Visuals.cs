namespace VD;

public class Mechanism : FrameworkElement
{
    public double Phase; public bool Roll; public int Kind;
    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight / 2;
        var blue = (Brush)FindResource("blue");
        var gray = (Brush)FindResource("muted");
        var line = new Pen(gray, 2) { LineJoin = PenLineJoin.Round };
        var body = new Pen(blue, 3) { LineJoin = PenLineJoin.Round };
        double l = Phase * 14, r = Roll ? -l : l;
        void Spring(Point a, Point b)
        {
            Vector v = b - a;
            var n = new Vector(-v.Y, v.X);
            n.Normalize();
            var p = a;
            for (int j = 1; j <= 14; j++)
            {
                var q = a + v * (j / 14d) + n * (j == 1 || j >= 13 ? 0 : j % 2 == 0 ? 5 : -5);
                d.DrawLine(body, p, q);
                p = q;
            }
        }
        d.DrawRoundedRectangle((Brush)FindResource("field"), null, new(0, 0, w, ActualHeight), 14, 14);
        Point[] arm = new Point[2];
        for (int i = 0; i < 2; i++)
        {
            double x = i == 0 ? 20 : w - 20, sign = i == 0 ? 1 : -1, z = i == 0 ? l : r;
            var p = new Point(x, h - z + 14);
            arm[i] = new Point(w * .5 - sign * w * .16, h + 14 + .5 * z);
            d.DrawRoundedRectangle(gray, null, new Rect(x - 8, p.Y - 28, 16, 56), 6, 6);
            d.DrawLine(line, p, new Point(x + sign * w * .23, h + 30));
            d.DrawLine(line, p, arm[i]);
            if (Kind is 0 or 1 or 3)
                Spring(arm[i], Kind == 0 ? new(arm[i].X, 16) : new(w * .5 - sign * 4, 54));
            d.DrawEllipse(blue, null, arm[i], 4, 4);
        }
        if (Kind == 2 || Kind == 4)
        {
            double h0 = h - 35 + (l + r) / 4;
            d.DrawLine(line, arm[0], new(w * .34, h0));
            d.DrawLine(line, arm[1], new(w * .66, h0));
            if (Kind == 2)
            {
                Spring(new(w * .34, h0), new(w * .5 - 5, 18));
                Spring(new(w * .66, h0), new(w * .5 + 5, 18));
            }
            else
            {
                Spring(new(w * .35, h0), new(w * .65, 18));
                Spring(arm[0], arm[1]);
            }
        }
        if (Kind is 2 or 3)
        {
            var pen = new Pen(Brushes.MediumSeaGreen, 3);
            Point a = new(w * .4, h + 37 + l * .5), b = new(w * .6, h + 37 + r * .5);
            d.DrawLine(pen, arm[0], a);
            d.DrawLine(pen, a, b);
            d.DrawLine(pen, b, arm[1]);
        }
    }
}
public class ForceSurface : FrameworkElement
{
    public double[,] Data = new double[1, 1]; public double Angle = .52, Alpha, Slip; public string Axis = "Fy"; Point prev;
    readonly List<(Point p, string label)> vertices = [];
    public ForceSurface()
    {
        Height = 255;
        ClipToBounds = true;
        MouseDown += (_, e) => { prev = e.GetPosition(this); CaptureMouse(); };
        MouseMove += (_, e) => { if (IsMouseCaptured) { var p = e.GetPosition(this); Angle += (p.X - prev.X) * .01; prev = p; InvalidateVisual(); } };
        MouseUp += (_, _) => ReleaseMouseCapture();
        ToolTipService.SetInitialShowDelay(this, 0);
        MouseMove += (_, e) =>
        {
            if (vertices.Count == 0 || IsMouseCaptured)
                return;
            var pt = e.GetPosition(this);
            ToolTip = vertices.MinBy(v => (pt - v.p).LengthSquared).label;
        };
    }
    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle((Brush)FindResource("field"), null, new Rect(RenderSize));
        int n = Data.GetLength(0) - 1;
        double peak = Data.Cast<double>().Select(Abs).DefaultIfEmpty(0).Max();
        if (!(peak > 0) || n == 0)
            return;
        Point Project(double x, double y, double z) => new(ActualWidth * (.5 + .29 * (x * Cos(Angle) - y * Sin(Angle))), ActualHeight * (.48 + .115 * (x * Sin(Angle) + y * Cos(Angle)) - .215 * z));
        Point Pt(int i, int j) => Project(2d * i / n - 1, 2d * j / n - 1, Data[i, j] / peak);
        var gridline = new Pen((Brush)FindResource("line"), .8);
        var ink = (Brush)FindResource("muted");
        for (int j = -4; j <= 4; j++)
        {
            d.DrawLine(gridline, Project(-1, j / 4d, -1), Project(1, j / 4d, -1));
            d.DrawLine(gridline, Project(j / 4d, -1, -1), Project(j / 4d, 1, -1));
        }
        void Text(string label, Point p)
        {
            var tx = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(tx, new Point(Clamp(p.X - tx.Width / 2, 5, Max(5, ActualWidth - 5 - tx.Width)), Clamp(p.Y, 3, Max(3, ActualHeight - tx.Height - 2))));
        }
        Text(Axis + "  /  N", new(33, 7));
        Text("α  /  °", Project(0, CopySign(1.18, Cos(Angle)), -1.18));
        Text("κ  /  %", Project(CopySign(1.19, Sin(Angle)), 0, -1.18));
        vertices.Clear();
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
                vertices.Add((Pt(i, j), $"α {F(Alpha * (2d * i / n - 1))}°   κ {F(Slip * (2d * j / n - 1))}%   {Axis} {F(Data[i, j])} N"));
        var cells = from i in Enumerable.Range(0, n) from j in Enumerable.Range(0, n) orderby i * Sin(Angle) + j * Cos(Angle) select (i, j);
        foreach (var (i, j) in cells)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(Pt(i, j), true, true);
                ctx.LineTo(Pt(i + 1, j), true, false);
                ctx.LineTo(Pt(i + 1, j + 1), true, false);
                ctx.LineTo(Pt(i, j + 1), true, false);
            }
            double f = (Data[i, j] / peak + 1) / 2;
            d.DrawGeometry(new SolidColorBrush(Color.FromRgb((byte)(24 + 36 * f), (byte)(78 + 127 * f), (byte)(228 - 55 * f))), new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), .55), g);
        }
    }
}
public class Replay : FrameworkElement
{
    public required Table Run; public int Frame;
    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight;
        var rows = Run.Rows;
        var active = rows[Frame];
        var b = (Brush)FindResource("blue");
        var gray = (Brush)FindResource("muted");
        d.DrawRoundedRectangle((Brush)FindResource("field"), null, new(0, 0, w, h), 12, 12);
        double xmax = rows.Max(r => r[1]), xmin = rows.Min(r => r[1]), ymax = rows.Max(r => r[2]), ymin = rows.Min(r => r[2]);
        double scale = Min((w * .61 - 42) / Max(1, xmax - xmin), (h - 58) / Max(1, ymax - ymin));
        Point Pt(double[] r) => new(22 + (r[1] - xmin) * scale, h / 2 - (r[2] - (ymax + ymin) / 2) * scale);
        for (int i = 1; i < rows.Count; i++)
            d.DrawLine(new Pen(i <= Frame ? b : gray, 1.8), Pt(rows[i - 1]), Pt(rows[i]));
        var p = Pt(active);
        d.PushTransform(new RotateTransform(-active[3], p.X, p.Y));
        d.DrawRoundedRectangle(b, null, new(p.X - 12, p.Y - 6, 24, 12), 3, 3);
        d.DrawLine(new Pen(Brushes.White, 2), p, new(p.X + 9, p.Y));
        d.Pop();
        if (active.Length < 38)
            return;
        double cx = w * .81, cy = h / 2;
        d.PushTransform(new RotateTransform(-active[10], cx, cy));
        d.DrawRoundedRectangle(null, new Pen(gray, 1.5), new(cx - 28, cy - 54, 56, 108), 14, 14);
        for (int i = 0; i < 4; i++)
        {
            double x = cx + (i % 2 == 0 ? -35 : 35), y = cy + (i < 2 ? -40 : 40);
            d.DrawRoundedRectangle(active[14 + i] > 0 ? gray : Brushes.OrangeRed, null, new(x - 5, y - 13, 10, 26), 4, 4);
            d.DrawEllipse(null, new Pen(b, 1.5), new(x, y), 4 + Min(15, active[14 + i] / 130), 4 + Min(15, active[14 + i] / 130));
            var end = new Point(x - Clamp(active[22 + i] / 35, -27, 27), y - Clamp(active[18 + i] / 35, -27, 27));
            d.DrawLine(new Pen(Brushes.Orange, 2.5), new(x, y), end);
        }
        d.Pop();
    }
}
