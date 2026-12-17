namespace VD;

public readonly record struct Balance(double Total, double Front, double X, double Y, double Z, double SprungX, double Ix, double Iy, double Iz, double FrontU, double RearU)
{
    public static Balance From(Design d)
    {
        double length = d.RawNumber("L"), fu = d.RawNumber("FLu"), ru = d.RawNumber("RLu");
        if (d.S("massMode") != "部件清单")
        {
            double m = d.RawNumber("curb") + d.RawNumber("driver", 0), p = d.RawNumber("frontPct") / 100;
            return new(m, p, length * (1 - p), 0, d.RawNumber("h"), length * (m * (1 - p) - 2 * ru) / (m - 2 * fu - 2 * ru), d.RawNumber("Ix"), d.RawNumber("Iy"), d.RawNumber("Iz"), fu, ru);
        }
        var rows = d.S("partsMass").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
          .Select(s => s.Split([',', '，', '\t'], StringSplitOptions.TrimEntries)).ToArray();
        Check(rows.Length > 0 && rows.All(r => r.Length == 6 && Parse(r[1]) > 0 && r.Skip(2).Take(3).All(s => double.IsFinite(Parse(s))) && r[5] is "簧上" or "前簧下" or "后簧下"), "每行填名称、质量、X、Y、Z、类别（簧上 / 前簧下 / 后簧下）");
        var a = rows.Select(r => (m: Parse(r[1]), x: Parse(r[2]), y: Parse(r[3]), z: Parse(r[4]), type: r[5])).ToArray();
        double total = a.Sum(r => r.m), x = a.Sum(r => r.m * r.x) / total, y = a.Sum(r => r.m * r.y) / total, z = a.Sum(r => r.m * r.z) / total;
        var b = a.Where(r => r.type == "簧上").ToArray();
        double ms = b.Sum(r => r.m);
        Check(ms > 0 && length > 0, "部件清单需要簧上部件和轴距");
        double xs = b.Sum(r => r.m * r.x) / ms, ys = b.Sum(r => r.m * r.y) / ms, zs = b.Sum(r => r.m * r.z) / ms;
        return new(total, 1 - x / length, x, y, z, xs, b.Sum(r => r.m * (Sq(r.y - ys) + Sq(r.z - zs))) * 1e-6, b.Sum(r => r.m * (Sq(r.x - xs) + Sq(r.z - zs))) * 1e-6, a.Sum(r => r.m * (Sq(r.x - x) + Sq(r.y - y))) * 1e-6, a.Where(r => r.type == "前簧下").Sum(r => r.m) / 2, a.Where(r => r.type == "后簧下").Sum(r => r.m) / 2);
    }
}
public static class SuspensionArchitecture
{
    public static readonly string[] Names = ["纵置独立双簧", "横置独立双簧", "对置双簧 + Z-bar", "独立双簧 + Z-bar", "Heave / Roll 解耦"];
    public static string Axis(int i) => i < 2 ? "f" : "r";
    public static int Kind(Design d, int i) => Max(0, Array.IndexOf(Names, d.S(Axis(i) + "layout")));
    public static bool Modal(Design d, int i) => Kind(d, i) is 2 or 4;
    public static double Mult(Design d, int i) => Kind(d, i) == 4 ? 2 : 1;
    // 行程向量 s=Jz。共用主簧只响应两轮平均位移，侧倾弹簧响应半差。
    public static double[,] Matrix(Design d, int i, bool bar = true)
    {
        i &= 2;
        string ax = Axis(i);
        double t = d.N("t" + ax) / 1000;
        double[,] k = new double[2, 2];
        void Add(double stiffness, double x, double y)
        {
            k[0, 0] += stiffness * x * x;
            k[1, 1] += stiffness * y * y;
            k[1, 0] = k[0, 1] += stiffness * x * y;
        }
        if (Modal(d, i))
        {
            double r = d.N(Corners[i] + "r");
            int count = Kind(d, i) == 4 ? 1 : 2;
            Add(count * Rate(d, i) * Sq(r) * Mult(d, i), .5 / r, .5 / r);
            if (Kind(d, i) == 4)
            {
                double mr = d.N(ax + "rollMR");
                Add(1000 * d.N(ax + "rollK"), .5 / mr, -.5 / mr);
            }
        }
        else
        {
            Add(Rate(d, i), 1, 0);
            Add(Rate(d, i + 1), 0, 1);
        }
        if (bar)
            Add(d.N("b" + ax, 0) * 180 / PI, 1 / t, -1 / t);
        return k;
    }
    public static double Roll(Design d, int i, bool bar = true)
    {
        var k = Matrix(d, i, bar);
        return (k[0, 0] + k[1, 1] - 2 * k[0, 1]) * Sq(d.N("t" + Axis(i)) / 2000) * PI / 180;
    }
    public static double Link(Design d, int i)
    {
        string c = Axis(i);
        double t = d.Need("t" + c, "轮距") / 1000;
        double k = d.N("b" + c, 0) * 180 / PI / Sq(t);
        Check(k >= 0 && d.N(c + "rollC", 0) >= 0, "防倾杆刚度和侧倾阻尼不能为负");
        if (Kind(d, i) == 4)
            k += 1000 * d.Need(c + "rollK", "侧倾弹簧刚度") / Sq(2 * d.Need(c + "rollMR", "侧倾 MR"));
        Check(k >= 0 && (Kind(d, i) != 2 || k > 0), "对置主簧需设置正的 Z 杆刚度");
        return k;
    }
    public static double AxleForce(AxlePoint p, bool modal, double link, double x, double other, double v, double ov)
    {
        if (!modal)
            return p.Force(x, v) + link * (x - other);
        double heave = .5 * (x + other);
        return p.Elastic(heave).restoring + p.Damper((v + ov) / (2 * p.R)) / p.R + link * (x - other) + p.Stop * Max(0, x - p.Limit) + .5 * p.RollDamping * (v - ov);
    }
}
public static class DamperStudy
{
    public static double Equivalent(Design d, string c)
    {
        if (d.S(c + "damp") == "分段")
            return (d.N(c + "lc") + d.N(c + "lr")) / 2;
        if (d.S(c + "damp") != "台架曲线")
            return double.NaN;
        var f = d.Curve(c + "fv");
        Check(f[0][0] < 0 && f[^1][0] > 0 && f.All(x => x[0] * x[1] >= 0) && Abs(Interp(f, 0)) < 1e-5, "台架曲线须跨过原点，力与速度同号");
        double lim = Min(Min(-f[0][0], f[^1][0]), d.N("eqSpeed", 50));
        Check(lim > 0, "等效速度上限需为正");
        double num = 0, den = 0;
        for (int j = -50; j <= 50; j++)
        {
            double v = lim * j / 50;
            num += Interp(f, v) * v;
            den += v * v;
        }
        return 1000 * num / den;
    }
    public static double Ratio(Design d, int i)
    {
        string c = Corners[i];
        double cd = Equivalent(d, c);
        return double.IsFinite(cd) ? cd / (Mult(d, i) * Sq(d.N(c + "r")) * 2 * Sqrt(Rate(d, i) * Mass(d, i))) : d.N(c + "z");
    }
    static double Mult(Design d, int i) => SuspensionArchitecture.Mult(d, i);
    public static Table Scan(Design d, int i, RunControl ctl)
    {
        string c = Corners[i];
        double lo = d.N("zMin", .1), hi = d.N("zMax", 1.2), f0 = d.N("damperLow", .5), f1 = d.N("damperHigh", 35);
        Check(hi > lo && lo > 0 && f1 > f0 && f0 > 0, "检查阻尼比和扫频上下限");
        var s = d.Clone();
        s.Set(c + "damp", "线性");
        List<double[]> rows = [];
        for (int j = 0; j <= 44; j++)
        {
            ctl.Tick(j / 45d);
            double z = lo + (hi - lo) * j / 44;
            s.Set(c + "z", z.ToString("R"));
            var p = new AxlePoint(s, i);
            var a = p.Bode(f0, f1).Rows;
            rows.Add([z, p.Cw * Sq(p.R) * Mult(s, i), Rms(a.Select(r => r[5])), Rms(a.Select(r => r[3])), a.Max(r => r[4]), 0]);
        }
        foreach (var r in rows)
            r[5] = Enumerable.Range(2, 3).Average(k => r[k] / Max(1e-10, rows.Min(a => a[k])));
        var best = rows.MinBy(r => r[5])!;
        var band = rows.Where(r => r[5] <= 1.05 * best[5]).ToList();
        return new(["阻尼比 ζ", "减振器 N·s/m", "动载 N/mm", "加速度 m/s²/mm", "最大行程比", "相对代价"], rows, $"推荐 ζ {F(best[0])} · 5% 区间 {F(band.First()[0])} – {F(band.Last()[0])} · 对数频点等权，动载与加速度均方根、峰值行程归一化后等权");
    }
    public static string[] Models(Design d) => d.V.Keys.Where(k => k.StartsWith("damper:") && d.V[k] != "").Order().ToArray();
    public static Table Rank(Design d, int i, RunControl ctl)
    {
        bool simulate = d.S("rankSim") == "附加时域";
        var names = Models(d);
        Check(names.Length > 0, "请先保存厂家曲线");
        string c = Corners[i];
        double cd = 2 * d.Need(c + "z", "理想阻尼比") * Sqrt(Mass(d, i) * Rate(d, i)) * Sq(d.N(c + "r")) * Mult(d, i);
        var curves = names.Select(k => d.Curve(k)).ToList();
        double range = curves.Min(a => Min(-a[0][0], a[^1][0]));
        Check(range > 0, "各挡位需覆盖压缩和复原");
        List<double[]> rows = [];
        for (int j = 0; j < names.Length; j++)
        {
            ctl.Tick((double)j / names.Length);
            var s = d.Clone();
            s.Set(c + "fv", s.S(names[j]));
            s.Set(c + "damp", "台架曲线");
            var p = new AxlePoint(s, i);
            var r = p.Bode(d.N("damperLow", .5), d.N("damperHigh", 35)).Rows;
            double Err(int sign) => Rms(Enumerable.Range(1, 100).Select(n => { double v = sign * range * n / 100; return Interp(curves[j], v) - cd * v / 1000; }));
            double load = double.NaN, accel = double.NaN, stroke = double.NaN;
            if (simulate)
            {
                Check(s.N("amp", 0) != 0 || s.S("exc") is "随机路面" or "四轮轮迹", "请在垂向仿真页指定非零路面输入");
                s.Set("model", "2 DOF");
                var sample = new Dynamics(s, i).Run(new()
                {
                    Gate = ctl.Gate,
                    Cancel = ctl.Cancel
                }).Rows;
                load = Rms(sample.Select(v => v[6]));
                accel = Rms(sample.Select(v => v[2]));
                stroke = sample.Max(v => Abs(v[7]));
            }
            rows.Add([j + 1, Err(1), Err(-1), p.Z, Rms(r.Select(v => v[5])), Rms(r.Select(v => v[3])), 0, load, accel, stroke]);
        }
        foreach (var a in rows)
            a[6] = (simulate ? new[] { 1, 2, 7, 8 } : new[] { 1, 2, 4, 5 }).Average(k => a[k] / Max(1e-8, rows.Max(z => z[k])));
        return new(["编号", "压缩 RMSE N", "复原 RMSE N", "等效 ζ", "线性动载 N/mm", "线性加速度 m/s²/mm", "代价", "动载系数 RMS", "加速度 RMS m/s²", "峰值行程 mm"], rows.OrderBy(a => a[6]).ToList(), $"共同区间 ±{F(range)} mm/s · 力偏差和{(simulate ? "单角时域" : "线性扫频")}指标归一化等权。" + string.Join("    ", names.Select((n, k) => $"{k + 1} {n[7..]}")));
    }
}
