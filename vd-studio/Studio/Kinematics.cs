using V = System.Windows.Media.Media3D.Vector3D;
using MathNet.Numerics.LinearAlgebra;
namespace VD;

public class Rig
{
    public static string[] Points = ["上臂前", "上臂后", "上球头", "下臂前", "下臂后", "下球头", "拉杆内", "拉杆外", "轮心", "轮轴外点", "推拉杆外", "摇臂轴 A", "摇臂轴 B", "摇臂杆端", "摇臂簧端", "减振器座", "防倾连杆上", "防倾连杆下", "杆轴 A", "杆轴 B"];
    public static (int a, int b)[] Links = [(0, 2), (1, 2), (2, 5), (3, 5), (4, 5), (6, 7), (7, 5), (8, 9), (2, 8), (5, 8), (10, 13), (11, 12), (11, 13), (11, 14), (13, 14), (14, 15), (16, 17), (18, 19), (18, 17), (11, 16)];
    public static string[] Metrics = ["轮跳 mm", "外倾 °", "前束 °", "后倾 °", "KPI °", "主销偏距 mm", "拖距 mm", "半轮距变化 mm", "纵移 mm", "压缩 mm", "MR", "中心面交高 mm", "瞬心 Y", "瞬心 Z", "侧视斜率", "杆转角 °", "外倾增量 °", "前束增量 °", "残差 mm"];
    public readonly V[] P;
    readonly int sign; readonly bool lower; readonly double radius;
    static double Dot(V x, V y) => V.DotProduct(x, y);
    static V Unit(V x)
    {
        Check(x.Length > 1e-7, "重合点或无效转轴");
        return x / x.Length;
    }
    static V Turn(V p, V o, V axis, double a)
    {
        var u = Unit(axis);
        var q = p - o;
        return o + q * Cos(a) + V.CrossProduct(u, q) * Sin(a) + u * Dot(u, q) * (1 - Cos(a));
    }
    public Rig(Design d, int i)
    {
        string c = Corners[i];
        sign = i % 2 == 0 ? 1 : -1;
        lower = d.S(c + "mount") == "下横臂";
        radius = d.Need("loaded", "静载半径");
        bool bar = Enumerable.Range(16, 4).Any(j => Enumerable.Range(0, 3).Any(k => !string.IsNullOrWhiteSpace(d.S(c + "p" + j + "_" + k))));
        P = Enumerable.Range(0, bar ? 20 : 16).Select(j =>
        {
            double val(int k) => d.Need(c + "p" + j + "_" + k, c + " " + Points[j] + " " + "XYZ"[k], false);
            return new V(val(0), val(1), val(2));
        }).ToArray();
        Check(Links.Where(l => l.a < P.Length && l.b < P.Length).All(l => (P[l.a] - P[l.b]).Length > 1e-6), "硬点重合，请检查杆长");
    }
    // 立柱 6 个自由度 + 摇臂与防倾杆转角。四条叉臂、横拉杆、轮跳及两条连杆约束。
    public (V[] p, double[] q, double err) Solve(double dz, double rack, double[]? initial = null)
    {
        var q = initial == null ? new double[8] : (double[])initial.Clone();
        V[] Pose(double[] v)
        {
            var p = P.ToArray();
            V o = P[8];
            p[6].Y += rack;
            foreach (int j in new[] { 2, 5, 7, 8, 9, 10 })
            {
                var x = Turn(P[j], o, new(1, 0, 0), v[3]);
                x = Turn(x, o, new(0, 1, 0), v[4]);
                p[j] = Turn(x, o, new(0, 0, 1), v[5]) + new V(v[0], v[1], v[2]);
            }
            if (lower)
            {
                var u = Unit(P[4] - P[3]);
                var a = P[5] - P[3];
                var b = p[5] - P[3];
                p[10] = Turn(P[10], P[3], u, Atan2(Dot(u, V.CrossProduct(a, b)), Dot(a, b) - Dot(a, u) * Dot(b, u)));
            }
            foreach (int j in P.Length == 20 ? new[] { 13, 14, 16 } : new[] { 13, 14 })
                p[j] = Turn(P[j], P[11], P[12] - P[11], v[6]);
            if (P.Length == 20)
                p[17] = Turn(P[17], P[18], P[19] - P[18], v[7]);
            return p;
        }
        double[] Errors(double[] v)
        {
            var p = Pose(v);
            double L(int j, int k) => (p[j] - p[k]).Length - (P[j] - P[k]).Length;
            return [L(0, 2), L(1, 2), L(3, 5), L(4, 5), L(6, 7), p[8].Z - P[8].Z - dz, L(10, 13), P.Length == 20 ? L(16, 17) : v[7]];
        }
        for (int it = 0; it < 40; it++)
        {
            double[] e = Errors(q);
            var mat = Matrix<double>.Build.Dense(8, 8);
            for (int j = 0; j < 8; j++)
            {
                double h = j < 3 ? 1e-4 : 1e-7;
                q[j] += h;
                var r = Errors(q);
                q[j] -= h;
                for (int k = 0; k < 8; k++)
                    mat[k, j] = (r[k] - e[k]) / h;
            }
            Check(mat.ConditionNumber() < 1e9, "机构奇异，请检查硬点");
            double err = e.Max(x => Abs(x));
            if (err < 1e-6)
                return (Pose(q), q, err);
            var inc = mat.Solve(Vector<double>.Build.DenseOfArray(e));
            double scale = Min(1, .15 / Max(1e-12, inc.Skip(3).Max(x => Abs(x))));
            for (int j = 0; j < 8; j++)
                q[j] -= inc[j] * scale;
        }
        throw new ArgumentException($"轮跳 {F(dz)} mm 处约束未收敛");
    }
    static (double x, double z) IC(V[] p, bool front)
    {
        // 摆臂球头瞬时速度的法线在投影平面内求交
        double X(V v) => front ? v.Y : v.X;
        (double a, double b, double c) Line(int i)
        {
            var v = V.CrossProduct(p[i + 1] - p[i], p[i + 2] - p[i]);
            return (X(v), v.Z, X(v) * X(p[i + 2]) + v.Z * p[i + 2].Z);
        }
        var l = Line(0);
        var r = Line(3);
        double det = l.a * r.b - r.a * l.b;
        if (Abs(det) < 1e-8)
            return (double.NaN, double.NaN);
        return ((l.c * r.b - r.c * l.b) / det, (l.a * r.c - r.a * l.c) / det);
    }
    public static double Stroke(V[] p) => (p[14] - p[15]).Length;
    public double[] Measure(double dz, double rack, (V[] p, double[] q, double err) sol)
    {
        var p = sol.p;
        double deg = 180 / PI;
        var wheel = Unit(p[9] - p[8]);
        var k = Unit(p[2] - p[5]);
        Check(k.Z > 1e-6 && wheel.Y * sign > 0, "检查上下球头及轮轴外点方向");
        double ground = p[8].Z - radius;
        var foot = p[5] + k * ((ground - p[5].Z) / k.Z);
        var ic = IC(p, true);
        var side = IC(p, false);
        double rc = (ic.z - ground) * p[8].Y / (p[8].Y - ic.x);
        var plus = Solve(dz + .005, rack, sol.q);
        var minus = Solve(dz - .005, rack, sol.q);
        double mr = .01 / Abs(Stroke(minus.p) - Stroke(plus.p));
        double cam = -Asin(Clamp(wheel.Z, -1, 1)) * deg, toe = Atan2(wheel.X, sign * wheel.Y) * deg;
        var w0 = Unit(P[9] - P[8]);
        double[] row = [dz, cam, toe, Atan2(-k.X, k.Z) * deg, Atan2(-sign * k.Y, k.Z) * deg, sign * (p[8].Y - foot.Y), foot.X - p[8].X, sign * (p[8].Y - P[8].Y), p[8].X - P[8].X, Stroke(P) - Stroke(p), mr, rc, ic.x, ic.z, (side.z - ground) / (side.x - p[8].X), P.Length == 20 ? sol.q[7] * deg : double.NaN, cam + Asin(w0.Z) * deg, toe - Atan2(w0.X, w0.Y * sign) * deg, sol.err];
        Check(double.IsFinite(mr) && mr < 1e5, "摇臂死点");
        return row;
    }
    // 前视瞬心与接地点连线交点。侧视抗俯仰仅适用于轮边制动/驱动的几何估算。
    public static (double y, double z) Center(V[] left, V[] right, double radius)
    {
        var l = IC(left, true);
        var r = IC(right, true);
        double m = (l.z - left[8].Z + radius) / (l.x - left[8].Y), n = (r.z - right[8].Z + radius) / (r.x - right[8].Y);
        double h = left[8].Z - radius - m * left[8].Y, g = right[8].Z - radius - n * right[8].Y;
        double y = (g - h) / (m - n);
        return (y, m * y + h);
    }
    public static Table PairSweep(Design d, int index, bool steer, RunControl control)
    {
        int axle = index & 2;
        var l = new Rig(d, axle);
        var r = new Rig(d, axle + 1);
        double[]? lx = null, rx = null;
        double w = d.N("L"), h = d.N("h"), share = d.N(axle == 0 ? "brakeShare" : "driveShare"), rad = d.N("loaded");
        Check(double.IsNaN(share) || share >= 0 && share <= 100, "力分配应在 0–100% 之间");
        double range = steer ? d.Need("steerRange", "齿条半程") : d.N("range", 25);
        Check(range > 0, "行程应为正");
        List<double[]> rows = [];
        foreach (int direction in new[] { -1, 1 })
        {
            lx = rx = null;
            for (int i = 0; i <= 30; i++)
            {
                control.Tick(((direction + 1) * 15 + i) / 60.0);
                double x = direction * range * i / 30, rack = axle == 0 ? (steer ? x : d.N("rack", 0)) : 0;
                double zl = steer ? 0 : d.S("bump") == "单轮" && index % 2 == 1 ? 0 : x;
                double zr = steer ? 0 : d.S("bump") == "侧倾" ? -x : d.S("bump") == "单轮" && index % 2 == 0 ? 0 : x;
                var a = l.Solve(zl, rack, lx);
                var b = r.Solve(zr, rack, rx);
                lx = a.q;
                rx = b.q;
                if (i == 0 && direction < 0)
                    continue;
                var m = l.Measure(zl, rack, a);
                var n = r.Measure(zr, rack, b);
                var center = Center(a.p, b.p, rad);
                double width = a.p[8].Y - b.p[8].Y, dl = -m[17] * PI / 180, dr = n[17] * PI / 180;
                double inner = Max(Abs(dl), Abs(dr)), outer = Min(Abs(dl), Abs(dr));
                double ack = dl * dr > 0 && outer > 1e-6 ? (1 / Tan(outer) - 1 / Tan(inner)) * w / width * 100 : double.NaN;
                double anti = (axle == 0 ? -1 : 1) * (m[14] + n[14]) / 2 * w / h * share;
                rows.Add([x, center.z - (a.p[8].Z + b.p[8].Z) / 2 + rad, center.y, width, m[7] + n[7], dl * 180 / PI, dr * 180 / PI, ack, anti, m[8], n[8], m[1], n[1]]);
            }
        }
        return new([steer ? "齿条 mm" : "轮跳 mm", "侧倾中心高 mm", "侧倾中心 Y mm", "轮距 mm", "轮距变化 mm", "左转角 °", "右转角 °", "Ackermann %", axle == 0 ? "抗俯冲 %" : "抗后蹲 %", "左纵移 mm", "右纵移 mm", "左外倾 °", "右外倾 °"], rows, "中心高相对平均接地面，阿克曼率扣除静态前束。抗俯仰为轮边力路径近似。无定义的点留空。");
    }
    public Table Sweep(double range, double rack, RunControl? ctl = null)
    {
        List<double[]> rows = [];
        Check(range > 0, "行程范围需为正");
        foreach (int sign in new[] { -1, 1 })
        {
            double[]? q = null;
            for (int j = 0; j <= 40; j++)
            {
                ctl?.Tick(((sign + 1) * 20 + j) / 80.0);
                double x = range * j * sign / 40;
                var sol = Solve(x, rack, q);
                q = sol.q;
                if (j != 0 || sign > 0)
                    rows.Add(Measure(x, rack, sol));
            }
        }
        return new(Metrics, rows.OrderBy(r => r[0]).ToList(), "中心面交高为单侧对称近似，瞬心无穷远显示 —");
    }
}
