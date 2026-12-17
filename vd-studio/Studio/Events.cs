namespace VD;

// 距离域点质量模型。路径按弧长等分，速度平方为状态量，力取轮端合力。
public static class Events
{
    public static readonly string[] Names = ["八字绕环", "直线加速", "高速避障", "耐久测试"];
    public static Table Run(Design d, int mode, RunControl control)
    {
        Check(mode >= 0 && mode < 4, "未知赛项");
        double lat = mode == 1 ? G : d.Need("evLat", "横向极限") * G, cap = d.Need("evCap", "车速上限") / 3.6;
        if (mode == 0)
        {
            var rows = new List<double[]>();
            foreach (var side in new[] { "evRight", "evLeft" })
            {
                double radius = d.Need(side, "计时圈轨迹半径");
                double v = Min(cap, Sqrt(lat * radius));
                rows.Add([rows.Count + 1, Tau * radius / v, v * 3.6, v * v / radius / G, radius]);
            }
            return new(["方向编号", "圈时 s", "车速 km/h", "横向加速度 g", "半径 m"], rows, $"右圈 {F(rows[0][1])} s   左圈 {F(rows[1][1])} s   ·   平均 {F(rows.Average(r => r[1]))} s   ·   等速圆周，不含换向与罚时");
        }
        bool endurance = mode == 3;
        double mass = Corners.Sum(c => d.Need(c + "w", "整车轴荷"));
        var capacity = EventCapacity.From(d, mode, cap * 3.6, mass);
        double drag = d.N("evDrag", 0), rho = d.N("evRho", 1.225), rr = d.N("evRR", 0);
        double step = d.N("evStep", .5);
        Check(step > 0 && rho > 0 && drag >= 0 && rr >= 0, "请检查距离步长、空气密度与阻力");
        var track = mode == 1 ? new[] { new[] { 0d, 0 }, new[] { d.Need("evLength", "直线距离"), 0 } } : d.Curve(endurance ? "evEnd" : "evCross");
        double length = track[^1][0];
        double loops = endurance ? d.Need("evLaps", "耐久圈数") : 1;
        Check(track[0][0] == 0 && loops == Floor(loops) && loops <= 1000, "距离从零开始，圈数为 1 至 1000 的整数");
        Check(!endurance || Abs(track[0][1] - track[^1][1]) < 1e-6, "耐久单圈首末曲率应相同");
        int laps = (int)loops;
        Check(length > 0 && Ceiling(length / step) * laps <= 100000, "请检查距离与步长，总步数至多 10 万");
        int n = Max(2, (int)Ceiling(length / step)), count = n * laps;
        for (int i = 1; i < track.Length; i++)
            Check(track[i][0] - track[i - 1][0] >= length / n - 1e-9, "步长大于轨迹最短采样间距，请减小距离步长");
        double ds = length / n;
        double efficiency = endurance ? d.Need("evEff", "驱动效率") / 100 : 1, regen = endurance ? d.N("evRegen", 0) / 100 : 0;
        double aux = endurance ? d.N("evAux", 0) : 0, energy = endurance ? d.Need("evEnergy", "可用电量") : 0;
        Check(efficiency <= 1 && regen >= 0 && regen <= 1 && aux >= 0, "效率和回收比例不能超过 100%，辅机功率不能为负");
        var k = new double[count + 1];
        var u = new double[count + 1];
        for (int i = 0; i <= count; i++)
        {
            k[i] = Interp(track, i == count ? length : (i % n) * ds);
            u[i] = Min(cap * cap, lat / Max(1e-12, Abs(k[i])));
        }
        double Loss(double v2) => mass * G * rr + .5 * rho * drag * v2;
        double Available(int i, double v2) => Sqrt(Max(0, 1 - Sq(k[i] * v2 / lat)));
        Check(capacity.Drive(0, 1) > Loss(0), "起步牵引力不足以克服滚阻");
        // 保持匀速也要给克服阻力预留一部分轮胎纵向力。
        for (int i = 0; i <= count; i++)
        {
            bool Hold(double w) => Loss(w) <= capacity.Drive(Sqrt(w), Available(i, w));
            if (Hold(u[i]))
                continue;
            double lo = 0, hi = u[i];
            for (int j = 0; j < 42; j++)
            {
                double mid = (lo + hi) / 2;
                if (Hold(mid))
                    lo = mid;
                else
                    hi = mid;
            }
            u[i] = lo;
        }
        u[0] = 0;
        // 前向牵引和反向制动交替传播，跨圈保持速度连续。
        bool done = false;
        for (int pass = 0; pass < 40; pass++)
        {
            double maxChange = 0;
            for (int i = 0; i < count; i++)
            {
                if (i % 500 == 0)
                    control.Tick((pass + (double)i / count) / 40);
                double next = u[i + 1];
                if (next > u[i])
                {
                    // 对区间牵引功作约束，避免跨越功率拐点时高估轮端功率。
                    double lo = u[i], hi = next;
                    for (int iter = 0; iter < 30; iter++)
                    {
                        double mid = (lo + hi) / 2;
                        double required = mass * (mid - u[i]) / (2 * ds) + Loss((mid + u[i]) / 2);
                        double limit = capacity.Drive((Sqrt(mid) + Sqrt(u[i])) / 2, Available(i, u[i]));
                        if (required <= limit)
                            lo = mid;
                        else
                            hi = mid;
                    }
                    next = hi;
                }
                Check(next > 0, "牵引力不足或步长过大，车辆无法通过该路段");
                maxChange = Max(maxChange, u[i + 1] - next);
                u[i + 1] = Min(u[i + 1], next);
            }
            for (int i = count - 1; i > 0; i--)
            {
                double prev = u[i + 1] + 2 * ds * (capacity.Brake(Sqrt(u[i + 1])) * Available(i + 1, u[i + 1]) + Loss(u[i + 1]) / mass);
                maxChange = Max(maxChange, u[i] - prev);
                u[i] = Min(u[i], prev);
            }
            if (maxChange < 1e-7)
            {
                done = true;
                break;
            }
        }
        Check(done, "速度包络未收敛，请减小步长或检查赛道曲率");
        var result = new List<double[]>();
        double time = 0, used = 0, peak = 0, first = -1;
        for (int i = 0; i <= count; i++)
        {
            double v = Sqrt(u[i]), ax = 0, kw = 0;
            if (i > 0)
            {
                double dt = 2 * ds / (v + Sqrt(u[i - 1]));
                time += dt;
                ax = (u[i] - u[i - 1]) / (2 * ds);
                kw = (mass * ax + Loss((u[i] + u[i - 1]) / 2)) * ds / dt / 1000;
                used += ((kw >= 0 ? kw / efficiency : kw * regen) + aux) * dt / 3600;
                peak = Max(peak, used);
                if (endurance && used > energy && first < 0)
                    first = i * ds;
            }
            double[] row = [i * ds, v * 3.6, time, ax / G, k[i] * u[i] / G, kw, k[i]];
            if (endurance)
                row = [.. row, used, energy - used, Max(1, Ceiling(i / (double)n))];
            result.Add(row);
        }
        string[] head = ["累计距离 m", "车速 km/h", "累计时间 s", "纵向 g", "横向 g", "区间轮端功率 kW", "曲率 1/m"];
        string note = $"静止起步 · {F(time)} s   末速 {F(Sqrt(u[^1]) * 3.6)} km/h   步长 {F(ds)} m";
        if (endurance)
        {
            head = [.. head, "净用电 kWh", "剩余电量 kWh", "圈号"];
            note += $"   {laps} 圈 · 最低余量 {F(energy - peak)} kWh" + (first < 0 ? "" : " · 电量不足，约 " + F(first) + " m 后仅为需求预测");
        }
        return new(head, result, note + (capacity.FromMap ? " · 轮端能力表" : " · 恒力/恒功率估算") + " · 未计罚时");
    }
}
