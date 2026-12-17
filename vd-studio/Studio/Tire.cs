namespace VD;

public readonly record struct Contact(double Fx, double Fy, double Mz, double Usage);
public sealed class Tire
{
    public const double Deg = PI / 180;
    public readonly string Label;
    public readonly double Gamma, MinZ = 0, MaxZ = double.PositiveInfinity, AMin = -PI / 2, AMax = PI / 2, KMin = -2, KMax = 2;
    public readonly bool Combined, Align, HasX = true, HasY = true;
    public bool Outside;
    readonly double mu, ca, ck, load, exp, trail, pressure;
    readonly Dictionary<string, double> coeff = new();
    readonly int version;
    readonly bool camberData;
    readonly double[][]? axes;
    readonly Dictionary<(double, double, double, double), double[]> grid = new();
    readonly double[]? scales;
    double P(string k, double def = 0) => coeff.GetValueOrDefault(k, def);
    double L(string k) => P(k, 1);
    public static string[] Modes = ["简化模型", "力表", "Pacejka .tir"];
    public Tire(Design d, int axle)
    {
        string s = axle == 0 ? "FT" : "RT";
        Gamma = d.S(s + "mode", Modes[0]) == Modes[0] ? 0 : d.N(s + "camber", 0) * Deg;
        Check(double.IsFinite(Gamma), "外倾角无效");
        string mode = d.S(s + "mode", Modes[0]);
        Label = mode;
        if (mode == Modes[0])
        {
            mu = d.Need(s + "mu", "峰值附着系数");
            ca = d.Need(s + "ca", "单胎侧偏刚度");
            ck = d.Need(s + "cx", "纵滑刚度");
            load = d.Need(s + "ref", "参考法向载荷");
            exp = d.N(s + "exp", 0);
            trail = d.N(s + "trail") / 1000;
            Check(exp >= 0 && exp < 1 && Gamma == 0, "简化模型需载荷指数 0–1（不含 1），不支持外倾角");
            Combined = true;
            Align = double.IsFinite(trail);
            return;
        }
        if (mode == Modes[1])
        {
            // 规则多维网格：Fz、侧偏角、滑移率、外倾角、Fx、Fy、Mz
            var rows = d.S(s + "grid").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t').Select(Parse).ToArray()).ToArray();
            Check(rows.Length >= 2 && rows.All(r => r.Length == 7 && r.Take(4).All(double.IsFinite) && r[0] > 0), "力表按模板填写，前四列必填");
            axes = Enumerable.Range(0, 4).Select(i => rows.Select(r => r[i]).Distinct().Order().ToArray()).ToArray();
            Check(axes.Aggregate(1d, (x, a) => x * a.Length) == rows.Length, "力表不是完整规则网格，请排除缺失或重复工况");
            foreach (var r in rows)
                Check(grid.TryAdd((r[0], r[1], r[2], r[3]), r), "力表有重复工况");
            HasX = rows.All(r => double.IsFinite(r[4]));
            HasY = rows.All(r => double.IsFinite(r[5]));
            Align = rows.All(r => double.IsFinite(r[6]));
            Check(HasX || HasY, "缺少完整的 Fx 或 Fy 列");
            MinZ = axes[0][0];
            MaxZ = axes[0][^1];
            AMin = axes[1][0] * Deg;
            AMax = axes[1][^1] * Deg;
            KMin = axes[2][0];
            KMax = axes[2][^1];
            Combined = HasX && HasY && AMin < 0 && AMax > 0 && KMin < 0 && KMax > 0;
            scales = axes[0].Select(z => rows.Where(r => r[0] == z).Max(r => Sqrt(Sq(HasX ? r[4] : 0) + Sq(HasY ? r[5] : 0)))).ToArray();
            Check(Gamma / Deg >= axes[3][0] - 1e-9 && Gamma / Deg <= axes[3][^1] + 1e-9, "外倾角不在力表内");
            return;
        }
        foreach (string line in d.S(s + "tir").Split('\n'))
        {
            var parts = line.Split('$', '!', '#')[0].Split('=', 2);
            if (parts.Length != 2)
                continue;
            string k = parts[0].Trim().ToUpperInvariant(), v = parts[1].Trim().Trim('\'', '"').ToUpperInvariant();
            Check(k switch
            {
                "LENGTH" => v is "METER" or "METRE" or "M",
                "FORCE" => v is "NEWTON" or "N",
                "ANGLE" => v is "RADIAN" or "RAD",
                "PRESSURE" => v is "PASCAL" or "PA",
                _ => true
            }, "TIR 仅接受 SI 单位制，检查 " + k);
            double value = Parse(v.Replace('D', 'E'));
            if (double.IsFinite(value))
                coeff[k] = value;
        }
        version = P("FITTYP") switch
        {
            6 or 21 => 52,
            61 => 61,
            62 => 62,
            _ => throw new ArgumentException("FITTYP 需为 6、21、61 或 62")
        };
        Label = "MF " + (version / 10d).ToString("0.0") + " · 稳态子集";
        camberData = new[] { "PDY3", "PKY3", "PKY5", "PKY6", "PKY7", "PHY3", "PVY3", "PVY4", "PEY4", "PEY5" }.Any(k => P(k) != 0);
        load = P("FNOMIN") * L("LFZO");
        Check(load > 0, "缺少有效 FNOMIN");
        HasX = new[] { "PCX1", "PDX1", "PKX1" }.All(k => P(k) != 0);
        HasY = new[] { "PCY1", "PDY1", "PKY1", "PKY2" }.All(k => P(k) != 0) && (version == 52 || P("PKY4") != 0);
        Check(HasX || HasY, "TIR 不含可用的轮胎力系数");
        Combined = HasX && HasY && new[] { "RBX1", "RCX1", "RBY1", "RCY1" }.All(k => P(k) != 0);
        Align = HasY && new[] { "QBZ1", "QCZ1", "QDZ1", "UNLOADED_RADIUS" }.All(k => P(k) != 0);
        MinZ = P("FZMIN");
        MaxZ = P("FZMAX", MaxZ);
        AMin = P("ALPMIN", AMin);
        AMax = P("ALPMAX", AMax);
        KMin = P("KPUMIN", KMin);
        KMax = P("KPUMAX", KMax);
        double p0 = P("NOMPRES"), pin = d.N(s + "psi", P("INFLPRES", p0) / 1000) * 1000;
        Check(pin >= P("PRESMIN") && pin <= P("PRESMAX", double.MaxValue) && Gamma >= P("CAMMIN", -1) && Gamma <= P("CAMMAX", 1), "胎压或外倾超出 TIR 范围");
        if (d.S(s + "psi") != "")
            Check(p0 > 0 && pin > 0 && coeff.Keys.Any(key => key.StartsWith("PPX") || key.StartsWith("PPY")), "胎压修正需要 NOMPRES、正胎压与 PPX 或 PPY 参数");
        pressure = version != 52 && p0 > 0 ? (pin - p0) / p0 : 0;
        Check(version != 52 || d.S(s + "psi") == "", "MF 5.2 不支持胎压修正");
    }
    public Contact Force(double z, double a, double k, double? camber = null)
    {
        if (z <= 0)
            return new(0, 0, Align ? 0 : double.NaN, 0);
        double g = camber ?? Gamma;
        bool outside = z < MinZ || z > MaxZ || a < AMin || a > AMax || k < KMin || k > KMax;
        Outside |= outside || version > 0 && (g < P("CAMMIN", -1) || g > P("CAMMAX", 1));
        if (axes != null)
            return Lookup(z, a / Deg, k, g / Deg);
        if (version > 0)
            return Magic(z, a, k, g);
        double ratio = z / load, peak = z * mu * Pow(ratio, -exp);
        double x = ck * ratio * k, y = ca * ratio * a, q = Sqrt(x * x + y * y) / peak, s = q < 1e-10 ? 1 : Tanh(q) / q;
        return new(x * s, y * s, -trail * y * s, Tanh(q));
    }
    Contact Lookup(double z, double alpha, double k, double g)
    {
        Span<double> x = stackalloc double[] { z, alpha, k, g };
        Span<int> ix = stackalloc int[4];
        Span<double> frac = stackalloc double[4];
        for (int i = 0; i < 4; i++)
        {
            var r = axes![i];
            if (x[i] < r[0] - 1e-8 || x[i] > r[^1] + 1e-8)
                Outside = true;
            if (r.Length == 1)
            {
                frac[i] = 0;
                ix[i] = 0;
                continue;
            }
            int j = Array.BinarySearch(r, x[i]);
            j = Clamp(j < 0 ? ~j - 1 : j, 0, r.Length - 2);
            ix[i] = j;
            frac[i] = Clamp((x[i] - r[j]) / (r[j + 1] - r[j]), 0, 1);
        }
        double fx = 0, fy = 0, m = 0, peak = 0;
        for (int mask = 0; mask < 16; mask++)
        {
            double w = 1;
            for (int i = 0; i < 4; i++)
            {
                int b = mask >> i & 1;
                w *= b == 1 ? frac[i] : 1 - frac[i];
                if (w == 0)
                    break;
                x[i] = axes![i][ix[i] + b];
            }
            if (w == 0)
                continue;
            var r = grid[(x[0], x[1], x[2], x[3])];
            fx += r[4] * w;
            fy += r[5] * w;
            m += r[6] * w;
            peak += scales![ix[0] + (mask & 1)] * w;
        }
        return new(fx, fy, m, Sqrt(Sq(HasX ? fx : 0) + Sq(HasY ? fy : 0)) / Max(peak, 1e-9));
    }
    // MF-Tyre steady-state, turn slip = 0。内部约定正侧偏产生正左向力。
    static double MF(double x, double b, double c, double e) => c * Atan(b * x - Min(1, e) * (b * x - Atan(b * x)));
    Contact Magic(double z, double angle, double k, double gamma)
    {
        bool old = version == 52;
        double df = z / load - 1, p = pressure, g = old ? gamma : Sin(gamma), a = angle * Sign(P("PKY1", 1));
        double fx = double.NaN, fy = double.NaN, mz = double.NaN, dx = 0, dy = 0;
        if (HasX)
        {
            double cx = P("PCX1") * L("LCX"), sx = k + (P("PHX1") + P("PHX2") * df) * L("LHX");
            dx = z * (P("PDX1") + P("PDX2") * df) * (1 - P("PDX3") * g * g) * (1 + P("PPX3") * p + P("PPX4") * p * p) * L("LMUX");
            double kx = z * (P("PKX1") + P("PKX2") * df) * Exp(P("PKX3") * df) * (1 + P("PPX1") * p + P("PPX2") * p * p) * L("LKX");
            double ex = (P("PEX1") + P("PEX2") * df + P("PEX3") * df * df) * (1 - P("PEX4") * Sign(sx)) * L("LEX");
            fx = dx * Sin(MF(sx, kx / (cx * dx + 1e-10), cx, ex)) + z * (P("PVX1") + P("PVX2") * df) * L("LVX") * L("LMUX");
            if (a != 0 && Combined)
            {
                double b = (P("RBX1") + P("RBX3") * g * g) * Cos(Atan(P("RBX2") * k)) * L("LXAL"), h = P("RHX1"), c = P("RCX1"), e = P("REX1") + P("REX2") * df;
                fx *= Cos(MF(a + h, b, c, e)) / Cos(MF(h, b, c, e));
            }
        }
        if (HasY)
        {
            double cy = P("PCY1") * L("LCY");
            dy = z * (P("PDY1") + P("PDY2") * df) * (1 - P("PDY3") * g * g) * (1 + P("PPY3") * p + P("PPY4") * p * p) * L("LMUY");
            double ky = load * P("PKY1") * Sin((old ? 2 : P("PKY4")) * Atan(z / (load * (P("PKY2") + (old ? 0 : P("PKY5") * g * g)) * (1 + P("PPY2") * p)))) * (1 - P("PKY3") * Abs(g)) * (1 + P("PPY1") * p) * L("LKY");
            double svg = z * (P("PVY3") + P("PVY4") * df) * g * L(old ? "LGAY" : "LKYC") * L("LMUY");
            double sv = z * (P("PVY1") + P("PVY2") * df) * L("LVY") * L("LMUY") + svg;
            double sh = (P("PHY1") + P("PHY2") * df) * L("LHY") + (old ? P("PHY3") * g * L("LGAY") : (z * (P("PKY6") + P("PKY7") * df) * (1 + P("PPY5") * p) * L("LKYC") * g - svg) / (ky + 1e-10));
            double ey = (P("PEY1") + P("PEY2") * df) * (1 + P("PEY5") * g * g - (P("PEY3") + P("PEY4") * g) * Sign(a + sh)) * L("LEY");
            double by = ky / (cy * dy + 1e-10);
            fy = dy * Sin(MF(a + sh, by, cy, ey)) + sv;
            if (k != 0 && Combined)
            {
                double b = (P("RBY1") + P("RBY4") * g * g) * Cos(Atan(P("RBY2") * (a - P("RBY3")))) * L("LYKA");
                double h = P("RHY1") + P("RHY2") * df, c = P("RCY1"), e = P("REY1") + P("REY2") * df;
                fy = fy * Cos(MF(k + h, b, c, e)) / Cos(MF(h, b, c, e)) + dy * (P("RVY1") + P("RVY2") * df + P("RVY3") * g) * Cos(Atan(P("RVY4") * a)) * Sin(P("RVY5") * Atan(P("RVY6") * k)) * L("LVYKA");
            }
            if (Align && Abs(k) < 1e-9)
            {
                double r = P("UNLOADED_RADIUS"), at = a + P("QHZ1") + P("QHZ2") * df + (P("QHZ3") + P("QHZ4") * df) * g;
                double bt = (P("QBZ1") + P("QBZ2") * df + P("QBZ3") * df * df) * (1 + P("QBZ4") * g + P("QBZ5") * Abs(g)) * L("LKY") / L("LMUY");
                double ct = P("QCZ1"), dt = z * r / load * (P("QDZ1") + P("QDZ2") * df) * (1 + P("QDZ3") * g + P("QDZ4") * g * g) * L("LTR");
                double et = (P("QEZ1") + P("QEZ2") * df + P("QEZ3") * df * df) * (1 + (P("QEZ4") + P("QEZ5") * g) * 2 / PI * Atan(bt * ct * at));
                double br = P("QBZ9") * L("LKY") / L("LMUY") + P("QBZ10") * by * cy;
                double dr = z * r * ((P("QDZ6") + P("QDZ7") * df) * L("LRES") + (P("QDZ8") + P("QDZ9") * df) * g) * L("LMUY");
                mz = Cos(a) * (-dt * Cos(MF(at, bt, ct, et)) * fy + dr * Cos(Atan(br * (a + sh + sv / (ky + 1e-10)))));
            }
        }
        if (!Combined && Abs(k * a) > 1e-10)
            return new(double.NaN, double.NaN, double.NaN, double.NaN);
        return new(fx, fy, mz, Sqrt((HasX ? Sq(fx / Max(Abs(dx), 1e-6)) : 0) + (HasY ? Sq(fy / Max(Abs(dy), 1e-6)) : 0)));
    }
    public double Slope(double z) => (Force(z, .0001, 0).Fy - Force(z, -.0001, 0).Fy) / .0002;
    public Table Explore(double z, int metric, double sweep, double span)
    {
        Check(z > 0 && sweep > 0 && span > 0, "输入法向载荷和扫描范围");
        Check(metric != 2 || Align, "无回正力矩数据或纯滑移力矩参数");
        Check(metric != 1 || HasX, "缺少纵向力");
        Check(metric is 1 or 6 || HasY, "缺少侧向力");
        Check(metric != 5 || axes != null && axes[3].Length > 1 || camberData, "没有外倾角变化数据");
        Check(metric != 6 || Combined, "缺少联合滑移数据");
        string[][] labels = [["侧偏角 °", "Fy N"], ["滑移率 %", "Fx N"], ["侧偏角 °", "Mz N·m"], ["Fz N", "侧偏刚度 N/rad"], ["Fz N", "峰值 μy", "最佳 |α| °"], ["外倾 °", "Fy N"], ["Fx N", "Fy N"]];
        List<double[]> rows = [];
        for (int i = 0; i <= 120; i++)
        {
            double x = i / 60d - 1, alpha = sweep * Deg, slip = span / 100, fz = z * (1 + .75 * x);
            switch (metric)
            {
                case 0:
                    rows.Add([sweep * x, Force(z, x * alpha, 0).Fy]);
                    break;
                case 1:
                    rows.Add([span * x, Force(z, 0, x * slip).Fx]);
                    break;
                case 2:
                    rows.Add([sweep * x, Force(z, x * alpha, 0).Mz]);
                    break;
                case 3:
                    rows.Add([fz, Slope(fz)]);
                    break;
                case 4:
                    var best = Enumerable.Range(0, 81).Select(j => sweep * j / 80).Select(b => (b, v: Abs(Force(fz, b * Deg, 0).Fy))).MaxBy(q => q.v);
                    rows.Add([fz, best.v / fz, best.b]);
                    break;
                case 5:
                    rows.Add([x * 6, Force(z, alpha / 2, 0, x * 6 * Deg).Fy]);
                    break;
                case 6:
                    var p = Force(z, alpha * Sin(PI * x), slip * Cos(PI * x));
                    rows.Add([p.Fx, p.Fy]);
                    break;
            }
        }
        Check(rows.All(r => r.All(double.IsFinite)), "轮胎力无效，请检查系数与范围");
        return new(labels[metric], rows, Label + (Outside ? " · 超出标称域，力表按边界取值，公式外推，仅供排查" : " · 载荷 " + F(z) + " N"));
    }
}
