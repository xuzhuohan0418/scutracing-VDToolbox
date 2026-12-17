using System.IO;
using Xunit;
using VD;
using static VD.Calc;
using static System.Math;
using System.Globalization;
namespace Checks;

public class NumericalTests
{
    public NumericalTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    static Design Sample()
    {
        var d = new Design();
        foreach (var c in Corners)
        {
            foreach (var s in new[] { "w 85", "u 15", "kt 180", "z 0.29", "f 2.2", "r 1.15", "travel 55" })
            {
                var v = s.Split();
                d.Set(c + v[0], v[1]);
            }
        }
        foreach (var s in new[] { "curb 270", "driver 70", "tf 1350", "tr 1350", "L 1760", "Ix 42", "Iy 120", "verticalSpeed 90", "clear 72", "time 0.6", "dt 0.002", "hz 4", "amp 4", "xlo 2", "xhi 3", "ylo 2", "yhi 3", "num 3", "gen 2", "method NSGA-II", "loaded 255", "fE 200", "fG 78", "flength 770", "flever 132", "fsupport 35", "fratio 1.4", "fforce 700", "fyield 600" })
        {
            var v = s.Split();
            d.Set(v[0], v[1]);
        }
        return d;
    }
    static void Geometry(Design d)
    {
        double[][] a = [[140, 250, 395], [-140, 250, 385], [0, 590, 410], [170, 195, 135], [-170, 195, 140], [0, 620, 120], [-98, 220, 236], [-103, 599, 220], [0, 675, 255], [0, 745, 255], [0, 572, 148], [-20, 260, 490], [20, 260, 490], [0, 323, 495], [0, 248, 555], [0, 80, 512], [0, 300, 524], [0, 315, 345], [-30, 255, 360], [30, 255, 360]];
        for (int j = 0; j < a.Length; j++)
            for (int i = 0; i < 3; i++)
                d.Set($"FLp{j}_{i}", a[j][i].ToString());
    }
    [Fact]
    public void Units()
    {
        foreach (var unit in new[] { "lb/in", "N/mm", "N/m", "kgf/mm" })
            Assert.InRange(Abs(113.7 / Factor(unit) * Factor(unit) - 113.7), 0, 1e-9);
        Assert.Equal(0.175126835246, Lb, 10);
    }
    [Fact]
    public void SpringRate()
    {
        var d = Sample();
        var v = Spring(d, 0);
        Assert.Equal(70 * 4 * PI * PI * 2.2 * 2.2 * 1.15 * 1.15 / 1000, v[2].Value, 9);
        Assert.Equal(2 * .29 * 70 * Tau * 2.2 * Sq(1.15), v[11].Value, 9);
        d.Set("FLmode", "反算");
        d.Set("FLk", v[3].Value.ToString("R"));
        d.Set("FLunit", "lb/in");
        Assert.Equal(2.2, Spring(d, 0)[5].Value, 9);
        Assert.Equal(0, Vehicle(d)[1].Value);
    }
    [Fact]
    public void GeometrySweep()
    {
        var d = Sample();
        Geometry(d);
        var rig = new Rig(d, 0);
        var t = rig.Sweep(25, 0);
        Assert.True(t.Rows.Max(z => z[^1]) < .01);
        Assert.True(t.Rows[40][10] > 0);
        Assert.Equal(0, t.Rows[40][9], 6);
        Assert.Equal(0, t.Rows[40][1], 7);
        Assert.True(Abs(rig.Solve(10, 4).p[8].Z - 265) < 1e-5);
    }
    [Fact]
    public void Torsion()
    {
        var k = Beam.Element(.48, 200e9, 80e9, .002, 3.2e-8);
        Assert.Equal(80e9 * 6.4e-8 / .48, k[3, 3], 7);
        var d = Sample();
        var a = Beam.Solve(d, "f", 20);
        Assert.True(a[1] > 0 && a[6] > 0);
        Assert.Equal(.132 * 700 / a[2] * 180 / PI, a[3], 6);
        d.Set("ftype", "Z");
        Assert.True(Beam.Solve(d, "f", 22)[1] > 0);
    }
    [Fact]
    public void ModalAndStatic()
    {
        var a = new AxlePoint(Sample(), 0);
        Assert.Equal(1, a.Response(0)[1], 10);
        Assert.Equal(0, a.Response(0)[5], 8);
        Assert.Equal(0, a.Force(0, 0));
    }
    [Fact]
    public void RkConvergence()
    {
        foreach (string m in new[] { "2 DOF", "4 DOF", "7 DOF" })
        {
            var d = Sample();
            d.Set("model", m);
            var a = new Dynamics(d).Run();
            d.Set("tol", "1e-9");
            var b = new Dynamics(d).Run();
            Assert.True(a.Rows.Max(z => Abs(z[4])) < 1e-7);
            Assert.InRange(Abs(Rms(a.Rows.Select(z => z[2])) / Rms(b.Rows.Select(z => z[2])) - 1), 0, .01);
        }
    }
    [Fact]
    public void RandomRepeat()
    {
        var d = Sample();
        d.Set("exc", "随机路面");
        d.Set("psd", "16");
        d.Set("rho", ".4");
        d.Set("time", ".12");
        Assert.Equal(new Dynamics(d).Run().Rows[42], new Dynamics(d).Run().Rows[42]);
    }
    [Fact]
    public void Spectrum()
    {
        var d = Sample();
        d.Set("mapTime", "t");
        d.Set("mapFL", "x");
        d.Raw["log"] = [["t", "x"], .. Enumerable.Range(0, 1000).Select(i => new[] { (i * .001).ToString(), (2 * Sin(Tau * 7 * i * .001)).ToString("R") })];
        var a = Signals.Series(d, "FL");
        var t = Signals.Spectrum(a, 1);
        var p = t.Rows.MaxBy(r => r[1]);
        Assert.Equal(7, p[0], 7);
        Assert.Equal(2, p[1], 7);
        Assert.Equal(2, t.Rows.Sum(r => r[2]), 7);
        Assert.True(Abs(a.Rows[500][2] + 14 * Tau) < .05);
    }
    [Fact]
    public void Pareto()
    {
        var d = Sample();
        var a = Search.Run(d, new());
        var b = Search.Run(d, new());
        Assert.Contains(a.Rows, r => r[^1] == 1);
        Assert.Equal(a.Rows.SelectMany(x => x), b.Rows.SelectMany(x => x));
    }
    [Fact]
    public void RejectBadInputs()
    {
        var d = Sample();
        d.Set("FLu", "88");
        Assert.Throws<ArgumentException>(() => new Dynamics(d));
        d = Sample();
        d.Set("FLmotion", "1 2\n0 4");
        Assert.Throws<ArgumentException>(() => new AxlePoint(d, 0));
    }
    [Fact]
    public void MirrorAndSteer()
    {
        var d = Sample();
        Geometry(d);
        d.Set("steerRange", "8");
        d.Set("range", "12");
        for (int j = 0; j < 20; j++)
            for (int k = 0; k < 3; k++)
                d.Set($"FRp{j}_{k}", (d.N($"FLp{j}_{k}") * (k == 1 ? -1 : 1)).ToString());
        var pair = Rig.PairSweep(d, 0, false, new());
        Assert.True(pair.Rows.All(x => Abs(x[2]) < 1e-4));
        Assert.Equal(61, Rig.PairSweep(d, 0, true, new()).Rows.Count);
    }
    [Fact]
    public void Nonlinear()
    {
        var d = Sample();
        d.Set("FLmotion", "-100 1.35\n0 1.15\n100 .95");
        d.Set("FLdamp", "分段");
        foreach (var key in new[] { "lc", "lr", "hc", "hr" })
            d.Set("FL" + key, "1800");
        d.Set("FLknee", "50");
        var a = new AxlePoint(d, 0);
        Assert.Equal(-360, a.Damper(-.2), 7);
        Assert.Equal(0, a.Elastic(0).restoring, 8);
        Assert.True(a.Elastic(.03).restoring > a.K * .03);
        Assert.Throws<ArgumentException>(() => a.Elastic(.11));
    }
    [Fact]
    public void Excitation()
    {
        foreach (string key in new[] { "正弦", "凸包", "阶跃", "斜坡", "连续路肩", "扫频", "四轮轮迹" })
        {
            var d = Sample();
            d.Set("exc", key);
            d.Set("road", "0 0 0 0 0\n1 4 2 1 3");
            var t = new Dynamics(d).Run();
            Assert.True(t.Rows.All(x => x.SkipLast(1).All(double.IsFinite)));
            Assert.True(t.Rows.Max(x => x[6]) > 0);
        }
    }
    [Fact]
    public void FailureAndCancellation()
    {
        var d = Sample();
        d.Set("maxtravel", ".000001");
        d.Set("method", "二维网格");
        Assert.All(Search.Run(d, new()).Rows, r => Assert.Equal(0, r[8]));
        RunControl ctrl = new();
        ctrl.Cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => new Dynamics(d).Run(ctrl));
    }
    [Fact]
    public void NoAntiRoll()
    {
        var d = Sample();
        Geometry(d);
        foreach (int i in Enumerable.Range(16, 4))
            for (int j = 0; j < 3; j++)
                d.Set($"FLp{i}_{j}", "");
        var rig = new Rig(d, 0);
        Assert.Equal(16, rig.P.Length);
        Assert.True(rig.Solve(15, 2).err < .01);
        d.Set("FLp16_0", "5");
        Assert.Throws<ArgumentException>(() => new Rig(d, 0));
    }
    [Fact]
    public void ExcelTemplates()
    {
        var dir = Environment.GetEnvironmentVariable("VD_TEMPLATES");
        if (dir == null)
            return;
        var f = DataFiles.Read(Path.Combine(dir, "单角硬点.xlsx"));
        Assert.Equal(21, f.Length);
        Assert.Equal(Rig.Points, f.Skip(1).Select(r => r[0]).ToArray());
        var d = Sample();
        Geometry(d);
        Directory.CreateDirectory(Environment.GetEnvironmentVariable("VD_TEST_OUT"));
        var testfile = Path.Combine(Environment.GetEnvironmentVariable("VD_TEST_OUT"), "points.xlsx");
        using (var book = new ClosedXML.Excel.XLWorkbook(Path.Combine(dir, "单角硬点.xlsx")))
        {
            for (int i = 0; i < 20; i++)
                for (int k = 0; k < 3; k++)
                    book.Worksheets.First().Cell(i + 2, k + 2).Value = d.N($"FLp{i}_{k}");
            book.SaveAs(testfile);
        }
        var rows = DataFiles.Read(testfile);
        Assert.Equal("255", rows[9][3]);
        var car = DataFiles.Read(Path.Combine(dir, "整车参数.xlsx"));
        Assert.Contains(car, row => row[0] == "rollingRadius");
        Assert.Contains(car, row => row[0] == "previewSpeed");
        Assert.Equal(56, car.Length);
    }
    [Fact]
    public void LogMappingAndFit()
    {
        var d = Sample();
        d.Set("mapTime", "ms");
        d.Set("scaleTime", ".001");
        d.Set("mapFL", "stroke");
        d.Set("scaleFL", "-1000");
        d.Raw["log"] = [["ms", "stroke"], .. Enumerable.Range(0, 50).Select(i => new[] { i.ToString(), (-i * .0001).ToString("R") })];
        var data = Signals.Series(d, "FL");
        Assert.Equal(100, data.Rows[20][2], 7);
        Assert.Single(Signals.Hist(data, 50, 30, 4).Rows);
        var comparison = Signals.Overlay(data, 1, data, 1);
        Assert.All(comparison.Rows, row => Assert.Equal(row[1], row[2], 8));
    }
    [Fact]
    public void VersionGuard()
    {
        var path = Path.GetTempFileName();
        try
        {
            new Project { Version = 999 }.Save(path);
            Assert.Throws<ArgumentException>(() => Project.Load(path));
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public void ExportSynthetic()
    {
        var root = Environment.GetEnvironmentVariable("VD_TEST_OUT") ?? Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        string PathOf(string name) => Path.Combine(root, name);
        var d = Sample();
        Geometry(d);
        d.Set("mapTime", "Time");
        d.Set("mapFL", "FL");
        d.Raw["log"] = [["Time", "FL"], .. Enumerable.Range(0, 250).Select(i => new[] { (.002 * i).ToString(), (Sin(.02 * i)).ToString() })];
        d.Record("标定", Signals.Series(d, "FL"));
        d.Record("前杆", new Table(Beam.Head, Enumerable.Range(16, 8).Select(diam => Beam.Solve(d, "f", diam)).ToList()));
        d.Record("运动学 FL", new Rig(d, 0).Sweep(25, 0));
        d.Record("频响 FL", new AxlePoint(d, 0).Bode(.1, 60));
        d.Record("时域", new Dynamics(d).Run());
        d.Record("优化", Search.Run(d, new()));
        var p = new Project { Cases = [d], Name = "独立合成验证" };
        p.Save(PathOf("input.vdproj"));
        Assert.Equal(d.V, Project.Load(PathOf("input.vdproj")).D.V);
        DataFiles.Csv(PathOf("bode.csv"), d.Results["频响 FL"]);
        DataFiles.Csv(PathOf("rk.csv"), d.Results["时域"]);
        Assert.Equal(502, DataFiles.Read(PathOf("bode.csv")).Length);
        DataFiles.Excel(PathOf("bode.xlsx"), new()
        {
            ["Bode"] = d.Results["频响 FL"]
        });
        Assert.Equal(502, DataFiles.Read(PathOf("bode.xlsx")).Length);
    }
}


