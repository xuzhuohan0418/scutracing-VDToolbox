using C = System.Numerics.Complex;
using MathNet.Numerics.IntegralTransforms;
namespace VD;

public static class Signals
{
    public static Table Series(Design d, string channel)
    {
        Check(d.Raw.ContainsKey("log"), "请先导入数据");
        var a = d.Raw["log"];
        int Col(string k) => Array.IndexOf(a[0], d.S("map" + k));
        int ti = Col("Time"), yi = Col(channel);
        Check(ti >= 0 && yi >= 0, "请映射时间和分析通道");
        double ts = d.N("scaleTime", 1), ys = d.N("scale" + channel, 1), offset = d.N("offset", 0);
        Check(ts > 0 && ys != 0 && double.IsFinite(ys + offset), "检查时间与通道换算系数");
        List<double[]> raw = [];
        int bad = 0;
        foreach (var r in a.Skip(1))
        {
            double t = Parse(r.ElementAtOrDefault(ti)) * ts, y = Parse(r.ElementAtOrDefault(yi)) * ys;
            if (!double.IsFinite(t + y))
            {
                bad++;
                continue;
            }
            Check(raw.Count == 0 || t > raw[^1][0], "时间必须严格递增");
            if (t >= d.N("from", double.MinValue) && t <= d.N("to", double.MaxValue))
                raw.Add([t, y]);
        }
        Check(raw.Count >= 5, "有效采样不足 5 行");
        double start = raw[0][0], dt = (raw[^1][0] - start) / (raw.Count - 1);
        int gaps = raw.Skip(1).Where((r, i) => r[0] - raw[i][0] > 1.5 * dt).Count();
        double cut = d.N("cut", 0);
        Check(cut >= 0 && cut < .5 / dt, "截止频率需低于 Nyquist 频率");
        int n = raw.Count;
        double[] v = new double[n];
        double alpha = cut == 0 ? 1 : 1 - Exp(-Tau * dt * cut);
        for (int i = 0; i < n; i++)
        {
            double y = Interp(raw, start + dt * i);
            v[i] = i == 0 ? y : v[i - 1] + alpha * (y - v[i - 1]);
        }
        for (int i = n - 2; i >= 0; i--)
            v[i] = v[i + 1] + alpha * (v[i] - v[i + 1]);
        var rows = Enumerable.Range(0, n).Select(i => new[] { i * dt + offset, v[i], (v[Min(n - 1, i + 1)] - v[Max(0, i - 1)]) / (i == 0 || i == n - 1 ? dt : 2 * dt) }).ToList();
        return new(["时间 s", channel, "变化率 /s"], rows, $"采样 {F(1 / dt)} Hz · 剔除非数值 {bad} 行 · 可疑时间间隙 {gaps} 处 · 等时插值 · 双向一阶低通 {F(cut)} Hz（0 关闭）");
    }
    public static Table Spectrum(Table a, int col)
    {
        int n = a.Rows.Count;
        double dt = a.Rows[1][0] - a.Rows[0][0], mean = a.Rows.Average(r => r[col]);
        var win = Enumerable.Range(0, n).Select(i => .5 - .5 * Cos(Tau * i / n)).ToArray();
        C[] z = a.Rows.Select((r, i) => new C((r[col] - mean) * win[i], 0)).ToArray();
        Fourier.Forward(z, FourierOptions.NoScaling);
        double s = win.Sum(), p = win.Sum(Sq);
        return new(["Hz", "幅值", "PSD /Hz"], Enumerable.Range(0, n / 2 + 1).Select(i =>
        {
            double k = i == 0 || 2 * i == n ? 1 : 2;
            return new[] { i / (dt * n), k * z[i].Magnitude / s, k * Sq(z[i].Magnitude) * dt / p };
        }).ToList(), "Hann 窗 · 去均值 · 单边功率谱");
    }
    public static Table Hist(Table a, double limit, double bin, double travel)
    {
        Check(limit > 0 && bin > 0, "请输入正阈值与组距");
        var r = a.Rows;
        double P(Func<double[], bool> f) => 100d * r.Count(f) / r.Count;
        return new(["速度 mm/s", "占比 %"], r.GroupBy(x => Floor(x[2] / bin)).OrderBy(g => g.Key).Select(g => new[] { (g.Key + .5) * bin, 100d * g.Count() / r.Count }).ToList(),
          $"低速 {F(P(x => Abs(x[2]) <= limit))}% · 压缩 {F(P(x => x[2] > 0))}% · 复原 {F(P(x => x[2] < 0))}% · 峰峰行程 {F(r.Max(x => x[1]) - r.Min(x => x[1]))} mm" + (travel > 0 ? $" · ≥ 限位占比 {F(P(x => x[1] >= travel))}%" : ""));
    }
    public static Table Overlay(Table a, int i, Table b, int j)
    {
        var rows = a.Rows.Where(r => r[0] >= b.Rows[0][0] && r[0] <= b.Rows[^1][0]).Select(r => new[] { r[0], r[i], Interp(b.Rows, r[0], j) }).ToList();
        Check(rows.Count >= 3, "对齐后重叠不足");
        double m = rows.Average(r => r[1]), n = rows.Average(r => r[2]);
        double corr = rows.Sum(r => (r[1] - m) * (r[2] - n)) / Sqrt(rows.Sum(r => Sq(r[1] - m)) * rows.Sum(r => Sq(r[2] - n)));
        return new(["时间 s", a.Head[i], "对照 " + b.Head[j]], rows, $"RMSE {F(Rms(rows.Select(r => r[1] - r[2])))} · Pearson {F(corr)} · 请确认物理量、符号与单位一致");
    }
}
public static class Search
{
    public static Dictionary<string, string> Vars = new()
    {
        ["前偏频"] = "Ff",
        ["后偏频"] = "Rf",
        ["前阻尼比"] = "Fz",
        ["后阻尼比"] = "Rz",
        ["前簧 N/mm"] = "Fk",
        ["后簧 N/mm"] = "Rk",
        ["前杆 N·m/°"] = "bf",
        ["后杆 N·m/°"] = "br",
        ["前低压"] = "Flc",
        ["后低压"] = "Rlc",
        ["前低复"] = "Flr",
        ["后低复"] = "Rlr",
        ["前高压"] = "Fhc",
        ["后高压"] = "Rhc",
        ["前高复"] = "Fhr",
        ["后高复"] = "Rhr"
    };
    public static string[] Goals = ["动载 RMS", "垂向 RMS", "俯仰加速度 RMS", "峰值侧倾 °", "行程峰值 mm", "最低离地 mm"];
    public static readonly string[] Studies = ["垂向 7 DOF", "稳态扫描", "瞬态 14 DOF"];
    public static string[] Objectives(int study) => study switch
    {
        1 => ["最大侧倾梯度 °/g", "最大不足转向绝对值 °/g", "最大利用率 %", "峰值侧倾 °", "行程峰值 mm", "最低离地 mm"],
        2 => ["质心侧偏峰值 °", "最大利用率 %", "最大侧倾速率 °/s", "峰值侧倾 °", "行程峰值 mm", "最低离地 mm"],
        _ => Goals
    };
    public static int Study(Design d) => Max(0, Array.IndexOf(Studies, d.S("scopeOpt")));
    public static void Apply(Design d, string name, double value)
    {
        string key = Vars[name], v = value.ToString("G17", CultureInfo.InvariantCulture);
        if (key[0] == 'b')
        {
            d.Set(key, v);
            return;
        }
        foreach (string c in Corners.Where(c => c[0] == key[0]))
        {
            string k = key[1..];
            d.Set(c + k, v);
            if (k == "f")
                d.Set(c + "mode", "正算");
            if (k == "k")
            {
                d.Set(c + "mode", "反算");
                d.Set(c + "unit", "N/mm");
            }
            if (k.Length == 2)
                d.Set(c + "damp", "分段");
        }
    }
    class Candidate(double x, double y)
    {
        public double X = x, Y = y, A, B, Distance; public int Rank, Count; public List<Candidate> Beats = []; public double[] Row = [];
        public bool BeatsPoint(Candidate c) => A <= c.A && B <= c.B && (A < c.A || B < c.B);
    }
    static List<Candidate> Rank(List<Candidate> all)
    {
        foreach (var p in all)
        {
            p.Beats.Clear();
            p.Count = 0;
            p.Distance = 0;
        }
        foreach (var p in all)
            foreach (var q in all)
                if (p.BeatsPoint(q))
                {
                    p.Beats.Add(q);
                    q.Count++;
                }
        var front = all.Where(p => p.Count == 0).ToList();
        int rank = 0;
        while (front.Any())
        {
            foreach (Func<Candidate, double> key in new Func<Candidate, double>[] { p => p.A, p => p.B })
            {
                var a = front.OrderBy(key).ToArray();
                double range = key(a[^1]) - key(a[0]);
                a[0].Distance = a[^1].Distance = double.PositiveInfinity;
                if (range > 0)
                    for (int i = 1; i < a.Length - 1; i++)
                        a[i].Distance += (key(a[i + 1]) - key(a[i - 1])) / range;
            }
            var next = new List<Candidate>();
            foreach (var p in front)
            {
                p.Rank = rank;
                foreach (var q in p.Beats)
                    if (--q.Count == 0)
                        next.Add(q);
            }
            rank++;
            front = next;
        }
        return all.OrderBy(p => p.Rank).ThenByDescending(p => p.Distance).ToList();
    }
    public static Table Run(Design d, RunControl ctrl)
    {
        string mode = d.S("method", "单变量"), x = d.S("var1", Vars.Keys.First()), y = d.S("var2", Vars.Keys.ElementAt(1));
        bool two = mode != "单变量", ga = mode == "NSGA-II";
        int study = Study(d);
        var goals = Objectives(study);
        int n = (int)d.N("num", 8), gen = (int)d.N("gen", 5), i = Array.IndexOf(goals, d.S("goal1", goals[0])), j = Array.IndexOf(goals, d.S("goal2", goals[1]));
        Check(i >= 0 && j >= 0, "请检查目标是否属于当前工况");
        double lo = d.N("xlo"), hi = d.N("xhi"), l = two ? d.N("ylo") : 0, h = two ? d.N("yhi") : 0;
        Check(n >= 3 && n <= 50 && gen >= 1 && gen <= 50 && hi > lo && lo > 0 && (!two || (h > l && l > 0 && x != y)) && i != j, "检查变量、正范围、目标与点数 (3–50)");
        Check(study != 0 || d.S("model", "7") is "7" or "7 DOF", "多指标扫描使用 7 自由度，请在时域页切换");
        Check(!two || !(Vars[x][0] == Vars[y][0] && new[] { "fk", "kf" }.Contains(Vars[x][1..] + Vars[y][1..])), "同轴偏频与主簧刚度不能同时指定");
        if (i == 5 || j == 5 || d.S("minclear") != "")
            d.Need("clear", "离地间隙");
        foreach (string name in two ? new[] { x, y } : new[] { x })
        {
            string key = Vars[name];
            if (key[0] == 'b')
                continue;
            Check(study != 1 || key[1..] is "f" or "k", "稳态扫描请选主簧、偏频或防倾杆，阻尼不参与静平衡");
            foreach (string c in Corners.Where(c => c[0] == key[0]))
            {
                if (key.Length == 3)
                    Check(d.S(c + "damp") == "分段", c + " 请选择分段阻尼");
                if (key.EndsWith("z"))
                    Check(d.S(c + "damp", "线性") == "线性", c + " 目标阻尼比扫描需线性模型");
            }
        }
        var rng = new Random((int)d.N("searchSeed", 1));
        List<Candidate> archive = [];
        int steps = 0;
        Candidate Eval(double u, double v)
        {
            ctrl.Tick(steps++ / (double)(ga ? n * gen : two ? n * n : n));
            var p = new Candidate(u, v);
            var s = d.Clone();
            Apply(s, x, u);
            if (two)
                Apply(s, y, v);
            var work = new RunControl { Gate = ctrl.Gate, Cancel = ctrl.Cancel };
            double[] metrics;
            double maxload;
            bool complete = true;
            if (study == 0)
            {
                var r = new Dynamics(s).Run(work).Rows;
                metrics = [Rms(r.Select(z => z[6])), Rms(r.Select(z => z[2])), Rms(r.Select(z => z[5])), r.Max(z => Abs(z[4])), r.Max(z => z[7]), r.Min(z => z[8])];
                maxload = r.Max(z => new[] { z[10], z[14], z[18], z[22] }.Max());
            }
            else if (study == 1)
            {
                var r = new Handling(s).Trim(s.S("trim", "定半径升速") == "定半径升速", work).Rows;
                complete = r.Count == 61;
                metrics = [r.Max(z => Abs(z[7])), r.Select(z => Abs(z[5])).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Max(), r.Max(z => z[9]), r.Max(z => Abs(z[6])), r.Max(z => z[22]), r.Min(z => z[23])];
                maxload = r.Max(z => z.Skip(10).Take(4).Max());
            }
            else
            {
                var t = new Handling(s, true).Run(true, work);
                var r = t.Rows;
                complete = !t.Note.Contains("终止") && !t.Note.Contains("越出") && r.All(z => z.Skip(14).Take(4).Min() > 0);
                metrics = [r.Max(z => Abs(z[7])), r.Max(z => z.Skip(26).Take(4).Max()), r.Max(z => Abs(z[12])), r.Max(z => Abs(z[10])), r.Max(z => z.Skip(30).Take(4).Max(Abs)), r.Min(z => z[38])];
                maxload = r.Max(z => z.Skip(14).Take(4).Max());
            }
            bool ok = complete && metrics.All(double.IsFinite) && metrics[4] <= d.N("maxtravel", double.MaxValue) && metrics[5] >= d.N("minclear", double.MinValue) && maxload <= d.N("maxload", double.MaxValue);
            double Score(int k) => ok ? (k == 5 ? -1 : 1) * metrics[k] : 1e40;
            p.A = Score(i);
            p.B = Score(j);
            p.Row = [u, v, .. metrics, ok ? 1 : 0, 0];
            archive.Add(p);
            return p;
        }
        if (!ga)
        {
            for (int u = 0; u < n; u++)
                for (int v = 0; v < (two ? n : 1); v++)
                    Eval(lo + (hi - lo) * u / (n - 1), l + (h - l) * v / (n - 1));
        }
        else
        {
            double R() => rng.NextDouble();
            var pop = Rank(Enumerable.Range(0, n).Select(_ => Eval(lo + R() * (hi - lo), l + R() * (h - l))).ToList());
            for (int g = 1; g < gen; g++)
            {
                Candidate Pick() => pop[Min(rng.Next(n), rng.Next(n))];
                double Mix(double a, double b, double min, double max) => Clamp(a + (b - a) * (1.4 * R() - .2) + (R() < .25 ? .3 * (max - min) * (R() - .5) : 0), min, max);
                var kids = new List<Candidate>();
                for (int k = 0; k < n; k++)
                {
                    var a = Pick();
                    var b = Pick();
                    kids.Add(Eval(Mix(a.X, b.X, lo, hi), Mix(a.Y, b.Y, l, h)));
                }
                pop = Rank([.. pop, .. kids]).Take(n).ToList();
            }
        }
        var valid = archive.Where(p => p.Row[8] > 0).ToList();
        foreach (var p in valid)
            if (!valid.Any(q => q.BeatsPoint(p)))
                p.Row[9] = 1;
        return new([x, two ? y : "固定", .. goals, "可行", "前沿"], archive.Select(p => p.Row).ToList(), $"{Studies[study]} · {mode} · 可行 {valid.Count}/{steps} · 目标 {goals[i]} / {goals[j]} · 离地越大越好，其余越小越好");
    }
}
