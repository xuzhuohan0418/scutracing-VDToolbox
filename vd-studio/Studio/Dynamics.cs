using C = System.Numerics.Complex;
namespace VD;

public class RunControl
{
    public CancellationTokenSource Cancel = new();
    public ManualResetEventSlim Gate = new(true);
    public Action<double>? Progress;
    public void Tick(double p)
    {
        Cancel.Token.ThrowIfCancellationRequested();
        Gate.Wait(Cancel.Token);
        Progress?.Invoke(p);
    }
}
public class AxlePoint
{
    public double RollDamping, Factor; public double K, M, U, Kt, Ct, Z, R, Cw, Load, Limit, Stop;
    public double[][]? FV, Motion;
    public double[] Slopes = []; public double Knee;
    public AxlePoint(Design d, int i)
    {
        string s = Corners[i];
        K = Rate(d, i);
        M = Mass(d, i);
        U = d.N(s + "u");
        Kt = 1000 * d.N(s + "kt");
        Ct = d.N(s + "ct", 0);
        Z = DamperStudy.Ratio(d, i);
        Factor = SuspensionArchitecture.Mult(d, i);
        RollDamping = d.N(SuspensionArchitecture.Axis(i) + "rollC", 0);
        R = d.N(s + "r");
        Cw = 2 * Z * Sqrt(M * K);
        Load = (M + U) * G;
        Limit = d.N(s + "travel", 1e6) / 1000;
        Stop = d.N(s + "stop", 0) * 1000;
        Check(M > 0 && U > 0 && K > 0 && Kt > 0 && Ct >= 0 && Z >= 0 && Limit > 0 && Stop >= 0 && double.IsFinite(K + Cw), CN[i] + "需要有效轮荷、簧下质量、轮胎刚度、安装比、偏频或主簧及阻尼比");
        if (d.S(s + "damp") == "台架曲线")
        {
            FV = d.Curve(s + "fv");
            Check(FV[0][0] < 0 && FV[^1][0] > 0 && FV.All(a => a[0] * a[1] >= 0) && Abs(Interp(FV, 0)) < 1e-5, "台架曲线需过原点，压缩为正，力与速度同号");
        }
        if (d.S(s + "damp") == "分段")
        {
            Slopes = new[] { "lc", "lr", "hc", "hr" }.Select(k => d.N(s + k)).ToArray();
            Knee = d.N(s + "knee") / 1000;
            Check(Slopes.All(x => x >= 0) && Knee > 0, "请填写四段斜率与拐点");
        }
        if (d.S(s + "motion").Trim() != "")
        {
            Motion = d.Curve(s + "motion");
            Check(Motion[0][0] < 0 && Motion[^1][0] > 0 && Motion.All(x => x[1] > 0), "MR 表需覆盖零点且为正");
            Check(Abs(Interp(Motion, 0) / R - 1) < .001, "名义 MR 与曲线零点不一致");
        }
    }
    public double Damper(double v)
    {
        if (FV != null)
            return Interp(FV, v * 1000) / Factor;
        if (Slopes.Length == 0)
            return v * Cw * R * R;
        int j = v >= 0 ? 0 : 1;
        double a = Clamp(v, -Knee, Knee);
        return (a * Slopes[j] + (v - a) * Slopes[j + 2]) / Factor;
    }
    // 轮跳压缩为正，积分 dx/MR 获得弹簧行程。F0 由静态平衡确定。
    public (double stroke, double mr, double restoring) Elastic(double x)
    {
        if (Motion == null)
            return (x / R, R, K * x);
        Check(x * 1000 >= Motion[0][0] && x * 1000 <= Motion[^1][0], "轮跳超出 MR 表，扩展有效区间后重算");
        double sum = 0, lo = Min(x, 0) * 1000, hi = Max(x, 0) * 1000;
        for (int i = 1; i < Motion.Length; i++)
        {
            double l = Max(lo, Motion[i - 1][0]), h = Min(hi, Motion[i][0]);
            if (h <= l)
                continue;
            double a = Interp(Motion, l), b = Interp(Motion, h);
            sum += (h - l) * (Abs(a - b) < 1e-9 ? 1 / a : Log(b / a) / (b - a));
        }
        double r = Interp(Motion, x * 1000), stroke = Sign(x) * sum / 1000;
        return (stroke, r, (M * G * Interp(Motion, 0) + stroke * K * Sq(R)) / r - M * G);
    }
    public double Force(double x, double v)
    {
        var a = Elastic(x);
        return a.restoring + Damper(v / a.mr) / a.mr + Stop * Max(0, x - Limit);
    }
    public double[] Response(double f)
    {
        double w = Tau * f;
        C s = new(0, w), a = K + Cw * s, b = Kt + Ct * s;
        C det = (a - M * w * w) * (a + b - U * w * w) - a * a;
        C body = a * b / det, wheel = (a - M * w * w) * b / det;
        return [f, body.Magnitude, body.Phase * 180 / PI, body.Magnitude * w * w / 1000, (wheel - body).Magnitude, (b * (1 - wheel)).Magnitude / 1000, wheel.Magnitude, 20 * Log10(Max(1e-18, body.Magnitude))];
    }
    public Table Bode(double lo, double hi)
    {
        Check(hi > lo && lo > 0, "频率范围错误");
        return new(["Hz", "位移比", "相位 °", "加速度 m/s² 每 mm", "行程比", "动载 N/mm", "轮跳比", "增益 dB"], Enumerable.Range(0, 501).Select(i => Response(lo * Pow(hi / lo, i / 500.0))).ToList(), "线性化 · 名义 MR 与等效阻尼比，单位路面输入");
    }
}
public class Dynamics
{
    readonly bool[] modal = new bool[4]; readonly int n, b, count, start;
    readonly AxlePoint[] a;
    readonly double[] mass, arm, lat, bar, down, tire = new double[4], travel = new double[4];
    readonly double time, dt, speed, delay, amp, hz, end, dur, ax, ay, tol, clear;
    readonly string mode; readonly double[][]? road;
    readonly (double w, double amp, double left, double right)[] waves = [];
    public Dynamics(Design d, int corner = 0)
    {
        n = d.S("model", "7")[0] - '0';
        Check(n == 2 || n == 4 || n == 7, "模型选择错误");
        b = n == 2 ? 1 : n == 4 ? 2 : 3;
        count = n == 2 ? 1 : 4;
        start = n == 2 ? corner : 0;
        a = Enumerable.Range(start, count).Select(i => new AxlePoint(d, i)).ToArray();
        time = d.N("time", 3);
        dt = d.N("dt", .002);
        tol = d.N("tol", 1e-6);
        Check(dt >= 1e-5 && time / dt >= 5 && time / dt <= 100000 && tol >= 1e-12 && tol <= .001, "请检查时长、步长、容差，输出需 5–100000 步");
        speed = d.N("verticalSpeed", 0) / 3.6;
        mode = d.S("exc", "正弦");
        amp = d.N("amp", 0) / 1000;
        hz = d.N("hz", 1);
        end = d.N("end", 20);
        dur = d.N("dur", .2);
        Check(dur > 0 && hz >= 0 && end >= 0 && double.IsFinite(amp), "激励设置无效");
        clear = d.N("clear", 0);
        Check(double.IsFinite(clear + d.N("verticalAx", 0) + d.N("verticalAy", 0)), "载荷和离地参数无效");
        var aero = Down(d, speed * 3.6);
        down = new double[count];
        mass = new double[n];
        arm = new double[count];
        lat = new double[count];
        bar = new double[2];
        mass[0] = a.Sum(x => x.M);
        double l = 0, front = 0;
        if (n > 2)
        {
            l = d.Need("L", "轴距") / 1000;
            front = double.IsNaN(d.N("cg")) ? l * (a[2].M + a[3].M) / mass[0] : d.N("cg") / 1000;
            Check(front > 0 && front < l, "簧上质心应在轴间");
            mass[1] = d.Need("Iy", "俯仰惯量");
            if (n == 7)
                mass[2] = d.Need("Ix", "侧倾惯量");
            Check(speed > 0 || mode == "四轮轮迹", "前后时延需要正车速");
            delay = speed > 0 ? l / speed : 0;
        }
        for (int i = 0; i < count; i++)
        {
            mass[Wheel(i)] += a[i].U;
            arm[i] = i < 2 ? front : front - l;
            down[i] = aero[(i + start) / 2] / 2;
            if (n == 7)
            {
                double t = d.Need(i < 2 ? "tf" : "tr", "轮距") / 1000;
                lat[i] = (i % 2 == 0 ? .5 : -.5) * t;
                bar[i / 2] = SuspensionArchitecture.Link(d, i);
                modal[i] = SuspensionArchitecture.Modal(d, i);
                Check(bar[i / 2] >= 0, "防倾杆刚度不能为负");
            }
        }
        double moment = mass[0] * G * d.N("h", 0) / 1000;
        ax = moment * d.N("verticalAx", 0);
        ay = moment * d.N("verticalAy", 0);
        if (n > 2 && (d.N("verticalAx", 0) != 0 || d.N("verticalAy", 0) != 0))
            d.Need("h", "质心高度");
        if (mode == "四轮轮迹")
        {
            road = d.Curve("road", 5);
            Check(road[0][0] <= 0 && road[^1][0] >= time, "轮迹必须覆盖整个仿真时间段");
        }
        if (mode == "随机路面")
        {
            double psd = d.Need("psd", "Gd(0.1)") * 1e-6, rho = d.N("rho", 1);
            Check(Abs(rho) <= 1 && speed > 0, "相关系数应在 ±1 内且车速为正");
            Random rnd = new((int)d.N("roadSeed", 1));
            waves = Enumerable.Range(0, 96).Select(j =>
            {
                double f = .01 * Pow(1000, j / 96.0), df = f * (Pow(1000, 1.0 / 96) - 1);
                return (Tau * f * speed, Sqrt(2 * psd * df) * .1 / f, rnd.NextDouble() * Tau, rnd.NextDouble() * Tau);
            }).ToArray();
            correlation = rho;
        }
    }
    readonly double correlation;
    int Wheel(int i) => b + (n == 4 ? i / 2 : i);
    double Road(int i, double t)
    {
        if (road != null)
            return Interp(road, t, i + start + 1) / 1000;
        if (i >= 2)
            t -= delay;
        if (waves.Length > 0)
        {
            double sum = 0;
            foreach (var p in waves)
            {
                double u = Cos(p.w * t + p.left);
                sum += p.amp * (i % 2 == 0 ? u : correlation * u + Sqrt(1 - Sq(correlation)) * Cos(p.w * t + p.right));
            }
            return sum;
        }
        if (t < 0)
            return 0;
        return amp * (mode switch
        {
            "扫频" => Sin(Tau * (hz * t + .5 * (end - hz) * t * t / time)),
            "凸包" => t < dur ? Sq(Sin(PI * t / dur)) : 0,
            "连续路肩" => Sq(Sin(PI * t / dur)),
            "阶跃" => t >= dur ? 1 : 0,
            "斜坡" => Min(1, t / dur),
            _ => Sin(Tau * hz * t)
        });
    }
    double[] Deriv(double t, double[] y)
    {
        var z = new double[2 * n];
        Array.Copy(y, n, z, 0, n);
        Span<double> v = stackalloc double[4];
        for (int i = 0; i < count; i++)
        {
            double Body(int j) => y[j] + (b > 1 ? arm[i] * y[j + 1] : 0) + (b > 2 ? lat[i] * y[j + 2] : 0);
            int w = Wheel(i);
            travel[i] = y[w] - Body(0);
            v[i] = y[n + w] - Body(n);
        }
        for (int i = 0; i < count; i++)
        {
            int w = Wheel(i);
            var p = a[i];
            double fs = n == 7 ? SuspensionArchitecture.AxleForce(modal[i] ? a[i & 2] : p, modal[i], bar[i / 2], travel[i], travel[i ^ 1], v[i], v[i ^ 1]) : p.Force(travel[i], v[i]);
            double road = Road(i, t), rv = p.Ct == 0 || mode == "阶跃" ? 0 : (Road(i, t + 1e-5) - road) * 1e5;
            tire[i] = Max(-p.Load, p.Kt * (road - y[w]) + p.Ct * (rv - y[n + w]));
            z[n] += fs - down[i];
            if (b > 1)
                z[n + 1] += (fs - down[i]) * arm[i];
            if (b > 2)
                z[n + 2] += (fs - down[i]) * lat[i];
            z[n + w] += tire[i] - fs;
        }
        if (b > 1)
            z[n + 1] += ax;
        if (b > 2)
            z[n + 2] += ay;
        for (int k = 0; k < n; k++)
            z[n + k] /= mass[k];
        return z;
    }
    // Dormand–Prince 5(4) 嵌入式局部误差控制
    static readonly double[][] A = [[], [.2], [3d / 40, 9d / 40], [44d / 45, -56d / 15, 32d / 9], [19372d / 6561, -25360d / 2187, 64448d / 6561, -212d / 729], [9017d / 3168, -355d / 33, 46732d / 5247, 49d / 176, -5103d / 18656], [35d / 384, 0, 500d / 1113, 125d / 192, -2187d / 6784, 11d / 84], [5179d / 57600, 0, 7571d / 16695, 393d / 640, -92097d / 339200, 187d / 2100, 1d / 40]];
    static readonly double[] T = [0, .2, .3, .8, 8d / 9, 1, 1];
    public Table Run(RunControl? control = null)
    {
        List<double[]> rows = [];
        double[] y = new double[2 * n];
        double t = 0, h = Min(dt, .001);
        List<string> labels = ["时间 s", "车身 mm", "垂向加速度 m/s²", "俯仰 °", "侧倾 °", "俯仰加速度 rad/s²", "动载系数", "最大行程 mm", "最低角点 mm"];
        foreach (string c in Corners.Skip(start).Take(count))
            labels.AddRange([c + " 行程 mm", c + " 估算轮荷 N", c + " 路面 mm", c + " 活塞 mm"]);
        if (n == 7)
            labels.Add("动态前轴转移占比 %");
        int steps = 0;
        for (int j = 0; j <= Floor(time / dt + 1e-9); j++)
        {
            if (j % 10 == 0)
                control?.Tick(j * dt / time);
            double target = j * dt;
            while (t < target - 1e-12)
            {
                Check(++steps < 2000000 && h > 1e-12, "积分未收敛，请检查输入或减小步长");
                h = Min(h, target - t);
                if (mode == "阶跃")
                    foreach (double edge in new[] { dur, dur + delay })
                        if (edge - t > 1e-11)
                            h = Min(h, edge - t);
                var k = new double[7][];
                double[] Eval(int s)
                {
                    double[] u = (double[])y.Clone();
                    for (int m = 0; m < A[s].Length; m++)
                        for (int p = 0; p < u.Length; p++)
                            u[p] += h * A[s][m] * k[m][p];
                    return u;
                }
                for (int s = 0; s < 7; s++)
                    k[s] = Deriv(t + h * T[s], Eval(s));
                var next = Eval(6);
                var low = Eval(7);
                double error = 0;
                for (int p = 0; p < y.Length; p++)
                    error = Max(error, Abs(next[p] - low[p]) / (tol * (.001 + Max(Abs(y[p]), Abs(next[p])))));
                Check(double.IsFinite(error), "动力学发散");
                if (error <= 1)
                {
                    t += h;
                    y = next;
                }
                h = Min(.005, h * Clamp(.9 * Pow(error, -.2), .2, 5));
            }
            var dy = Deriv(t, y);
            double pitch = b > 1 ? y[1] : 0, roll = b > 2 ? y[2] : 0;
            var row = new double[labels.Count];
            row[0] = t;
            row[1] = y[0] * 1000;
            row[2] = dy[n];
            row[3] = pitch * 180 / PI;
            row[4] = roll * 180 / PI;
            row[5] = b > 1 ? dy[n + 1] : 0;
            row[8] = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                row[6] += Sq(tire[i] / a[i].Load);
                row[7] = Max(row[7], Abs(travel[i]) * 1000);
                row[8] = Min(row[8], clear + 1000 * (y[0] + arm[i] * pitch + lat[i] * roll));
                int c = 9 + 4 * i;
                row[c] = travel[i] * 1000;
                row[c + 1] = tire[i] + a[i].Load;
                row[c + 2] = Road(i, t) * 1000;
                row[c + 3] = a[i].Elastic(modal[i] ? (travel[i] + travel[i ^ 1]) / 2 : travel[i]).stroke * 1000;
            }
            if (n == 7)
            {
                double front = tire[1] - tire[0], rear = tire[3] - tire[2];
                row[^1] = Abs(front + rear) > 1e-4 ? 100 * front / (front + rear) : double.NaN;
            }
            row[6] = Sqrt(row[6] / count);
            rows.Add(row);
        }
        return new(labels.ToArray(), rows, $"{n} DOF · {mode} · RK45 · 离地未填时仅表示相对位移，轮荷为模型估算");
    }
}
