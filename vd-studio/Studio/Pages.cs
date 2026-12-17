namespace VD;

public partial class Studio
{
    void BarPage()
    {
        AxisPicker(main);
        WrapPanel r;
        string c = corner < 2 ? "f" : "r", key = c == "f" ? "前杆" : "后杆";
        var sp = Card(main, "侧倾预算", "刚性轮胎与车身的简化模型，输入簧上质心至侧倾轴的垂距。分配比仅表示弹性侧倾刚度。");
        Fields(sp, "rollh:力臂 mm|gradient:目标 °/g（绝对值）|share:前轴刚度占比 %|bf:前杆轮端 N·m/°|br:后杆轮端 N·m/°");
        var result = Put(sp, new StackPanel());
        double Target()
        {
            double total = Enumerable.Range(0, 4).Sum(i => Mass(D, i)) * G * D.N("rollh") / 1000 / D.N("gradient"), portion = D.N("share") / 100;
            double spring = SuspensionArchitecture.Roll(D, corner, false);
            double goal = total * (c == "f" ? portion : 1 - portion) - spring;
            result.Children.Clear();
            Items(result, [new("目标总刚度", total, "N·m/°", "ms g h / 梯度"), new("本轴弹簧", spring, "N·m/°", "[t/2, −t/2] K [t/2, −t/2]ᵀ × π/180"), new("本轴所需防倾杆", goal, "N·m/°", "目标轴刚度 − 弹簧贡献")]);
            double front = SuspensionArchitecture.Roll(D, 0);
            double rear = SuspensionArchitecture.Roll(D, 2);
            Items(result, [new("当前整车刚度", front + rear, "N·m/°", "前后弹簧及防倾杆轮端贡献之和"), new("当前前轴分配", 100 * front / (front + rear), "%", "前轴弹性刚度 / 整车弹性刚度"), new("估算侧倾梯度", Enumerable.Range(0, 4).Sum(i => Mass(D, i)) * G * D.N("rollh") / 1000 / (front + rear), "°/g", "簧上质量 × g × 力臂 / 总侧倾刚度")]);
            if (double.IsFinite(front + rear) && front + rear > 0)
                Distribution(result, front / (front + rear), "前轴", "后轴", "请检查两轴刚度");
            if (goal < 0)
                Hint(result, "主簧已超过目标轴刚度，请调整设计。", "warn");
            return goal;
        }
        recalc = () => Target();
        sp = Card(main, "三维梁初算", "两端等长力臂、圆截面、两处轴承。Z 型按反向摇臂传动。仅校核静强度，不包含焊缝与疲劳。");
        r = Row(sp);
        Choice(r, c + "type", "形式", ["U", "Z"]);
        Field(r, c + "material", "材料");
        Fields(sp, $"{c}E:弹性模量 GPa|{c}G:剪切模量 GPa|{c}yield:屈服 MPa|{c}length:扭杆长度 mm|{c}lever:力臂 mm|{c}support:轴承距端部 mm|{c}ratio:轮跳 / 连杆位移|{c}force:单端连杆力 N|{c}inner:内径 mm:0|{c}min:起始外径 mm|{c}max:终止外径 mm|{c}step:步长 mm:1");
        Formula(sp, "J = π (D⁴ − d⁴) / 32     σᵥ = √(σ² + 3τ²)", "截面采用 SI 单位求解。安全系数为材料屈服强度除以最大等效应力。");
        Btn(sp, "扫描外径并匹配", () =>
        {
            double x = D.Need(c + "min"), y = D.Need(c + "max"), dx = D.Need(c + "step");
            Check(y >= x && (y - x) / dx < 1000, "外径扫描限 1000 点");
            var rows = Enumerable.Range(0, (int)Floor((y - x) / dx + 1e-8) + 1).Select(i => Beam.Solve(D, c, x + i * dx)).ToList();
            D.Record(key, new(Beam.Head, rows));
            Touch();
            ShowPage(5, true);
        }, true);
        if (Result(key, out var t))
        {
            double target = TargetValue();
            var row = t.Rows.MinBy(z => Abs(z[1] - target))!;
            double TargetValue()
            {
                double v = Target();
                return double.IsFinite(v) ? v : 0;
            }
            var card = Card(main, "候选尺寸", "按轮端目标最近排序，目标缺失时显示最小刚度。");
            var options = t.Rows.OrderBy(z => Abs(z[1] - target)).ToList();
            var labels = options.Select((z, i) => $"{i + 1}   Ø {F(z[0])} mm     {F(z[1])} N·m/°     静安全系数 {F(z[7])}").ToList();
            var selector = Put(card, new StackPanel());
            var readout = Put(card, new StackPanel());
            void Display()
            {
                readout.Children.Clear();
                if (row[7] < 1)
                    Hint(readout, "初算等效应力超过屈服强度，请重新设计。", "warn");
                Items(readout, t.Head.Select((label, i) => new Item(label, row[i], "", "空间梁单元计算，详见模型说明")));
            }
            Combo(selector, labels, labels[0], name => { row = options[labels.IndexOf(name)]; Display(); }, 430);
            Display();
            Btn(card, "应用此轮端刚度到仿真", () => { Check(D.Current(key, t), "请重新计算"); Edit(() => D.Set("b" + c, row[1].ToString("R"))); });
            Graph(card, t);
        }
    }
    bool Result(string key, out Table t)
    {
        bool exists = D.Results.TryGetValue(key, out t!);
        if (exists && !D.Current(key, t))
            Hint(main, "输入已改变 · 以下为历史结果，请重新计算后再应用。", "warn");
        return exists;
    }
    void Frequency()
    {
        Corner(main);
        var sp = Card(main, "四分之一车   /   线性扫频", "沿用所选角的弹簧、轮胎和等效阻尼比。可在对比页叠加多个方案。");
        Fields(sp, "frequencyLow:起始 Hz:0.1|frequencyHigh:截止 Hz:80");
        Formula(sp, "(K + iωC − ω² M) q = [0, (kₜ + iωcₜ) zᵣ]ᵀ", "每 1 mm 路面谐波输入，501 个对数频点。台架曲线使用原点附近等效阻尼。");
        Btn(sp, "计算频响", () => { D.Record("频响 " + Corners[corner], new AxlePoint(D, corner).Bode(D.N("frequencyLow", .1), D.N("frequencyHigh", 80))); Touch(); ShowPage(6, true); }, true);
        if (Result("频响 " + Corners[corner], out var t))
            Graph(Card(main, "Bode"), t);
        var massBox = Card(main, "质量敏感性", "保持轮心刚度与轮心阻尼不变，对比质量变化前后的响应。");
        Fields(massBox, "deltaMs:簧上变化 kg:0|deltaMu:簧下变化 kg:0");
        string name = "质量对照 " + Corners[corner];
        Btn(massBox, "计算敏感性", () =>
        {
            var a = new AxlePoint(D, corner);
            var b = new AxlePoint(D, corner);
            b.M += D.N("deltaMs", 0);
            b.U += D.N("deltaMu", 0);
            Check(b.M > 0 && b.U > 0, "变化后质量必须为正");
            var t = a.Bode(D.N("frequencyLow", .1), D.N("frequencyHigh", 80));
            D.Record(name, new(["Hz", "原位移比", "新位移比", "原动载 N/mm", "新动载 N/mm"], t.Rows.Select(z => { var y = b.Response(z[0]); return new[] { z[0], z[1], y[1], z[5], y[5] }; }).ToList()));
            Touch();
            ShowPage(6, true);
        });
        if (Result(name, out var compare))
            Graph(massBox, compare);
    }
    void Simulation()
    {
        Corner(main);
        var p = Card(main, "仿真设置", "2 DOF 使用当前单角，4 DOF 合并同轴轮跳，7 DOF 使用全部四角。初始为静平衡，外部载荷在起始时施加。");
        var r = Row(p);
        Choice(r, "model", "模型", ["7 DOF", "4 DOF", "2 DOF"]);
        Choice(r, "exc", "道路输入", ["正弦", "扫频", "凸包", "连续路肩", "阶跃", "斜坡", "随机路面", "四轮轮迹"]);
        Fields(p, "verticalSpeed:车速 km/h|time:时长 s:3|dt:采样步长 s:0.002|tol:积分容差:1e-6|amp:幅值 mm|hz:频率 Hz:1|end:扫频终点 Hz:20|dur:凸包宽度 / 阶跃时刻 s:0.2|verticalAx:纵向加速度 g|verticalAy:横向加速度 g");
        if (D.S("exc") == "随机路面")
            Fields(p, "psd:Gd(0.1) ×10⁻⁶ m³|rho:左右相关系数:1|roadSeed:随机种子:1");
        if (D.S("exc") == "四轮轮迹")
        {
            Field(p, "road", "时间 s 及 FL、FR、RL、RR 位移 mm", "", 500, 4);
            Btn(p, "导入轮迹表", () => ImportCurve("road", 5));
        }
        Formula(p, "M q̈ = ΣF(q, q̇, t)    ·    τ = L / v", "正侧倾左侧升高，正俯仰抬头。四轮轮迹使用文件内时间关系。");
        int selected = corner;
        Controls(p, "运行仿真", () => Job("时域", (s, w) => new Dynamics(s, selected).Run(w)));
        if (Result("时域", out var t))
        {
            var box = Card(main, "时域响应");
            Summary(box, t);
            if (t.Rows.Any(z => Enumerable.Range(0, (z.Length - 9) / 4).Any(i => z[10 + 4 * i] <= 0)))
                Hint(box, "检测到模型轮荷降至零，请检查工况与接地状态。", "warn");
            if (t.Rows.Min(z => z[8]) < Parse(t.Input!.GetValueOrDefault("minclear")))
                Hint(box, "最低离地低于约束", "warn");
            if (t.Rows.Max(z => z[7]) > Parse(t.Input!.GetValueOrDefault("maxtravel")))
                Hint(box, "最大行程超出约束", "warn");
            Graph(box, t);
        }
    }
    void Summary(Panel p, Table t)
    {
        Items(p, [new("动载系数 RMS", Rms(t.Rows.Select(r => r[6])), "", "各轮动载除静载后均方根"), new("垂向 RMS", Rms(t.Rows.Select(r => r[2])), "m/s²", "车身垂向加速度均方根"), new("最大行程", t.Rows.Max(r => r[7]), "mm", "四角绝对行程的最大值")]);
    }
    void Optimization()
    {
        int study = Search.Study(D);
        var objectives = Search.Objectives(study);
        var p = Card(main, "设计空间", "使用相应分析页的输入和整车约束。稳态仅扫描偏频、主簧及杆件。14 DOF 排除离地、低速终止与轮胎域外的候选。");
        Segments(p, Search.Studies, study, index => Edit(() =>
        {
            if (index == study)
                return;
            D.Set("scopeOpt", Search.Studies[index]);
            D.Set("goal1", Search.Objectives(index)[0]);
            D.Set("goal2", Search.Objectives(index)[1]);
        }));
        var r = Row(p);
        Choice(r, "method", "方法", ["单变量", "二维网格", "NSGA-II"]);
        Choice(r, "var1", "变量 X", Search.Vars.Keys.ToArray());
        Choice(r, "var2", "变量 Y", Search.Vars.Keys.Skip(1).Append(Search.Vars.Keys.First()).ToArray());
        Fields(p, "xlo:X 下限|xhi:X 上限|ylo:Y 下限|yhi:Y 上限|num:每轴点数 / 种群:8|gen:代数:5|searchSeed:种子:1");
        r = Row(p);
        Choice(r, "goal1", "目标 A", objectives, 190);
        Choice(r, "goal2", "目标 B", objectives.Skip(1).Append(objectives[0]).ToArray(), 190);
        Formula(p, "RMS = √(Σ xᵢ² / N)", "最小离地取最大，其余目标取最小。仅将满足全部已填写约束的候选列入前沿。");
        Controls(p, "启动搜索", () => Job("优化", Search.Run));
        if (Result("优化", out var t))
        {
            var card = Card(main, "候选方案", t.Note);
            var opts = t.Rows.Select((x, i) => (x, i)).Where(a => a.x[8] == 1).OrderByDescending(z => z.x[9]).ToList();
            if (opts.Any())
            {
                var names = opts.Select(o => $"#{o.i + 1}   {(o.x[9] == 1 ? "★" : " ")}  {F(o.x[0])} / {F(o.x[1])}     {t.Head[2]} {F(o.x[2])}   {t.Head[3]} {F(o.x[3])}").ToList();
                int chosen = 0;
                Combo(card, names, names[0], s => chosen = names.IndexOf(s), 450);
                Btn(card, "复制方案并应用候选值", () =>
                {
                    Check(D.Current("优化", t), "请重新计算");
                    var o = opts[chosen].x;
                    Duplicate();
                    Search.Apply(D, t.Head[0], o[0]);
                    if (t.Head[1] != "固定")
                        Search.Apply(D, t.Head[1], o[1]);
                    ShowPage(10);
                });
            }
            Graph(card, t, 2);
        }
    }
}


