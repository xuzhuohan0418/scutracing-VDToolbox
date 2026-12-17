namespace VD;

public partial class Studio
{
    void TirePage()
    {
        AxisPicker(main);
        int j = corner / 2;
        string s = j == 0 ? "FT" : "RT";
        var (input, output) = Split();
        var p = Card(input, "轮胎数据");
        Choice(p, s + "mode", "模型来源", Tire.Modes, 222);
        switch (D.S(s + "mode", Tire.Modes[0]))
        {
            case "简化模型":
                Fields(p, $"{s}ref:参考载荷 N|{s}mu:峰值附着系数|{s}ca:侧偏刚度 N/rad|{s}cx:纵滑刚度 N|{s}exp:载荷指数:0|{s}trail:可选拖距 mm");
                Formula(p, "μ = μ₀ (Fᶻ / F₀)⁻ⁿ", "刚度为参考载荷下单胎值，联合力按 tanh 饱和。");
                break;
            case "力表":
                Hint(p, "规则网格依次为 Fz N、α °、κ 小数、γ °、Fx N、Fy N、Mz N·m。无数据的力列留空。");
                Btn(p, "导入 CSV / Excel", () =>
                {
                    var rows = ReadFile();
                    if (rows == null)
                        return;
                    Edit(() => { D.Set(s + "grid", string.Join("\n", rows.Skip(1).Select(r => string.Join("\t", r.Concat(Enumerable.Repeat("", 7)).Take(7))))); new Tire(D, j); });
                }, true);
                Field(p, s + "camber", "外倾角 °", "0");
                break;
            default:
                Hint(p, "MF 5.2 / 6.1 / 6.2，标准 SI 参数，稳态力子集。");
                Btn(p, "导入 .tir", () =>
                {
                    var dlg = new OpenFileDialog { Filter = "Magic Formula|*.tir" };
                    if (dlg.ShowDialog() != true)
                        return;
                    Edit(() => { D.Set(s + "tir", File.ReadAllText(dlg.FileName)); D.Set(s + "file", Path.GetFileName(dlg.FileName)); new Tire(D, j); });
                }, true);
                Hint(p, D.S(s + "file", "尚未选择文件"));
                Field(p, s + "camber", "外倾角 °", "0");
                Field(p, s + "psi", "可选胎压 kPa");
                break;
        }
        Btn(p, "复制轮胎至另一轴", () => Edit(() => { foreach (var key in "mode ref mu ca cx exp trail camber psi file grid tir".Split()) D.Set((j == 0 ? "RT" : "FT") + key, D.S(s + key, key == "mode" ? Tire.Modes[0] : "")); }));
        p = Card(input, "试验工况");
        string[] metrics = ["侧向力", "纵向力", "回正力矩", "侧偏刚度", "载荷敏感性", "外倾角响应", "联合滑移包络", "三维轮胎力"];
        Choice(p, "tyMetric", "分析类型", metrics, 222);
        if (D.S("tyMetric") == metrics[7])
            Choice(p, "surface", "曲面纵轴", ["Fy", "Fx"]);
        Fields(p, "testLoad:试验 Fz N|testAngle:侧偏半程 °:12|testSlip:滑移半程 %:20");
        Formula(p, "Cα = ∂Fᵧ / ∂α  | α = 0", "正侧偏需求对应向左的正力，κ 为驱动正、制动负。");
        recalc = () =>
        {
            output.Children.Clear();
            var q = Card(output, "特性分析");
            try
            {
                var tire = new Tire(D, j);
                Hint(q, tire.Label + "    " + (tire.Combined ? "联合滑移" : "纯滑移") + "   ·   " + (tire.Align ? "含 Mz" : "无 Mz"), "ok");
                double z = D.N("testLoad", D.N(Corners[corner] + "w") * G), alpha = D.N("testAngle", 12), slip = D.N("testSlip", 20);
                Check(z > 0 && alpha > 0 && slip > 0, "请输入试验载荷或先填写整车配重。");
                int metric = Array.IndexOf(metrics, D.S("tyMetric", metrics[0]));
                if (metric == 7)
                {
                    Check(tire.Combined, "此模型无法计算联合滑移");
                    var data = new double[33, 33];
                    string axis = D.S("surface", "Fy");
                    var surface = new List<double[]>();
                    for (int l = 0; l < 33; l++)
                        for (int r = 0; r < 33; r++)
                        {
                            double a = (l - 16) * alpha / 16, k = (r - 16) * slip / 16;
                            var force = tire.Force(z, a * Tire.Deg, k / 100);
                            data[l, r] = axis == "Fy" ? force.Fy : force.Fx;
                            Check(double.IsFinite(data[l, r]), "曲面出现非有限值，请检查联合滑移系数。");
                            surface.Add([a, k, force.Fx, force.Fy]);
                        }
                    Put(q, new ForceSurface { Data = data, Alpha = alpha, Slip = slip, Axis = axis });
                    Hint(q, $"{axis}  {F(data.Cast<double>().Min())} 至 {F(data.Cast<double>().Max())} N   ·   α ±{F(alpha)}° × κ ±{F(slip)}%\n左右拖动旋转，悬停查看网格值。" + (tire.Outside ? "含域外点，仅供排查。" : ""));
                    Btn(q, "导出曲面 CSV", () => Output("csv", file => DataFiles.Csv(file, new(["α °", "κ %", "Fx N", "Fy N"], surface))));
                    Mini(output, "零纵滑侧向特性", tire.Explore(z, 0, alpha, slip));
                    return;
                }
                var t = tire.Explore(z, metric, alpha, slip);
                Graph(q, t);
                if (tire.HasY)
                    Formula(q, "Cα ≈ ΔFᵧ / Δα", $"Fz = {F(z)} N    ·    {F(tire.Slope(z))} N/rad");
                if (metric == 6)
                {
                    var a = tire.Explore(z, 0, alpha, slip).Rows.Max(r => Abs(r[1]));
                    var b = tire.Explore(z, 1, alpha, slip).Rows.Max(r => Abs(r[1]));
                    if (a > 0 && b > 0)
                        Mini(output, "摩擦椭圆近似", new(["Fx N", "上界 Fy N", "下界 Fy N"], Enumerable.Range(-100, 201).Select(i =>
                        {
                            double x = i / 100d, y = a * Sqrt(Max(0, 1 - x * x));
                            return new[] { x * b, y, -y };
                        }).ToList(), $"(Fx / {F(b)})² + (Fy / {F(a)})² = 1，按扫描范围内纯滑移峰值构造，仅用于对照。"), 1, 2);
                }
                if (metric == 5)
                    Hint(q, "固定侧偏角为扫描半程的一半。");
                Btn(q, "保存到报告", () => { D.Record("轮胎" + (j == 0 ? "前" : "后") + metrics[metric], t); Touch(); Say("轮胎曲线已保存"); });
                if (metric != 4 && tire.HasY)
                    Mini(output, "载荷敏感性", tire.Explore(z, 4, alpha, slip));
            }
            catch (ArgumentException e) { Hint(q, e.Message, "warn"); }
        };
    }
    void DrivePage(bool transient)
    {
        string key = transient ? "瞬态" : "稳态";
        var (input, output) = Split();
        var p = Card(input, transient ? "瞬态工况" : "稳态工况");
        if (transient)
        {
            Choice(p, "handlingModel", "操稳模型", ["线性单轨", "14 DOF"], 210);
            Choice(p, "event", "输入", Handling.Events, 210);
            string mode = D.S("event");
            if (mode is "蛇形绕桩" or "双移线")
            {
                Choice(p, "control", "控制方式", ["开环", "路径跟踪"]);
                Fields(p, "laneW:偏移 m:3|laneL:路径尺度 m:30");
            }
            if (mode == "转角时序")
            {
                Field(p, "steering", "时间 s、转角 °（覆盖全程）", "", 235, 4);
                Btn(p, "导入转角", () => ImportCurve("steering", 2));
            }
            if (mode is "直线制动" or "制动入弯" or "加速出弯")
                Fields(p, "torque:总轮端扭矩 N·m|brakePct:前轴比例 %:60");
            if (mode == "单侧路肩")
                Field(p, "kerb", "左侧路肩 mm");
            Fields(p, "maneuverTime:时长 s:5|manStep:输出步长 s:0.01|steerHz:转向频率 Hz:0.5");
            if (D.S("handlingModel") == "14 DOF")
                Fields(p, "wheelJ:单轮惯量 kg·m²|rollingRadius:有效滚动半径 mm|Ix:侧倾惯量 kg·m²|Iy:俯仰惯量 kg·m²");
        }
        else
        {
            Choice(p, "trim", "扫描", ["定半径升速", "定速转角"], 208);
            if (D.S("trim", "定半径升速") == "定半径升速")
                Fields(p, "turnR:半径 m|vmin:起始速度 km/h");
        }
        string prefix = transient ? "transient" : "steady";
        Fields(p, $"{prefix}Speed:车速 km/h|{prefix}Angle:输入转角 °|sr:转向传动比:1");
        if (transient)
            Field(p, "Iz", "横摆惯量 kg·m²");
        Formula(p, transient ? "Iᶻ ṙ = Σ(x Fᵧ − y Fₓ)" : "Σ Fᵧ = m v r    Σ Mᶻ = 0", "转向比为 1 时直接输入前轮角。左转为正。");
        Controls(p, "运行" + key + "分析", () => Job(key, (s, w) =>
        {
            bool full = transient && s.S("handlingModel") == "14 DOF";
            var car = new Handling(s, full, transient);
            return transient ? car.Run(full, w) : car.Trim(s.S("trim", "定半径升速") == "定半径升速", w);
        }));
        Btn(p, "配置轮胎", () => ShowPage(13));
        Btn(p, "配置配重与惯量", () => ShowPage(1));
        if (!D.Results.TryGetValue(key, out var t))
        {
            var guide = Card(output, "计算前检查");
            Hint(guide, transient ? "线性单轨适用于小侧偏。14 DOF 需要四角垂向参数、轮胎联合滑移和车轮转动惯量。" : "定圆计算随车速求解转角与质心侧偏。需完成前后轴主簧、侧倾刚度与轮胎垂向刚度设计。");
            for (int j = 0; j < 2; j++)
            {
                try
                {
                    Hint(guide, (j == 0 ? "前轴" : "后轴") + "    " + new Tire(D, j).Label, "ok");
                }
                catch (ArgumentException e) { Hint(guide, (j == 0 ? "前轴" : "后轴") + "    " + e.Message, "warn"); }
            }
            return;
        }
        var result = Card(output, "工况结果", t.Note);
        if (!D.Current(key, t))
            Hint(result, "输入已变更，以下为历史快照", "warn");
        if (!transient)
        {
            Formula(result, "Kᵤ = [δ − atan(Lr/v)] / (aᵧ/g)", $"最大求解横向加速度   {F(t.Rows.Max(r => Abs(r[1])))} g");
            Graph(result, t, 5);
            HandlingCrossCheck(output, t);
            Mini(output, "姿态与轮胎负荷", t, 6);
            Mini(output, "四轮载荷", t, 10, 11);
            return;
        }
        var rows = t.Rows;
        bool detailed = t.Head.Length >= 38;
        var scene = Put(result, new Replay { Run = t, Height = 184 });
        var label = Put(result, Txt("", 13));
        var slider = Put(result, new Slider { Minimum = 0, Maximum = rows.Count - 1, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new(0, 10, 0, 8) });
        var toolbar = Row(result);
        animation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        animation.Tick += (_, _) => { if (slider.Value >= slider.Maximum) { animation.Stop(); return; } slider.Value += Max(1, Round(.033 / (rows[1][0] - rows[0][0]))); };
        Btn(toolbar, "播放 / 暂停", () => { if (slider.Value >= slider.Maximum) slider.Value = 0; animation.IsEnabled = !animation.IsEnabled; }, true);
        Btn(toolbar, "回到起点", () => { animation.Stop(); slider.Value = 0; });
        var plots = new List<Plot>();
        foreach (int col in detailed ? new[] { 6, 7, 8, 10, 14, 26 } : new[] { 6, 7, 8 })
        {
            var chart = Put(result, new Plot(t, col) { Height = 184, Second = col is 10 or 14 ? col + 1 : -1 });
            chart.PointChanged = x => slider.Value = Round(x / rows[1][0]);
            plots.Add(chart);
        }
        void Frame()
        {
            int j = (int)slider.Value;
            var r = rows[j];
            scene.Frame = j;
            scene.InvalidateVisual();
            label.Text = $"{r[0]:0.00} s   ·   {r[4]:0.0} km/h   ·   横摆 {r[6]:0.00} °/s   ·   {r[8]:0.000} g";
            if (detailed)
                label.Text += $"\n侧倾 {F(r[10])}°   俯仰 {F(r[11])}°\n轮荷 N    " + string.Join("    ", r.Skip(14).Take(4).Select(v => v.ToString("0")));
            foreach (var plot in plots)
            {
                plot.Marker = r[0];
                plot.InvalidateVisual();
            }
        }
        Frame();
        slider.ValueChanged += (_, _) => Frame();
        string stats = $"质心侧偏峰值 {F(rows.Max(r => Abs(r[7])))}°";
        if (detailed)
            stats += $"\n侧倾峰值 {F(rows.Max(r => Abs(r[10])))}°   俯仰峰值 {F(rows.Max(r => Abs(r[11])))}°   轮荷为零累计 {F(rows.Count(r => r.Skip(14).Take(4).Min() <= 0) * rows[1][0])} s";
        if (t.Input!.GetValueOrDefault("event", Handling.Events[0]) == Handling.Events[0] && Abs(rows[^1][6]) > 1e-6)
        {
            double end = rows[^1][6], t10 = rows.First(r => r[6] / end >= .1)[0], t90 = rows.First(r => r[6] / end >= .9)[0];
            double settle = rows.Last(r => Abs(r[6] / end - 1) > .02)[0] + rows[1][0] - .2;
            stats += $"\n以末值估计   10–90% 上升 {F(t90 - t10)} s    超调 {F(100 * (rows.Max(r => r[6] / end) - 1))}%    2% 稳定 {F(settle)} s";
        }
        Hint(result, stats);
        Graph(Card(output, "通道与导出"), t, 6);
    }
}
