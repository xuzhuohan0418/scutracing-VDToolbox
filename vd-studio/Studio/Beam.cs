using MathNet.Numerics.LinearAlgebra;
using V = System.Windows.Media.Media3D.Vector3D;
namespace VD;

public static class Beam
{
    // 3D Euler–Bernoulli 框架，局部自由度 u v w rx ry rz，N、m、rad
    public static Matrix<double> Element(double l, double e, double g, double area, double inertia)
    {
        var k = Matrix<double>.Build.Dense(12, 12);
        void Pair(int j, double s)
        {
            k[j, j] = k[j + 6, j + 6] = s;
            k[j + 6, j] = k[j, j + 6] = -s;
        }
        Pair(0, e * area / l);
        Pair(3, 2 * g * inertia / l);
        foreach (int v in new[] { 1, 2 })
        {
            int r = 6 - v;
            double a = e * inertia / Pow(l, 3), h = v == 1 ? l : -l;
            Pair(v, 12 * a);
            foreach (int i in new[] { r, r + 6 })
            {
                k[v, i] = k[i, v] = 6 * h * a;
                k[v + 6, i] = k[i, v + 6] = -6 * h * a;
                k[i, i] = 4 * a * l * l;
            }
            k[r, r + 6] = k[r + 6, r] = 2 * a * l * l;
        }
        return k;
    }
    public static double[] Solve(Design d, string c, double diam)
    {
        double D = diam / 1000, u = d.N(c + "inner", 0) / 1000, L = d.Need(c + "length", "杆长") / 1000, a = d.Need(c + "lever", "力臂") / 1000,
         b = d.Need(c + "support", "支承内缩") / 1000, e = d.Need(c + "E", "E") * 1e9, g = d.Need(c + "G", "G") * 1e9,
         ratio = d.Need(c + "ratio", "轮跳 / 连杆位移"), track = d.Need("t" + c, "轮距") / 1000, force = d.Need(c + "force", "连杆力");
        Check(u >= 0 && D > u && b < L / 2, "需要外径大于内径且支承内缩小于半杆长");
        double I = PI * (Pow(D, 4) - Pow(u, 4)) / 64, A = PI * (D * D - u * u) / 4;
        bool z = d.S(c + "type") == "Z";
        V[] nodes = [new(a, 0, 0), new(), new(0, b, 0), new(0, L - b, 0), new(0, L, 0), new(z ? -a : a, L, 0)];
        var K = Matrix<double>.Build.Dense(36, 36);
        List<Matrix<double>> ops = [];
        for (int i = 0; i < 5; i++)
        {
            V x = nodes[i + 1] - nodes[i];
            double l = x.Length;
            x.Normalize();
            V y = new(-x.Y, x.X, 0);
            var t = Matrix<double>.Build.Dense(12, 12);
            for (int j = 0; j < 12; j += 3)
            {
                t[j, j] = x.X;
                t[j, j + 1] = x.Y;
                t[j + 1, j] = y.X;
                t[j + 1, j + 1] = y.Y;
                t[j + 2, j + 2] = 1;
            }
            var op = Element(l, e, g, A, I) * t;
            ops.Add(op);
            var k = t.Transpose() * op;
            for (int r = 0; r < 12; r++)
                for (int s = 0; s < 12; s++)
                    K[i * 6 + r, i * 6 + s] += k[r, s];
        }
        // 两轴承径向约束，左侧轴向定位；中心平均扭角用参考约束消除刚体转动。
        Vector<double> f = Vector<double>.Build.Dense(36);
        f[2] = force;
        f[32] = z ? force : -force;
        foreach (int j in new[] { 12, 13, 14, 18, 20, 16 })
        {
            for (int i = 0; i < 36; i++)
                K[i, j] = K[j, i] = 0;
            K[j, j] = 1;
        }
        var q = K.Solve(f);
        double stress = 0, bend = 0, shear = 0;
        for (int i = 0; i < 5; i++)
        {
            var r = ops[i] * q.SubVector(6 * i, 12);
            foreach (int j in new[] { 0, 6 })
            {
                double s = Sqrt(Sq(r[j + 4]) + Sq(r[j + 5])) * D / (2 * I), t = Abs(r[j + 3]) * D / (4 * I);
                bend = Max(bend, s);
                shear = Max(shear, t);
                stress = Max(stress, Sqrt(s * s + 3 * t * t));
            }
        }
        double disp = f.DotProduct(q) / force;
        Check(disp > 0, "梁模型奇异");
        return [diam, force / disp * Sq(track / ratio) * PI / 180, 2 * g * I / L, Abs(q[28] - q[10]) * 180 / PI, bend / 1e6, shear / 1e6, stress / 1e6, d.Need(c + "yield", "屈服强度") * 1e6 / stress, disp * 1000];
    }
    public static string[] Head = ["外径 mm", "轮端 N·m/°", "GJ/L N·m/rad", "扭角 °", "弯曲 MPa", "剪切 MPa", "等效 MPa", "静安全系数", "相对位移 mm"];
}
