global using System.IO;
global using System.Globalization;
global using static System.Math;
global using static VD.Calc;
using System.IO.Compression;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
namespace VD;

public class Project : ObservableObject
{
    static readonly JsonSerializerOptions Json = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public int Version { get; set; } = 3;
    public string Name { get; set; } = "未命名赛车";
    public int Active
    {
        get; set;
    }
    public List<Design> Cases { get; set; } = [new()];
    public List<string[]> Parts { get; set; } = [];
    public Dictionary<string, string> Maps { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public Design D => Cases[Active];
    public void Save(string file)
    {
        string temp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var z = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                using var s = z.CreateEntry("project.json", CompressionLevel.Fastest).Open();
                JsonSerializer.Serialize(s, this, Json);
            }
            using (var check = ZipFile.OpenRead(temp))
                Check(check.GetEntry("project.json")!.Length < 512L * 1024 * 1024, "工程数据超过 512 MiB，请分开保存采样与仿真，原文件未改变。");
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static Project Load(string file)
    {
        using var z = ZipFile.OpenRead(file);
        var e = z.GetEntry("project.json") ?? throw new InvalidDataException("缺少工程数据");
        Check(e.Length < 512L * 1024 * 1024, "工程解压后超过 512 MB");
        using var s = e.Open();
        var p = JsonSerializer.Deserialize<Project>(s, Json)!;
        Check(p.Version is 1 or 2 or 3 && p.Active >= 0 && p.Active < p.Cases.Count && p.Parts.All(r => r.Length >= 4) && p.Cases.All(d => d.Results.Values.All(t => t.Head.Length >= 2 && t.Rows.All(r => r.Length == t.Head.Length))), "工程版本或数据结构不兼容");
        if (p.Version == 1)
        {
            foreach (var d in p.Cases)
            {
                d.V["massMode"] = "四轮秤";
                d.Revision++;
                foreach (var key in d.Results.Keys.ToList())
                    d.Results[key] = d.Results[key] with
                    {
                        Revision = -1
                    };
            }
            p.Version = 2;
        }
        if (p.Version == 2)
        {
            foreach (var design in p.Cases)
            {
                MigrateConditions(design.V);
                foreach (string key in design.Results.Keys.ToArray())
                {
                    var result = design.Results[key];
                    if (result.Input != null)
                    {
                        var snapshot = new Dictionary<string, string>(result.Input);
                        MigrateConditions(snapshot);
                        result = result with { Input = snapshot };
                    }
                    // 旧数据无法确认静载半径是否也代表有效滚动半径。
                    if (key == "瞬态" && (result.Input ?? design.V).GetValueOrDefault("handlingModel") == "14 DOF")
                        result = result with { Revision = -1 };
                    design.Results[key] = result;
                }
            }
            p.Version = 3;
        }
        return p;
    }

    static void MigrateConditions(Dictionary<string, string> values)
    {
        void Copy(string original, params string[] destinations)
        {
            if (!values.TryGetValue(original, out string? value))
                return;
            foreach (string destination in destinations)
                values.TryAdd(destination, value);
        }

        Copy("speed", "previewSpeed", "verticalSpeed", "steadySpeed", "transientSpeed");
        Copy("ax", "previewAx", "verticalAx");
        Copy("ay", "previewAy", "verticalAy");
        Copy("angle", "steadyAngle", "transientAngle");
        Copy("seed", "roadSeed", "searchSeed");
        Copy("low", "frequencyLow", "damperLow");
        Copy("high", "frequencyHigh", "damperHigh");
    }
}
public record Table(string[] Head, List<double[]> Rows, string Note = "", int Revision = 0, Dictionary<string, string>? Input = null);
public class Design
{
    public string Name { get; set; } = "基准方案";
    public int Revision
    {
        get; set;
    }
    public Dictionary<string, string> V { get; set; } = [];
    public Dictionary<string, Table> Results { get; set; } = [];
    public Dictionary<string, string[][]> Raw { get; set; } = [];
    public Design Clone() => new() { Name = Name, V = new(V), Revision = Revision, Raw = new(Raw), Results = new(Results) };
    public string S(string key, string def = "")
    {
        if (key.Length > 2 && key[0] is 'F' or 'R' && key[1] == 'R' && Mirror(key[2..]) && Symmetric)
            key = key[0] + "L" + key[2..];
        return V.GetValueOrDefault(key, def);
    }
    public bool Symmetric => S("massMode", V.ContainsKey("FLw") ? "四轮秤" : "轴荷设计") != "四轮秤";
    public double N(string key, double def = double.NaN)
    {
        if (Symmetric)
        {
            if (key is "FLw" or "FRw" or "RLw" or "RRw")
            {
                var m = Balance.From(this);
                return m.Total * (key[0] == 'F' ? m.Front : 1 - m.Front) / 2;
            }
            if (S("massMode") == "部件清单")
            {
                if (key is "FLu" or "FRu" or "RLu" or "RRu")
                    return key[0] == 'F' ? Balance.From(this).FrontU : Balance.From(this).RearU;
                if (key == "h")
                    return Balance.From(this).Z;
            }
            if (key == "cg")
                return Balance.From(this).SprungX;
            if (key.Length > 2 && key[0] is 'F' or 'R' && key[1] == 'R' && Mirror(key[2..]))
                key = key[0] + "L" + key[2..];
        }
        return RawNumber(key, def);
    }
    static bool Mirror(string key) => "u kt ct r f k unit z mode cd damp lc lr hc hr knee fv pre free solid travel stop motion".Split().Contains(key);
    public double RawNumber(string key, double def = double.NaN) => string.IsNullOrWhiteSpace(S(key)) ? def : Parse(S(key));
    public double Need(string key, string label = "", bool positive = true)
    {
        double n = N(key);
        Check(double.IsFinite(n) && (!positive || n > 0), "请填入" + (positive ? "正值 · " : " · ") + (label == "" ? key : label));
        return n;
    }
    public void Set(string key, string val)
    {
        if (key.Length > 2 && key[0] is 'F' or 'R' && key[1] == 'R' && Mirror(key[2..]) && Symmetric)
            key = key[0] + "L" + key[2..];
        if (S(key) != val)
        {
            V[key] = val;
            Revision++;
        }
    }
    public bool Current(string key, Table t)
    {
        if (t.Revision < 0)
            return false;
        if (t.Revision == Revision)
            return true;
        if (t.Input == null || key == "标定")
            return false;
        bool Relevant(string k)
        {
            if (key.StartsWith("计分"))
                return k.StartsWith("score" + Array.IndexOf(Events.Names, key[2..]));
            if (k.StartsWith("score"))
                return false;
            if (k == "source" || k == "template" || k is "scope" or "animate" || k.StartsWith("map") || k.StartsWith("scale"))
                return false;
            if (key.StartsWith("运动学 ") || key.EndsWith("轴运动学"))
                return k is "range" or "rack" or "loaded" or "steerRange" or "L" or "h" or "brakeShare" or "driveShare" or "bump" or "partsMass" or "massMode" || k.EndsWith("mount") || k.Length > 3 && k[2] == 'p' && char.IsDigit(k[3]);
            if (k == "wheelCapacity")
                return key != "八字绕环" && Events.Names.Contains(key) && S("evCapacityMode") == "整车轮端能力表";
            if (k.StartsWith("preview", StringComparison.Ordinal))
                return false;
            if (k.StartsWith("steady", StringComparison.Ordinal) || k is "trim" or "turnR" or "vmin")
                return key is "稳态" or "优化" or "操稳互查";
            if (k.StartsWith("transient", StringComparison.Ordinal) || k == "rollingRadius")
                return key is "瞬态" or "优化" or "操稳互查";
            if (k.StartsWith("vertical", StringComparison.Ordinal) || k == "roadSeed")
                return key is "时域" or "优化" || key.StartsWith("挡位对比");
            if (k.StartsWith("frequency", StringComparison.Ordinal))
                return key.StartsWith("频响") || key.StartsWith("质量敏感");
            if (k is "damperLow" or "damperHigh")
                return key.StartsWith("理想阻尼") || key.StartsWith("挡位对比");
            if (k == "rankSim")
                return key.StartsWith("挡位对比");
            if (k == "searchSeed")
                return key == "优化";
            if (k.StartsWith("ev") && k != "event")
            {
                if (!Events.Names.Contains(key))
                    return false;
                if (k is "evRight" or "evLeft")
                    return key == "八字绕环";
                if (k == "evCross")
                    return key == "高速避障";
                if (k == "evLength")
                    return key == "直线加速";
                if (k is "evEnd" or "evLaps" or "evEff" or "evAux" or "evEnergy" or "evRegen")
                    return key == "耐久测试";
                if (key == "八字绕环")
                    return k is "evCap" or "evLat";
            }
            if (key == "优化")
                return true;
            if (k is "var1" or "var2" or "method" or "xlo" or "xhi" or "ylo" or "yhi" or "num" or "gen" or "scopeOpt" or "goal1" or "goal2")
                return false;
            if (!key.StartsWith("轮胎") && key != "瞬态" && key != "稳态" && key != "操稳互查" && (k.StartsWith("FT") || k.StartsWith("RT") || k is "angle" or "event" or "steering" or "maneuverTime" or "manStep"))
                return false;
            return true;
        }
        return t.Input.Keys.Union(V.Keys).Where(Relevant).All(k => V.GetValueOrDefault(k, "") == t.Input.GetValueOrDefault(k, ""));
    }
    // 切回四轮秤时保留已有实测值，仅在首次切换时用对称轴荷初始化。
    public void MassMode(string mode)
    {
        if (mode == "四轮秤" && Symmetric && !Corners.Any(c => V.ContainsKey(c + "w")))
        {
            var pairs = Corners.SelectMany(c => "w u kt ct f z r k mode unit damp fv lc lr hc hr knee travel stop cd pre free solid motion".Split()
                .Select(k => (key: c + k, v: k == "w" || k == "u" ? N(c + k).ToString("R") : S(c + k)))).ToList();
            Set("massMode", mode);
            foreach (var pair in pairs)
                if (pair.v != "NaN" && pair.v != "")
                    Set(pair.key, pair.v);
        }
        else
            Set("massMode", mode);
    }
    public void Record(string key, Table t) => Results[key] = t with { Revision = Revision, Input = new(V) };
    public double[][] Curve(string key, int width = 2)
    {
        var a = S(key).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
         .Select(line => line.Split([' ', '\t', ',', '，', ';'], StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray()).ToArray();
        Check(a.Length >= 2 && a.All(r => r.Length == width && r.All(double.IsFinite)) && a.Skip(1).Select((r, i) => r[0] > a[i][0]).All(x => x), $"{key} 需要至少两行、每行 {width} 列，首列严格递增");
        return a;
    }
}
public record Item(string Label, double Value, string Unit, string Detail);
public static class Calc
{
    public static readonly string[] Corners = ["FL", "FR", "RL", "RR"], CN = ["左前", "右前", "左后", "右后"];
    public const double G = 9.80665, Lb = 4.4482216152605 / 25.4;
    public static void Check(bool ok, string message)
    {
        if (!ok)
            throw new ArgumentException(message);
    }
    public static double Parse(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && double.IsFinite(x) ? x : double.NaN;
    public static string F(double x) => double.IsFinite(x) ? (Abs(x) < .00005 ? "0" : x.ToString("0.####", CultureInfo.InvariantCulture)) : "—";
    public static double Sq(double x) => x * x;
    public static double Rms(IEnumerable<double> x) => Sqrt(x.Average(Sq));
    public static double Interp(IReadOnlyList<double[]> a, double x, int y = 1)
    {
        if (x <= a[0][0])
            return a[0][y];
        if (x >= a[^1][0])
            return a[^1][y];
        int l = 0, r = a.Count - 1;
        while (r - l > 1)
        {
            int m = (r + l) / 2;
            if (x < a[m][0])
                r = m;
            else
                l = m;
        }
        return a[l][y] + (a[r][y] - a[l][y]) * (x - a[l][0]) / (a[r][0] - a[l][0]);
    }
    public static double Mass(Design d, int i) => d.N(Corners[i] + "w") - d.N(Corners[i] + "u");
    public static double Factor(string u) => u switch { "lb/in" => Lb, "N/m" => .001, "kgf/mm" => G, _ => 1 };
    public static double[] Down(Design d, double? speed = null)
    {
        if (d.S("aero").Trim() == "")
            return [0, 0];
        var a = d.Curve("aero", 3);
        double v = speed ?? d.N("previewSpeed", 0);
        Check(a.All(x => x[1] >= 0 && x[2] >= 0 && x[2] <= 100) && v >= a[0][0] && v <= a[^1][0], "检查气动 MAP 范围和前轴百分比");
        double n = Interp(a, v), p = Interp(a, v, 2) / 100;
        return [n * p, n * (1 - p)];
    }
    public static List<Item> Vehicle(Design d)
    {
        var a = new List<Item>();
        double[] w = Corners.Select(c => d.N(c + "w")).ToArray();
        double m = w.Sum(), ms = Enumerable.Range(0, 4).Sum(i => Mass(d, i));
        a.Add(new("称重合计", m, "kg", "四轮秤读数之和，含车手"));
        a.Add(new("质量闭合误差", m - d.N("curb") - d.N("driver", 0), "kg", "称重合计 − 整备质量 − 车手质量"));
        a.Add(new("总簧上质量", ms, "kg", "各轮轮荷质量减簧下质量后求和"));
        a.Add(new("前轴占比", 100 * (w[0] + w[1]) / m, "%", "(FL + FR) / 总质量"));
        a.Add(new("交叉配重", 100 * (w[1] + w[2]) / m, "%", "(FR + RL) / 总质量"));
        a.Add(new("质心距前轴", d.N("L") * (w[2] + w[3]) / m, "mm", "静态无气动条件下，轴距 × 后轴占比"));
        var down = Down(d);
        foreach (int i in Enumerable.Range(0, 4))
        {
            a.Add(new(CN[i] + "簧上", Mass(d, i), "kg", $"{F(w[i])} − {F(d.N(Corners[i] + "u"))}"));
            a.Add(new(CN[i] + "胎压缩", w[i] * G / d.N(Corners[i] + "kt"), "mm", "静轮荷 / 轮胎垂向刚度"));
        }
        for (int i = 0; i < 2; i++)
            a.Add(new(i == 0 ? "前轴下压力" : "后轴下压力", down[i], "N", "按当前车速对 MAP 线性插值，空白时忽略气动"));
        return a;
    }
    public static double Rate(Design d, int i)
    {
        string c = Corners[i];
        double m = Mass(d, i), r = d.N(c + "r"), f = d.N(c + "f");
        if (!(m > 0 && r > 0))
            return double.NaN;
        if (d.S(c + "mode") == "反算")
            return d.N(c + "k") > 0 ? d.N(c + "k") * Factor(d.S(c + "unit")) * 1000 / Sq(r) / SuspensionArchitecture.Mult(d, i) : double.NaN;
        return f > 0 ? m * Sq(Tau * f) : double.NaN;
    }
    // OptimumG Springs & Dampers 1，MR = 轮跳 / 弹簧行程
    public static List<Item> Spring(Design d, int i)
    {
        string c = Corners[i];
        double m = Mass(d, i), r = d.N(c + "r"), k = Rate(d, i), u = d.N(c + "u"), kt = d.N(c + "kt") * 1000;
        double factor = SuspensionArchitecture.Mult(d, i);
        double zeta;
        try
        {
            zeta = DamperStudy.Ratio(d, i);
        }
        catch (ArgumentException) { zeta = double.NaN; }
        double ks = factor * k * Sq(r) / 1000, f = Sqrt(k / m) / Tau, cc = 2 * Sqrt(k * m), cw = zeta * cc;
        var a = new List<Item>();
        void Add(string l, double v, string t, string e) => a.Add(new(l, v, t, e));
        Add("单角簧上质量", m, "kg", "轮荷质量 − 簧下质量");
        Add("轮心刚度", k / 1000, "N/mm", d.S(c + "mode") == "反算" ? $"主簧刚度 / MR² / {F(factor)}" : $"{F(m)} × (2π × {F(f)})² / 1000");
        Add("主弹簧", ks, "N/mm", $"{F(k / 1000)} × {F(r)}² × {F(factor)}");
        Add("弹簧磅数", ks / Lb, "lb/in", $"{F(ks)} / {Lb}");
        Add("公斤力刚度", ks / G, "kgf/mm", "主簧 N/mm ÷ 9.80665");
        Add("偏频", f, "Hz", "√(kw / ms) / 2π");
        Add("串联修正", Sqrt(k * kt / (k + kt) / m) / Tau, "Hz", "√(kw kt / (kw + kt) / ms) / 2π");
        double b = k / m + (k + kt) / u, disc = Sqrt(b * b - 4 * k * kt / m / u);
        Add("低阶模态", Sqrt((b - disc) / 2) / Tau, "Hz", "det(K − ω²M) = 0 低根，无阻尼");
        Add("轮跳模态", Sqrt((b + disc) / 2) / Tau, "Hz", "det(K − ω²M) = 0 高根，无阻尼");
        Add("临界阻尼", cc, "N·s/m", "2√(kw ms)");
        Add("轮心阻尼", cw, "N·s/m", $"{F(cc)} × {F(zeta)}");
        Add("减振器阻尼", cw * r * r * factor, "N·s/m", $"{F(cw)} × {F(r)}² × {F(factor)}");
        Add("实配阻尼比", d.N(c + "cd") / Sq(r) / cc / factor, "", "实配减振器阻尼 / MR² / 临界阻尼");
        double comp = factor * m * G * r / ks, pre = d.N(c + "pre", 0);
        Add("静压缩量", comp, "mm", "系数 × ms g MR / ks，含预载");
        Add("预载后静沉", (comp - pre) * r, "mm", "(静压缩量 − 预压长度) × MR，负值需检查伸张限位");
        Add("压并余量", d.N(c + "free") - d.N(c + "solid") - comp - d.N(c + "travel") / r, "mm", "自由长度 − 压并长度 − 静压缩量 − 轮跳余量 / MR");
        double load = Down(d)[i / 2] / 2;
        if (d.N("previewAx", 0) != 0)
            load += (i < 2 ? -1 : 1) * Corners.Sum(x => d.N(x + "w")) * G * d.N("previewAx") * d.N("h") / d.N("L") / 2;
        double sag = 1000 * load * (1 / k + 1 / kt);
        Add("附加载荷下沉", sag, "mm", "气动与纵向载荷转移平分至单轮，计入轮胎柔度");
        Add("剩余离地", d.N("clear") - sag, "mm", "静态离地 − 附加载荷下沉，忽略抗俯仰几何");
        Add("低阶振型 xu/xs", 1 - m * (b - disc) / 2 / k, "", "轮心相对车身振幅 1 − ms ω² / kw");
        Add("高阶振型 xu/xs", 1 - m * (b + disc) / 2 / k, "", "负值表示反相 1 − ms ω² / kw");
        return a;
    }
}


