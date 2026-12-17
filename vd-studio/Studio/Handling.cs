using MathNet.Numerics.LinearAlgebra;
namespace VD;
// X 向前，Y 向左。正侧偏需求产生向左的力。瞬态状态含平面 3、垂向 7 及轮速 4 个自由度。
public sealed class Handling
{
    const double Rad = PI / 180;
    readonly Design d;
    readonly Tire[] tires;
    readonly double L, a, b, m, h, iz, steerRatio;
    readonly double[] x, y, baseF = new double[4], ca = new double[2], roll = new double[2];
    readonly double start;
    readonly AxlePoint[] corners;
    readonly double[] link = new double[2];
    readonly bool[] modal = new bool[2];
    readonly double ix, iy, ms, wheelJ, radius;
    readonly double[][]? aero;
    public static readonly string[] Events = ["转向阶跃", "正弦转向", "蛇形绕桩", "双移线", "直线制动", "制动入弯", "加速出弯", "单侧路肩", "转角时序"];
    public Handling(Design data, bool full = false, bool transient = false)
    {
        d = data;
        tires = [new(d, 0), new(d, 1)];
        Check(tires.All(t => t.HasY), "前后轴需要侧向力数据");
        m = Corners.Sum(c => d.N(c + "w"));
        L = d.Need("L", "轴距") / 1000;
        double tf = d.Need("tf", "前轮距") / 1000, tr = d.Need("tr", "后轮距") / 1000;
        h = d.Need("h", "质心高度") / 1000;
        iz = d.N("Iz");
        for (int i = 0; i < 4; i++)
            baseF[i] = d.Need(Corners[i] + "w", "静轮荷") * G;
        a = L * (baseF[2] + baseF[3]) / (m * G);
        b = L - a;
        x = [a, a, -b, -b];
        y = [tf / 2, -tf / 2, tr / 2, -tr / 2];
        roll[0] = SuspensionArchitecture.Roll(d, 0) * 180 / PI;
        roll[1] = SuspensionArchitecture.Roll(d, 2) * 180 / PI;
        steerRatio = d.N("sr", 1);
        start = d.Need(full || transient ? "transientSpeed" : "steadySpeed", "初始车速") / 3.6;
        Check(steerRatio > 0 && start > 1, "车速必须大于 3.6 km/h，转向比需为正");
        if (d.S("aero").Trim() != "")
        {
            aero = d.Curve("aero", 3);
            Check(aero.All(r => r[1] >= 0 && r[2] >= 0 && r[2] <= 100), "气动 MAP 含负下压力或错误轴荷占比");
        }
        for (int j = 0; j < 2; j++)
            ca[j] = tires[j].Slope(baseF[2 * j]) + tires[j].Slope(baseF[2 * j + 1]);
        Check(ca.All(c => double.IsFinite(c) && c > 0), "零侧偏处需要正侧偏刚度，请核对符号和力表");
        corners = [];
        if (!full)
            return;
        Check(tires.All(t => t.Combined), "14 DOF 需要支持联合滑移的前后轮胎");
        ix = d.Need("Ix", "侧倾惯量");
        iy = d.Need("Iy", "俯仰惯量");
        wheelJ = d.Need("wheelJ", "单轮转动惯量");
        radius = d.Need("rollingRadius", "有效滚动半径，请核对实测口径") / 1000;
        corners = Enumerable.Range(0, 4).Select(i => new AxlePoint(d, i)).ToArray();
        ms = corners.Sum(p => p.M);
        for (int i = 0; i < 2; i++)
        {
            modal[i] = SuspensionArchitecture.Modal(d, 2 * i);
            link[i] = SuspensionArchitecture.Link(d, 2 * i);
        }
    }
    double Aero(double v, int i)
    {
        if (aero == null)
            return 0;
        double speed = v * 3.6;
        Check(speed >= aero[0][0] - 1e-7 && speed <= aero[^1][0] + 1e-7, "车速超出气动 MAP");
        double pct = Interp(aero, speed, 2) / 100;
        Check(pct >= 0 && pct <= 1, "气动平衡需在 0–100% 内");
        return Interp(aero, speed) / 2 * (i < 2 ? pct : 1 - pct);
    }
    double Delta(int i, double steer) => i >= 2 ? 0 : Atan2(L * Tan(steer), L - y[i] * Tan(steer));
    public Table Trim(bool radiusSweep, RunControl ctrl)
    {
        Check(roll.All(k => double.IsFinite(k) && k > 0), "请先完成前后主簧与侧倾刚度设计");
        // 消去轮跳自由度。在轮胎与悬架串联后求车身平衡，保留交叉刚度和非对称轴荷。
        for (int i = 0; i < 4; i += 2)
            SuspensionArchitecture.Link(d, i);
        var k = Matrix<double>.Build.Dense(4, 4);
        var tireK = Matrix<double>.Build.Dense(4, 4);
        var map = Matrix<double>.Build.Dense(4, 3);
        for (int i = 0; i < 4; i++)
        {
            if (i % 2 == 0)
                k.SetSubMatrix(i, i, Matrix<double>.Build.DenseOfArray(SuspensionArchitecture.Matrix(d, i)));
            tireK[i, i] = 1000 * d.Need(Corners[i] + "kt", "四轮垂向刚度");
            map[i, 0] = 1;
            map[i, 1] = x[i];
            map[i, 2] = y[i];
        }
        var forces = k * (k + tireK).Solve(tireK * map);
        var bodyK = map.TransposeThisAndMultiply(forces);
        Check(bodyK.ConditionNumber() < 1e10, "垂向静刚度奇异，请检查前后轴机构");
        var unitBody = bodyK.Solve(Vector<double>.Build.DenseOfArray([0, 0, m * h]));
        var transfer = forces * unitBody;
        double radius = d.N("turnR"), max = d.N("steadyAngle") * Rad / steerRatio;
        Check(radiusSweep ? radius > 0 : double.IsFinite(max) && Abs(max) < 1, "检查转弯半径或转角");
        List<double[]> rows = [];
        double beta = 0, u = 0;
        string note = radiusSweep ? "定圆升速" : "定速转角扫描";
        double lo = d.N("vmin", start * 3.6 * .2) / 3.6;
        if (radiusSweep)
            Check(lo > 0 && lo < start, "起始速度需小于目标速度");
        for (int j = 0; j <= 60; j++)
        {
            ctrl.Tick(j / 60d);
            double v = radiusSweep ? lo + (start - lo) * j / 60 : start, delta = radiusSweep ? u : max * j / 60, yaw = radiusSweep ? v / radius : u;
            var aeroBody = bodyK.Solve(map.TransposeThisAndMultiply(Vector<double>.Build.Dense(4, i => -Aero(v, i))));
            var down = forces * aeroBody;
            var loads = new double[4];
            var usage = new double[4];
            var slip = new double[4];
            (double f, double t) Residual(double bs, double unknown)
            {
                foreach (var tire in tires)
                    tire.Outside = false;
                double r = radiusSweep ? yaw : unknown, steer = radiusSweep ? unknown : delta, ay = v * r;
                double f = -m * ay, t = 0;
                for (int i = 0; i < 4; i++)
                {
                    int id = i / 2;
                    double z = baseF[i] - down[i] - ay * transfer[i];
                    loads[i] = z;
                    double steerI = Delta(i, steer), alpha = steerI - Atan2(v * Tan(bs) + x[i] * r, v - y[i] * r);
                    var p = tires[id].Force(z, alpha, 0);
                    double fy = p.Fy * Cos(steerI);
                    f += fy;
                    t += x[i] * fy + y[i] * p.Fy * Sin(steerI);
                    usage[i] = p.Usage;
                    slip[i] = alpha / Rad;
                }
                return (f / (m * G), t / (m * G * L));
            }
            bool ok = false;
            for (int it = 0; it < 32; it++)
            {
                var z = Residual(beta, u);
                if (Abs(z.f) + Abs(z.t) < 1e-8)
                {
                    ok = true;
                    break;
                }
                const double eps = 1e-6;
                var g = Residual(beta + eps, u);
                var w = Residual(beta, u + eps);
                double p = (g.f - z.f) / eps, q = (w.f - z.f) / eps, s = (g.t - z.t) / eps, l = (w.t - z.t) / eps, det = p * l - q * s;
                if (Abs(det) < 1e-10)
                    break;
                beta += Clamp((q * z.t - l * z.f) / det, -.05, .05);
                u += Clamp((s * z.f - p * z.t) / det, -.12, .12);
            }
            if (!ok || loads.Min() <= 0 || Abs(beta) > .7 || tires.Any(t => t.Outside))
            {
                note += " · 已在失去平衡、离地或模型域外截断";
                break;
            }
            if (radiusSweep)
                delta = u;
            else
                yaw = u;
            double gLat = v * yaw / G;
            double gradient = Abs(gLat) > 1e-6 ? (delta - Atan(L * yaw / v)) / Rad / gLat : double.NaN;
            var body = aeroBody + unitBody * (v * yaw);
            var bodyTravel = map * body;
            double maxTravel = Enumerable.Range(0, 4).Max(i => Abs((baseF[i] - loads[i]) / tireK[i, i] - bodyTravel[i])) * 1000;
            double clearance = d.N("clear", 0) + 1000 * bodyTravel.Min();
            rows.Add([radiusSweep ? v * 3.6 : delta / Rad, gLat, delta / Rad, beta / Rad, yaw / Rad, gradient, (aeroBody[2] + unitBody[2] * v * yaw) / Rad, unitBody[2] * G / Rad, Abs(delta) > 1e-8 ? yaw / delta : double.NaN, usage.Max() * 100, .. loads, .. usage.Select(z => z * 100), .. slip, maxTravel, clearance]);
        }
        Check(rows.Count >= 2, "未取得有效平衡区间，请降低起始车速、检查力表范围和质心参数");
        return new([radiusSweep ? "车速 km/h" : "前轮转角 °", "横向加速度 g", "转向需求 °", "质心侧偏 °", "横摆 °/s", "不足转向 °/g", "侧倾 °", "侧倾梯度 °/g", "横摆增益 1/s", "最大利用率 %", .. Corners.Select(c => c + " Fz N"), .. Corners.Select(c => c + " 利用率 %"), .. Corners.Select(c => c + " 侧偏 °"), "峰值行程 mm", "角点余隙 mm"], rows, note + " · 小角度刚体，悬架与轮胎垂向柔度联合平衡" + (d.S("clear") == "" ? " · 未填静态离地，余隙列为角点位移" : ""));
    }
    public Table Run(bool full, RunControl ctrl)
    {
        Check(iz > 0 && double.IsFinite(iz), "请填入正值 · 横摆惯量");
        double time = d.N("maneuverTime", 5), dt = d.N("manStep", .01), delta = d.N("transientAngle", 0) * Rad / steerRatio, freq = d.N("steerHz", .5);
        string mode = d.S("event", Events[0]);
        double torque = d.N("torque", 0), ratio = d.N("brakePct", 60) / 100;
        bool track = d.S("control") == "路径跟踪" && mode is "蛇形绕桩" or "双移线";
        if (!track && mode is not ("直线制动" or "单侧路肩" or "转角时序"))
            d.Need("transientAngle", "输入转角", false);
        double trackWidth = d.N("laneW", 3), dist = d.N("laneL", 30);
        Check(time > .25 && time <= 60 && dt >= .001 && dt <= .05 && time / dt <= 20000 && freq > 0 && Abs(delta) < 1 && dist > 0, "检查时长、步长、幅值与频率");
        Check(!full || corners.Length == 4, "缺少 14 DOF 参数");
        Check(full || mode is not ("直线制动" or "制动入弯" or "加速出弯" or "单侧路肩"), "制动、加速及路肩需 14 DOF");
        if (mode is "直线制动" or "制动入弯" or "加速出弯")
            Check(torque > 0 && ratio >= 0 && ratio <= 1, "请输入正的总轮端扭矩及前轴分配");
        double[][]? history = mode == "转角时序" ? d.Curve("steering") : null;
        if (history != null)
            Check(history[0][0] <= 0 && history[^1][0] >= time && history.All(r => Abs(r[1] * Rad / steerRatio) < 1), "转角时序需覆盖整个仿真且折算前轮角幅值小于 1 rad");
        double Target(double x) => mode == "蛇形绕桩" ? trackWidth * Sin(Tau * x / dist) : trackWidth * .5 * (Tanh((x - dist * .4) * 8 / dist) - Tanh((x - dist * 1.3) * 8 / dist));
        double Control(double t, double[] s)
        {
            if (track)
            {
                double look = Max(1, s[3] * .4), err = Target(s[0] + look) - s[1];
                return Clamp(Atan(2 * L * Sin(Atan2(err, look) - s[2]) / look), -.45, .45);
            }
            if (history != null)
                return Interp(history, t) * Rad / steerRatio;
            double tau = t - .2;
            if (tau <= 0)
                return 0;
            return mode switch
            {
                "正弦转向" or "蛇形绕桩" => delta * Sin(Tau * freq * tau),
                "双移线" => tau * freq < 2 ? delta * Sin(Tau * freq * tau) * (tau * freq <= 1 ? 1 : -1) : 0,
                "直线制动" or "单侧路肩" => 0,
                "加速出弯" => delta * Clamp(2 - tau, 0, 1),
                _ => delta
            };
        }
        double[] y0 = new double[full ? 24 : 6];
        y0[3] = start;
        if (full)
            for (int i = 0; i < 4; i++)
                y0[20 + i] = start / radius;
        var fz = new double[4];
        var fx = new double[4];
        var fy = new double[4];
        var usage = new double[4];
        var travel = new double[4];
        var rate = new double[4];
        double ax = 0, ay = 0;
        double bump = d.N("kerb", 0) / 1000;
        if (mode == "单侧路肩")
            Check(bump > 0, "输入路肩高度");
        // [X,Y,ψ,u,v,r | z,θ,φ,zu₁..₄ | 对应速度 | ω₁..₄]
        void Step(double t, double[] s, double[] q)
        {
            double steer = Control(t, s), u = s[3], v = s[4], r = s[5];
            q[0] = u * Cos(s[2]) - v * Sin(s[2]);
            q[1] = u * Sin(s[2]) + v * Cos(s[2]);
            q[2] = r;
            if (!full)
            {
                double front = ca[0] * (steer - (v + a * r) / u), rear = ca[1] * (-(v - b * r) / u);
                ax = 0;
                ay = (front + rear) / m;
                q[4] = ay - u * r;
                q[5] = (front * a - rear * b) / iz;
                return;
            }
            Array.Copy(s, 6 + 7, q, 6, 7);
            double sumX = 0, sumY = 0, tor = 0, zforce = 0, pitch = 0, bank = 0;
            for (int i = 0; i < 4; i++)
            {
                travel[i] = s[9 + i] - s[6] - x[i] * s[7] - y[i] * s[8];
                rate[i] = s[16 + i] - s[13] - x[i] * s[14] - y[i] * s[15];
            }
            for (int i = 0; i < 4; i++)
            {
                var p = corners[i];
                int j = i / 2;
                double road = 0, roadV = 0;
                double tau = t - .5 - (j == 0 ? 0 : L / start);
                if (mode == "单侧路肩" && i % 2 == 0 && tau >= 0 && tau <= .18)
                {
                    road = bump * Sq(Sin(PI * tau / .18));
                    roadV = bump * PI / .18 * Sin(Tau * tau / .18);
                }
                double fs = SuspensionArchitecture.AxleForce(modal[j] ? corners[2 * j] : p, modal[j], link[j], travel[i], travel[i ^ 1], rate[i], rate[i ^ 1]);
                fz[i] = Max(0, baseF[i] + p.Kt * (road - s[9 + i]) + p.Ct * (roadV - s[16 + i]));
                q[16 + i] = (fz[i] - baseF[i] - fs) / p.U;
                double body = fs - Aero(u, i);
                zforce += body;
                pitch += x[i] * body;
                bank += y[i] * body;
                double angle = Delta(i, steer), c = Cos(angle), sn = Sin(angle);
                double wx = u - y[i] * r, wy = v + x[i] * r, longV = c * wx + sn * wy;
                double alpha = Atan2(sn * wx - c * wy, Max(.5, longV)), k = (radius * s[20 + i] - longV) / Max(1, Abs(longV));
                var tire = tires[j].Force(fz[i], alpha, k);
                Check(double.IsFinite(tire.Fx + tire.Fy), "轮胎模型输出无效");
                usage[i] = tire.Usage * 100;
                fx[i] = tire.Fx * c - tire.Fy * sn;
                fy[i] = tire.Fx * sn + tire.Fy * c;
                sumX += fx[i];
                sumY += fy[i];
                tor += x[i] * fy[i] - y[i] * fx[i];
                double drive = t < .2 ? 0 : mode switch
                {
                    "直线制动" or "制动入弯" => -torque * Clamp(s[20 + i] * 5, -1, 1),
                    "加速出弯" => torque,
                    _ => 0
                };
                q[20 + i] = (drive * (j == 0 ? ratio : 1 - ratio) / 2 - radius * tire.Fx) / wheelJ;
            }
            ax = sumX / m;
            ay = sumY / m;
            q[3] = ax + r * v;
            q[4] = ay - r * u;
            q[5] = tor / iz;
            q[13] = zforce / ms;
            q[14] = (pitch + sumX * h) / iy;
            q[15] = (bank + sumY * h) / ix;
        }
        int n = y0.Length;
        var k1 = new double[n];
        var k2 = new double[n];
        var k3 = new double[n];
        var k4 = new double[n];
        var tmp = new double[n];
        double timeNow = 0;
        List<double[]> rows = [];
        // 轮速短时间常数要求限步长；输出步长和内积分分开。
        for (int j = 0; j <= time / dt; j++)
        {
            if (j % 3 == 0)
                ctrl.Tick(j * dt / time);
            double target = j * dt;
            while (timeNow < target - 1e-12 && y0[3] > 1)
            {
                double step = Min(target - timeNow, full ? Min(.0005, .00006 * y0[3]) : .002);
                void Mid(double[] k, double h)
                {
                    for (int r = 0; r < n; r++)
                        tmp[r] = y0[r] + h * k[r];
                }
                Step(timeNow, y0, k1);
                Mid(k1, step / 2);
                Step(timeNow + step / 2, tmp, k2);
                Mid(k2, step / 2);
                Step(timeNow + step / 2, tmp, k3);
                Mid(k3, step);
                Step(timeNow + step, tmp, k4);
                for (int r = 0; r < n; r++)
                    y0[r] += step / 6 * (k1[r] + 2 * k2[r] + 2 * k3[r] + k4[r]);
                timeNow += step;
            }
            if (y0[3] <= 1)
                break;
            Check(y0.All(double.IsFinite) && Abs(y0[4]) < y0[3], "超出小侧偏模型或积分发散");
            Step(timeNow, y0, k1);
            List<double> row = [timeNow, y0[0], y0[1], y0[2] / Rad, y0[3] * 3.6, Control(timeNow, y0) / Rad, y0[5] / Rad, Atan2(y0[4], y0[3]) / Rad, ay / G, ax / G];
            if (full)
                row.AddRange([y0[8] / Rad, y0[7] / Rad, y0[15] / Rad, y0[14] / Rad, .. fz, .. fx, .. fy, .. usage, .. travel.Select(v => 1000 * v), .. y0.Skip(20)]);
            if (full)
                row.Add(d.N("clear", 0) + 1000 * Enumerable.Range(0, 4).Min(i => y0[6] + x[i] * y0[7] + y[i] * y0[8]));
            rows.Add(row.ToArray());
        }
        Check(rows.Count > 1, "未到有效采样时刻");
        List<string> names = ["时间 s", "X m", "Y m", "航向 °", "车速 km/h", "前轮转角 °", "横摆 °/s", "质心侧偏 °", "横向 g", "纵向 g"];
        if (full)
        {
            names.AddRange(["侧倾 °", "俯仰 °", "侧倾速率 °/s", "俯仰速率 °/s"]);
            foreach (string metric in new[] { "Fz N", "Fx N", "Fy N", "利用率 %", "行程 mm", "轮速 rad/s" })
                names.AddRange(Corners.Select(c => c + " " + metric));
        }
        if (full)
            names.Add("角点余隙 mm");
        string note = (full ? "14 DOF" : "单轨线性化") + " · " + mode + (track ? " / 路径跟踪" : " / 开环");
        if (tires.Any(t => t.Outside))
            note += " · 越出轮胎有效域，结果仅供排查";
        if (y0[3] <= 1)
            note += " · 低速终止";
        if (full && d.S("clear") == "")
            note += " · 未填静态离地，余隙列为角点位移";
        return new(names.ToArray(), rows, note);
    }
}
