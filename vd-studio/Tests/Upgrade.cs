using Xunit;
using VD;
using static VD.Calc;
using static System.Math;
using System.IO;
using System.Globalization;
namespace Checks;

public class Upgrade
{
    public Upgrade() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    static Design Vehicle()
    {
        var d = new Design();
        foreach (string v in "handlingModel 14 DOF|trim 定速转角|massMode 轴荷设计|curb 250|driver 50|frontPct 46|tf 1290|tr 1270|L 1700|loaded 220|rollingRadius 220|h 260|Ix 48|Iy 122|Iz 138|wheelJ .9|verticalSpeed 49|steadySpeed 49|transientSpeed 49|steadyAngle 1.1|transientAngle 1.1|bf 95|br 80|turnR 60|tyMetric 三维轮胎力|maneuverTime 3|amp 3|model 7 DOF|xlo 1.8|xhi 2.4|num 3|time .5".Split('|'))
        {
            var p = v.Split(' ', 2);
            d.Set(p[0], p[1]);
        }
        foreach (var c in new[] { "FL", "RL" })
        {
            d.Set(c + "u", "12");
            d.Set(c + "r", "1.16");
            d.Set(c + "kt", "170");
            d.Set(c + "f", c == "FL" ? "2.3" : "2.5");
            d.Set(c + "z", ".36");
            string a = c[0] + "T";
            d.Set(a + "mu", "1.25");
            d.Set(a + "ref", "790");
            d.Set(a + "ca", "22700");
            d.Set(a + "cx", "28000");
            d.Set(a + "exp", ".12");
            d.Set(a + "trail", "38");
        }
        return d;
    }
    [Fact]
    public void Weights()
    {
        var d = Vehicle();
        var v = Balance.From(d);
        Assert.Equal(69, d.N("FRw"), 9);
        Assert.Equal(57, Mass(d, 0), 9);
        Assert.Equal(0, v.Total * v.X - 2 * d.N("RLw") * 1700, 7);
        d.Set("massMode", "部件清单");
        d.Set("partsMass", "driver,50,800,0,400,簧上\nbody,190,1000,0,330,簧上\nfront,20,0,0,200,前簧下\nrear,22,1700,0,200,后簧下");
        Assert.Equal(240, Enumerable.Range(0, 4).Sum(i => Mass(d, i)), 7);
        Assert.Equal(230000d / 240, d.N("cg"), 8);
    }
    [Fact]
    public void Modes()
    {
        var d = Vehicle();
        double kw = Rate(d, 0);
        foreach (var name in SuspensionArchitecture.Names)
        {
            d.Set("flayout", name);
            d.Set("frollK", "70");
            d.Set("frollMR", "1.3");
            var k = SuspensionArchitecture.Matrix(d, 0, false);
            Assert.Equal(kw, k[0, 0] + k[0, 1], 7);
            Assert.Equal(k[0, 1], k[1, 0], 7);
            if (name.StartsWith("对置"))
                Assert.Equal(0, SuspensionArchitecture.Roll(d, 0, false), 8);
            double ks = Spring(d, 0)[2].Value;
            d.Set("FLk", ks.ToString("R"));
            d.Set("FLmode", "反算");
            Assert.Equal(kw, Rate(d, 0), 8);
            d.Set("FLmode", "正算");
            Assert.All(new Dynamics(d).Run().Rows, r => Assert.Equal(0, r[4], 7));
        }
    }
    [Fact]
    public void DamperNoZ()
    {
        var d = Vehicle();
        d.Set("FLz", "");
        d.Set("FLdamp", "台架曲线");
        d.Set("FLfv", "-500 -1500\n0 0\n500 1000");
        var a = new AxlePoint(d, 0);
        Assert.Equal(2500, a.Cw * Sq(a.R), 6);
        Assert.Equal(-300, a.Damper(-.1), 7);
        Assert.Equal(200, a.Damper(.1), 7);
        var study = DamperStudy.Scan(d, 0, new());
        Assert.Equal(45, study.Rows.Count);
        d.Set("FLz", ".45");
        d.Set("damper:test", d.S("FLfv"));
        Assert.Single(DamperStudy.Rank(d, 0, new()).Rows);
    }
    [Fact]
    public void Grid()
    {
        var d = Vehicle();
        d.Set("FTmode", "力表");
        var arr = from z in new[] { 400, 800 } from angle in new[] { -5, 5 } from k in new[] { -.1, .1 } select $"{z}\t{angle}\t{k}\t0\t{k * z}\t{angle * z}\t0";
        d.Set("FTgrid", string.Join('\n', arr));
        var t = new Tire(d, 0);
        var p = t.Force(600, 2 * Tire.Deg, .05);
        Assert.Equal(30, p.Fx, 7);
        Assert.Equal(1200, p.Fy, 7);
        Assert.False(t.Outside);
        t.Force(900, 0, 0);
        Assert.True(t.Outside);
    }
    [Fact]
    public void MagicSubset()
    {
        var d = Vehicle();
        d.Set("FTmode", "Pacejka .tir");
        foreach (int v in new[] { 6, 21, 61, 62 })
        {
            d.Set("FTtir", $"FITTYP={v}\nFNOMIN=800\nPCX1=1.7\nPKX1=20\nPDX1=1.4\nPCY1=1.3\nPDY1=1.5\nPKY1=-22\nPKY2=2\nPKY4=2\nPEY1=-.2\nPEX1=.1");
            var tire = new Tire(d, 0);
            Assert.True(tire.Slope(800) > 0);
            Assert.True(double.IsNaN(tire.Force(800, .05, .05).Fy));
            Assert.False(tire.Align);
            var p = tire.Force(800, .08, 0);
            Assert.Equal(-p.Fy, tire.Force(800, -.08, 0).Fy, 7);
        }
        d.Set("FTtir", "FITTYP=52");
        Assert.Throws<ArgumentException>(() => new Tire(d, 0));
    }
    [Fact]
    public void SolverAndSteady()
    {
        var d = Vehicle();
        var car = new Handling(d, true);
        var trim = car.Trim(false, new());
        var a = car.Run(true, new());
        var b = car.Run(false, new());
        Assert.InRange(Abs(a.Rows[^1][6] / trim.Rows[^1][4] - 1), 0, .02);
        Assert.InRange(Abs(a.Rows[^1][10] / trim.Rows[^1][6] - 1), 0, .02);
        Assert.InRange(Abs(a.Rows[^1][8] / trim.Rows[^1][1] - 1), 0, .02);
        Assert.InRange(Abs(b.Rows[^1][6] / trim.Rows[^1][4] - 1), 0, .02);
        Assert.Equal(300 * G, trim.Rows[^1].Skip(10).Take(4).Sum(), 6);
        Assert.True(trim.Rows[^1][10] < trim.Rows[^1][11]);
        Assert.Equal(61, car.Trim(true, new()).Rows.Count);
        Assert.Equal(3, Search.Run(d, new()).Rows.Count);
    }
    [Fact]
    public void Maneuvers()
    {
        foreach (var mode in Handling.Events)
        {
            var d = Vehicle();
            d.Set("event", mode);
            d.Set("kerb", "10");
            d.Set("torque", "140");
            d.Set("steering", "0 0\n1 .8\n3 0");
            if (mode == "双移线")
                d.Set("control", "路径跟踪");
            var t = new Handling(d, true).Run(true, new());
            Assert.All(t.Rows, r => Assert.All(r, x => Assert.True(double.IsFinite(x))));
            if (mode == "直线制动")
            {
                Assert.True(t.Rows[^1][4] < 49);
                Assert.True(t.Rows.Max(z => Abs(z[6])) < 1e-7);
            }
        }
    }
    [Fact]
    public void PreserveScales()
    {
        var d = Vehicle();
        d.MassMode("四轮秤");
        Assert.Equal(69, d.N("FRw"));
        d.Set("FRw", "66");
        d.Set("FRr", "1.3");
        d.MassMode("轴荷设计");
        Assert.Equal(69, d.N("FRw"));
        Assert.Equal(1.16, d.N("FRr"));
        d.MassMode("四轮秤");
        Assert.Equal(66, d.N("FRw"));
        Assert.Equal(1.3, d.N("FRr"));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".vdproj");
        d.Record("时域", new Dynamics(d).Run());
        new Project { Version = 1, Cases = [d] }.Save(path);
        var old = Project.Load(path).D;
        Assert.Equal(66, old.N("FRw"));
        Assert.False(old.Current("时域", old.Results["时域"]));
        Assert.Equal(d.Results["时域"].Rows.Count, old.Results["时域"].Rows.Count);
    }
    [Fact]
    public void DamperTimeRank()
    {
        var d = Vehicle();
        d.Set("rankSim", "附加时域");
        d.Set("damper:A", "-300 -800\n0 0\n300 500");
        d.Set("damper:B", "-300 -410\n0 0\n300 300");
        var rank = DamperStudy.Rank(d, 0, new());
        Assert.All(rank.Rows, r => Assert.True(r[7] > 0 && r[8] > 0 && r[9] > 0));
        Assert.NotEqual(rank.Rows[0][8], rank.Rows[1][8]);
    }
    [Fact]
    public void AsymmetricTrim()
    {
        var d = Vehicle();
        d.MassMode("四轮秤");
        d.Set("FRkt", "115");
        d.Set("RLf", "2.85");
        d.Set("aero", "0 0 50\n49 300 39");
        var t = new Handling(d).Trim(false, new()).Rows[^1];
        double moment = (t[11] - t[10]) * .645 + (t[13] - t[12]) * .635;
        Assert.Equal(300 * G + 300, t.Skip(10).Take(4).Sum(), 7);
        Assert.Equal(300 * G * t[1] * .26, moment, 6);
        Assert.Equal(300 * G * .46 + 300 * .39, t[10] + t[11], 6);
    }
    [Fact]
    public void HandlingFrontier()
    {
        var d = Vehicle();
        d.Set("clear", "50");
        foreach (int k in new[] { 1, 2 })
        {
            d.Set("scopeOpt", Search.Studies[k]);
            var raw = Search.Run(d, new());
            Assert.Equal(3, raw.Rows.Count);
            Assert.Contains(raw.Rows, x => x[9] == 1);
            Assert.All(raw.Rows, x => Assert.True(x[7] < 50 && x[7] > 0));
            d.Set("maxload", "1");
            Assert.All(Search.Run(d, new()).Rows, x => Assert.Equal(0, x[8]));
            d.Set("maxload", "");
        }
    }
    [Fact]
    public void TIRCapabilities()
    {
        var d = Vehicle();
        d.Set("FTmode", "Pacejka .tir");
        string text = "FNOMIN=800\nPCY1=1.3\nPDY1=1.5\nPKY1=-22\nPKY2=2\nPKY4=2\nNOMPRES=100000\nPPY3=.2\nPPY1=.2\nFITTYP=";
        d.Set("FTtir", text + "61");
        double nominal = new Tire(d, 0).Force(800, .02, 0).Fy;
        d.Set("FTpsi", "110");
        foreach (var version in new[] { "61", "62" })
        {
            d.Set("FTtir", text + version);
            var t = new Tire(d, 0);
            Assert.Equal(1.02 * nominal, t.Force(800, .02, 0).Fy, 6);
            Assert.Throws<ArgumentException>(() => t.Explore(800, 5, 10, 20));
        }
        d.Set("FTtir", text + "6");
        Assert.Throws<ArgumentException>(() => new Tire(d, 0));
        d.Set("FTpsi", "");
        d.Set("FTtir", text + "6\nANGLE='DEGREE'");
        Assert.Throws<ArgumentException>(() => new Tire(d, 0));
    }
    [Fact]
    public void InvalidInputs()
    {
        var d = Vehicle();
        d.Set("event", "转角时序");
        d.Set("steering", "0 0\n1 2");
        Assert.Throws<ArgumentException>(() => new Handling(d, true).Run(true, new()));
        d.Set("event", "转向阶跃");
        d.Set("transientAngle", "");
        Assert.Throws<ArgumentException>(() => new Handling(d, transient: true).Run(false, new()));
        d.Set("steadyAngle", "1");
        d.Set("bf", "-1");
        Assert.Throws<ArgumentException>(() => new Handling(d).Trim(false, new()));
    }
    [Fact]
    public void SaveNew()
    {
        string root = Environment.GetEnvironmentVariable("VD_091") ?? Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        var d = Vehicle();
        var car = new Handling(d, true);
        d.Set("evCap", "90");
        d.Set("evLat", "1.3");
        d.Set("evRight", "9");
        d.Set("evLeft", "9.1");
        d.Set("score0Best", "5");
        d.Set("score0Runs", "5.4 5.2 1 0 0\n5.35 5.3 0 0 0");
        d.Record("计分八字绕环", RaceScore.Run(d, 0));
        d.Record("八字绕环", Events.Run(d, 0, new()));
        d.Record("瞬态", car.Run(true, new()));
        d.Record("稳态", car.Trim(false, new()));
        d.Record("理想阻尼 FL", DamperStudy.Scan(d, 0, new()));
        d.Record("时域", new Dynamics(d).Run());
        d.Record("频响 FL", new AxlePoint(d, 0).Bode(.2, 45));
        string path = Path.Combine(root, "input.vdproj");
        var p = new Project { Name = "数值验证", Cases = [d] };
        p.Save(path);
        Assert.Equal(7, Project.Load(path).D.Results.Count);
        d.Set("source", "new");
        Assert.True(d.Current("稳态", d.Results["稳态"]));
        d.Set("steadyAngle", "2");
        Assert.False(d.Current("稳态", d.Results["稳态"]));
        List<double[]> rows = [];
        foreach (int v in new[] { 6, 61, 62 })
        {
            d.Set("FTmode", "Pacejka .tir");
            d.Set("FTtir", $"FITTYP={v}\nFNOMIN=800\nPCX1=1.7\nPDX1=1.4\nPDX2=-.12\nPKX1=20\nPCY1=1.3\nPDY1=1.5\nPDY2=-.2\nPKY1=-22\nPKY2=2\nPKY4=2\nPEY1=-.2\nPEX1=.1\nRBX1=8\nRCX1=1\nRBY1=6\nRCY1=1");
            var t = new Tire(d, 0);
            foreach (var z in new[] { 400, 800, 1200 })
                foreach (var a in Enumerable.Range(-12, 25))
                    foreach (var k in new[] { -.15, 0, .1 })
                    {
                        var f = t.Force(z, a * Tire.Deg, k);
                        rows.Add([v, z, a, k, f.Fx, f.Fy]);
                    }
        }
        DataFiles.Csv(Path.Combine(root, "mf.csv"), new(["version", "N", "alpha", "slip", "Fx", "Fy"], rows));
        DataFiles.Csv(Path.Combine(root, "steady.csv"), d.Results["稳态"]);
        DataFiles.Csv(Path.Combine(root, "transient.csv"), d.Results["瞬态"]);
    }
}
