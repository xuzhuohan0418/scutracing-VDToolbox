namespace VD;

public partial class Studio
{
    void Overview()
    {
        var hero = Card(main);
        var grid = Put(hero, new Grid());
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new());
        var col = Put(grid, new StackPanel { Margin = new(5, 6, 0, 4) });
        Put(col, Txt("V E H I C L E   D Y N A M I C S    /    0.9.3", 12, "blue", true));
        Put(col, Txt(project.Name, 27, "ink", true)).Margin = new(0, 7, 0, 5);
        Hint(col, D.Name + "    ·    " + (D.Symmetric ? "左右对称设计" : "实测四轮秤"));
        var r = Row(col);
        Btn(r, "设计轴荷  →", () => ShowPage(1), true);
        Btn(r, "打开项目", Open);
        var art = Put(grid, new Blueprint { Height = 157, Muted = B("muted"), Accent = B("blue"), Fill = B("active") });
        Grid.SetColumn(art, 1);
        var deck = Put(main, new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 });
        StackPanel Tile(string name, int id)
        {
            var sp = Card(deck);
            ((Border)sp.Parent).Margin = new(0, 0, 10, 10);
            var bar = Row(sp);
            Put(bar, IconView(id));
            Btn(bar, name + "    ›", () => ShowPage(id)).Background = Brushes.Transparent;
            return sp;
        }
        var w = Tile("轴荷与重心", 1);
        var f = Tile("悬架偏频", 3);
        var s = Tile("侧倾刚度", 5);
        var tires = Tile("轮胎模型", 13);
        try
        {
            var m = Corners.Select(c => D.N(c + "w")).ToArray();
            double sum = m.Sum();
            Distribution(w, (m[0] + m[1]) / sum, "前轴", "后轴", "填写整备质量和目标配重");
            if (sum > 0)
                Hint(w, "含车手总质量    " + F(sum) + " kg");
            double hz(int j) => Sqrt(Rate(D, j) / Mass(D, j)) / Tau;
            Put(f, Txt("前   " + F(hz(0)) + "    /    后   " + F(hz(2)) + "  Hz", 20, "blue", true));
            Hint(f, "按各轴左轮的名义轮心刚度计算");
            double k = SuspensionArchitecture.Roll(D, 0), l = SuspensionArchitecture.Roll(D, 2);
            Distribution(s, k / (k + l), "前轴", "后轴", "完成主簧和轮距设计后显示");
            foreach (int i in new[] { 0, 1 })
            {
                string state;
                try
                {
                    state = new Tire(D, i).Label;
                }
                catch (ArgumentException) { state = "待配置"; }
                Hint(tires, (i == 0 ? "前轴    " : "后轴    ") + state, state == "待配置" ? "muted" : "ok");
            }
        }
        catch (ArgumentException e) { Hint(w, e.Message, "warn"); }
        var info = Card(main, "项目与方案");
        var row = Row(info);
        Box(Label(row, "项目名称", 190), project.Name, z => { project.Name = z; Touch(); });
        Box(Label(row, "方案名称", 170), D.Name, z => { D.Name = z; Touch(); });
        Field(row, "source", "数据来源 / 版本", "", 170);
        Btn(row, "复制方案", Duplicate);
        var latest = Card(main, "最近分析与约束");
        if (!D.Results.Any())
            Hint(latest, "运行仿真后在此检查行程、轮荷和模型适用范围。");
        foreach (var (name, t) in D.Results.TakeLast(4).Reverse())
        {
            Hint(latest, name + "    " + (D.Current(name, t) ? "当前" : "历史 · 待复算") + "     " + t.Note, D.Current(name, t) ? "ok" : "warn");
            if (name == "时域")
                Summary(latest, t);
        }
    }
    void Distribution(Panel p, double share, string left, string right, string empty)
    {
        if (!double.IsFinite(share) || share < 0 || share > 1)
        {
            Hint(p, empty);
            return;
        }
        var g = Put(p, new Grid { Height = 10, Margin = new(0, 8, 0, 9) });
        g.ColumnDefinitions.Add(new()
        {
            Width = new(share, GridUnitType.Star)
        });
        g.ColumnDefinitions.Add(new()
        {
            Width = new(1 - share, GridUnitType.Star)
        });
        Put(g, new Border { Background = B("blue"), CornerRadius = new(6, 0, 0, 6) });
        Grid.SetColumn(Put(g, new Border { Background = B("ok"), CornerRadius = new(0, 6, 6, 0) }), 1);
        Put(p, Txt($"{left}   {share:P1}           {right}   {1 - share:P1}", 15, "ink", true)).Margin = new(0, 0, 0, 8);
    }
    void VehiclePage()
    {
        string[] modes = ["轴荷设计", "部件清单", "四轮秤"];
        int mode = D.Symmetric ? D.S("massMode") == modes[1] ? 1 : 0 : 2;
        Segments(main, modes, mode, j => Edit(() => D.MassMode(modes[j])));
        var (input, output) = Split();
        var p = Card(input, "前后轴配重");
        void Two(Panel p, string spec)
        {
            var row = Row(p);
            foreach (var kv in spec.Split('|'))
            {
                var v = kv.Split(':');
                Field(row, v[0], v[1], "", 126);
            }
        }
        Two(p, "L:轴距 mm|tf:前轮距 mm|tr:后轮距 mm|clear:离地 mm");
        if (mode == 0)
        {
            Two(p, "curb:整备质量 kg|driver:车手 kg");
            var share = Field(p, "frontPct", "前轴静载占比 %", "", 135);
            var slider = Put(p, new Slider { Minimum = 1, Maximum = 99, Value = Clamp(D.N("frontPct", 50) is double pct && double.IsFinite(pct) ? pct : 50, 1, 99), TickFrequency = .1, IsSnapToTickEnabled = true, Margin = new(0, 0, 0, 10) });
            bool sync = false;
            slider.ValueChanged += (_, _) => { if (!sync) share.Text = F(slider.Value); };
            share.TextChanged += (_, _) => { if (Parse(share.Text) is double v && v > 0 && v < 100) { sync = true; slider.Value = v; sync = false; } };
            Formula(p, "mᶠ = m λᶠ     mʳ = m (1 − λᶠ)", "同轴均分。车手留空时按 0 kg。");
        }
        else if (mode == 1)
        {
            Hint(p, "X 从前轴向后为正，Y 向左，Z 离地。每行名称、kg、X/Y/Z mm、类别。类别填簧上、前簧下或后簧下。");
            Field(p, "partsMass", "直接粘贴 Excel 六列", "", 260, 7);
            Btn(p, "导入部件表", () => { var a = ReadFile(); if (a != null) Edit(() => D.Set("partsMass", string.Join("\n", a.Skip(1).Select(r => string.Join("\t", r))))); });
            Formula(p, "x꜀ɢ = Σ(mᵢ xᵢ) / Σmᵢ", "含车手，惯量估算将各部件视为质点。");
            Btn(p, "采用估算惯量", () => Edit(() => { var a = Balance.From(D); D.Set("Ix", F(a.Ix)); D.Set("Iy", F(a.Iy)); D.Set("Iz", F(a.Iz)); }));
        }
        else
        {
            Two(p, "curb:整备质量 kg|driver:车手 kg|cg:簧上距前轴 mm");
        }
        Btn(p, "导入整车参数表", ImportVehicle);
        foreach (int j in mode == 2 ? new[] { 0, 1, 2, 3 } : new[] { 0, 2 })
        {
            string c = Corners[j];
            var b = Card(input, mode == 2 ? CN[j] : j == 0 ? "前轴 · 单轮" : "后轴 · 单轮");
            if (mode == 2)
                Field(b, c + "w", "轮荷质量 kg");
            if (mode != 1)
                Field(b, c + "u", "簧下质量 kg");
            Two(b, c + "kt:轮胎刚度 N/mm|" + c + "ct:轮胎阻尼 N·s/m");
        }
        p = Card(input, "惯量与边界");
        if (mode != 1)
            Field(p, "h", "质心高度 mm");
        Two(p, "Ix:侧倾 kg·m²|Iy:俯仰 kg·m²|Iz:横摆 kg·m²|radius:自由半径 mm|loaded:静载半径 mm|rollingRadius:有效滚动半径 mm|minclear:最小离地 mm|maxtravel:最大轮跳 mm|maxload:轮荷上限 N");
        p = Card(input, "载荷工况");
        Two(p, "previewSpeed:速度 km/h|previewAx:纵向 g|previewAy:横向 g");
        Field(p, "aero", "车速 km/h、下压力 N、前轴 %", "", 260, 4);
        Btn(p, "导入气动 MAP", () => ImportCurve("aero", 3));
        var capacity = Card(input, "轮端纵向能力", "可导入电驱台架、制动分析或整车实测的合计轮端力。供赛项评价按车速查表。");
        Field(capacity, "wheelCapacity", "车速 km/h、牵引力 N、制动力 N", "", 240, 4);
        Btn(capacity, "导入轮端能力 CSV / Excel", () => ImportCurve("wheelCapacity", 3));
        Hint(capacity, "两列力均为整车幅值。填写有效能力并覆盖 0 至最高评价车速。");
        recalc = () =>
        {
            output.Children.Clear();
            var q = Card(output, "质量平衡");
            double[] w = Corners.Select(c => D.N(c + "w")).ToArray();
            double m = w.Sum(), pct = (w[0] + w[1]) / m;
            Distribution(q, pct, "前", "后", "请输入有效质量和前轴比例");
            if (!double.IsFinite(pct))
                return;
            if (!(pct > 0 && pct < 1))
            {
                Hint(q, "前轴比例应介于 0 与 100% 之间。", "warn");
                return;
            }
            Formula(q, $"mᶠ = {F(m)} × {F(pct)} = {F(w[0] + w[1])} kg", $"后轴 {F(w[2] + w[3])} kg   ·   总质心距前轴 {F(D.N("L") * (1 - pct))} mm");
            if (mode == 1)
            {
                var a = Balance.From(D);
                Hint(q, $"质心 X/Y/Z   {F(a.X)} / {F(a.Y)} / {F(a.Z)} mm\n簧上质心 X   {F(a.SprungX)} mm\n估算 Ix/Iy/Iz   {F(a.Ix)} / {F(a.Iy)} / {F(a.Iz)} kg·m²");
            }
            if (mode != 2)
                Formula(q, $"mₛᶠ = {F(w[0])} − {F(D.N("FLu"))} = {F(Mass(D, 0))} kg", $"后轴单轮簧上质量   {F(Mass(D, 2))} kg   ·   簧上质心距前轴 {F(D.N("cg"))} mm");
            var v = Vehicle(D);
            foreach (var item in v.Where(t => t.Label == "总簧上质量" || t.Label.Contains("下压力") || mode == 2 && (t.Label.Contains("闭合") || t.Label.EndsWith("簧上") || t.Label == "交叉配重") || t.Label.EndsWith("胎压缩") && (mode == 2 || t.Label.StartsWith("左"))))
                Hint(q, item.Label + "    " + F(item.Value) + " " + item.Unit, item.Value < 0 ? "warn" : "ink");
            var data = Enumerable.Range(1, 99).Select(j => new[] { (double)j, m * j / 100 / 2 - D.N("FLu"), m * (100 - j) / 100 / 2 - D.N("RLu") }).ToList();
            if (data.Any(z => double.IsFinite(z[1] + z[2])))
                Mini(output, "配重敏感性", new(["前轴 %", "前单角簧上 kg", "后单角簧上 kg"], data), 1, 2, pct * 100);
            if (D.S("aero").Trim() != "")
            {
                var t = D.Curve("aero", 3);
                Mini(output, "轴荷随车速", new(["车速 km/h", "前轴 N", "后轴 N"], t.Select(z => new[] { z[0], m * G * pct + z[1] * z[2] / 100, m * G * (1 - pct) + z[1] * (1 - z[2] / 100) }).ToList()), 1, 2, D.N("previewSpeed"));
            }
        };
    }
    void PartsPage(bool damper)
    {
        if (!D.Symmetric)
            Corner(main);
        else
            AxisPicker(main);
        string c = Corners[corner], ax = SuspensionArchitecture.Axis(corner);
        int kind = SuspensionArchitecture.Kind(D, corner);
        var (input, output) = Split();
        var p = Card(input, damper ? "减振器配置" : "主簧与机构");
        if (!damper)
        {
            Choice(p, ax + "layout", "本轴悬架结构", SuspensionArchitecture.Names, 248);
            if (kind is 2 or 4)
                Hint(p, "主簧仅响应两轮平均行程。侧倾通道单独给定。共用主簧与阻尼器以本轴左侧参数为准。");
            if (kind == 4)
            {
                Field(p, ax + "rollK", "侧倾簧 N/mm");
                Field(p, ax + "rollMR", "半行程差 / 侧倾簧行程", "", 205);
            }
            if (kind is 2 or 3)
            {
                Field(p, "b" + ax, "Z 杆轮端 N·m/°");
                Btn(p, "设计 Z 杆", () => { Edit(() => D.Set(ax + "type", "Z"), false); ShowPage(5); });
            }
            if (kind is 2 or 4)
                Field(p, ax + "rollC", "侧倾半差阻尼 N·s/m", "", 202);
            Choice(p, c + "mode", "设计方向", ["正算", "反算"]);
        }
        if (!D.Symmetric)
            Field(p, c + "w", "轮荷质量 kg");
        if (D.S("massMode") != "部件清单")
            Field(p, c + "u", "簧下质量 kg");
        Field(p, c + "kt", "轮胎刚度 N/mm");
        Field(p, c + "r", "轮跳 / 弹簧行程 MR");
        if (D.S(c + "mode") == "反算")
        {
            Field(p, c + "k", "主簧刚度");
            Choice(p, c + "unit", "单位", ["N/mm", "lb/in", "N/m", "kgf/mm"]);
        }
        else
            Field(p, c + "f", "目标偏频 Hz");
        Formula(p, D.S(c + "mode") == "反算" ? "fₙ = √(kₛ / (n MR² mₛ)) / (2π)" : "kᵥ = mₛ (2π fₙ)²", $"单轮同跳刚度 kᵥ，主簧 kₛ = n kᵥ MR²，当前 n = {SuspensionArchitecture.Mult(D, corner)}。");
        if (damper)
        {
            DamperControls(input, p, c, output);
            return;
        }
        p = Card(input, "限位与行程");
        Fields(p, $"{c}pre:预压 mm|{c}free:自由长 mm|{c}solid:压并长度 mm|{c}travel:压缩余量 mm|{c}stop:限位刚度 N/mm");
        Field(p, c + "motion", "可选 · 轮跳 mm / MR 两列", "", 255, 4);
        Btn(p, "硬点运动学", () => ShowPage(2));
        Btn(p, "零件库", () => ShowPage(11));
        var rig = Card(output, "传动关系");
        var seg = Row(rig);
        var sketch = new Mechanism { Height = 145, Kind = kind };
        Put(rig, sketch);
        double time = 0;
        animation = new()
        {
            Interval = TimeSpan.FromMilliseconds(35)
        };
        animation.Tick += (_, _) => { sketch.Phase = Sin(time += .075); sketch.InvalidateVisual(); };
        void Play(bool roll)
        {
            sketch.Roll = roll;
            animation.Start();
        }
        Btn(seg, "同跳", () => Play(false));
        Btn(seg, "侧倾", () => Play(true));
        Btn(seg, "复位", () => { animation.Stop(); sketch.Phase = 0; sketch.InvalidateVisual(); });
        Formula(rig, "K = Jᵀ Kₛ J", kind is 2 or 4 ? "主簧行程 (zL + zR) / (2 MR)，侧倾通道取轮跳半差。" : "左右两侧分别按实际安装比折算。纵置、横置方向本身不改变 MR。");
        var results = Put(output, new StackPanel());
        recalc = () =>
        {
            results.Children.Clear();
            var q = Card(results, "选型校核");
            var v = Spring(D, corner);
            double m = Mass(D, corner), k = Rate(D, corner), f = v[5].Value, r = D.N(c + "r");
            if (!(m > 0 && k > 0))
            {
                Hint(q, "需要有效单角质量、MR、偏频或实配主簧。", "warn");
                Btn(q, "设置轴荷", () => ShowPage(1));
                return;
            }
            Formula(q, $"kᵥ = {F(m)} × (2π × {F(f)})² / 1000", $"轮心刚度    {F(k / 1000)} N/mm");
            Formula(q, $"kₛ = {F(k / 1000)} × {F(r)}² × {SuspensionArchitecture.Mult(D, corner)}", $"{F(v[2].Value)} N/mm     {F(v[3].Value)} lb/in");
            foreach (int j in new[] { 5, 6, 7, 8, 13, 14, 15, 16, 17, 18, 19 })
                if (double.IsFinite(v[j].Value))
                    Hint(q, v[j].Label + "     " + F(v[j].Value) + " " + v[j].Unit + "    ·    " + v[j].Detail, j == 15 && v[j].Value < 0 ? "bad" : "muted");
            Mini(results, "偏频与刚度", new(["Hz", "轮心 N/mm", "主簧 N/mm"], Enumerable.Range(20, 161).Select(j => { double hz = f * j / 100, kw = m * Sq(Tau * hz) / 1000; return new[] { hz, kw, kw * r * r * SuspensionArchitecture.Mult(D, corner) }; }).ToList()), 1, 2, f);
            if (D.S("aero").Trim() != "" && D.N(c + "kt") > 0)
            {
                var t = D.Curve("aero", 3);
                Mini(results, "气动下沉", new(["km/h", "下沉 mm"], t.Select(z => new[] { z[0], z[1] * (corner < 2 ? z[2] : 100 - z[2]) / 200 * (1000 / k + 1 / D.N(c + "kt")) }).ToList()));
            }
            SuspensionBudget(results);
            var matrix = SuspensionArchitecture.Matrix(D, corner);
            if (double.IsFinite(matrix[0, 0] + matrix[1, 1]))
                Formula(q, $"K = [{F(matrix[0, 0] / 1000)}, {F(matrix[0, 1] / 1000)}  |  {F(matrix[1, 0] / 1000)}, {F(matrix[1, 1] / 1000)}]", "两行刚度矩阵 N/mm    ·    本轴侧倾刚度 " + F(SuspensionArchitecture.Roll(D, corner)) + " N·m/°");
            if (D.S(c + "motion").Trim() != "")
            {
                var tmp = D.Clone();
                tmp.Set(c + "damp", "线性");
                tmp.Set(c + "z", "0");
                var point = new AxlePoint(tmp, corner);
                var points = point.Motion!.Skip(1).SkipLast(1).Select(z => { double x = z[0] / 1000; return new[] { z[0], (point.Elastic(x + 1e-7).restoring - point.Elastic(x - 1e-7).restoring) / .0002 }; }).ToList();
                if (points.Count > 1)
                    Mini(results, "切线刚度", new(["轮跳 mm", "N/mm"], points));
            }
        };
    }
    void DamperControls(StackPanel input, StackPanel p, string c, StackPanel output)
    {
        int index = corner;
        string key = "理想阻尼 " + c, ranking = "挡位对比 " + c;
        Choice(p, c + "damp", "工作模型", ["线性", "台架曲线", "分段"]);
        if (D.S(c + "damp") == "台架曲线")
        {
            Field(p, c + "fv", "活塞速度 mm/s、力 N", "", 256, 5);
            Btn(p, "导入 F–V 数据", () => ImportCurve(c + "fv", 2));
            Field(p, "eqSpeed", "等效区间 ±mm/s", "50");
        }
        if (D.S(c + "damp") == "分段")
            Fields(p, $"{c}lc:低速压缩 N·s/m|{c}lr:低速复原 N·s/m|{c}hc:高速压缩 N·s/m|{c}hr:高速复原 N·s/m|{c}knee:拐点 mm/s");
        var q = Card(input, "理想阻尼扫描", "按单角路面激励的线性响应选取建议区间。");
        Fields(q, "zMin:阻尼比下限:0.1|zMpreviewAx:阻尼比上限:1.2|damperLow:下限 Hz:0.5|damperHigh:上限 Hz:35");
        Controls(q, "计算理想区间", () => Job(key, (s, w) => DamperStudy.Scan(s, index, w)));
        Field(q, c + "z", "目标 ζ · 可由扫描回填", "", 196);
        Field(q, c + "cd", "可选实配 N·s/m");
        Formula(q, "c = 2 ζ √(mₛ kᵥ)", "选择台架曲线或分段模型时，目标 ζ 仅用于对照。");
        var lib = Card(input, "型号与挡位");
        Field(lib, "damperName", "厂商 / 型号 / 挡位 / 温度", "", 240);
        Btn(lib, "保存当前曲线", () => Edit(() =>
        {
            string name = D.S("damperName").Trim();
            Check(name != "" && D.S(c + "damp") == "台架曲线", "先选择台架曲线并填写名称");
            DamperStudy.Equivalent(D, c);
            D.Set("damper:" + name, D.S(c + "fv"));
        }));
        foreach (var name in DamperStudy.Models(D))
            Btn(lib, name[7..], () => Edit(() => { D.Set(c + "fv", D.S(name)); D.Set(c + "damp", "台架曲线"); }));
        Choice(lib, "rankSim", "匹配指标", ["线性扫频", "附加时域"]);
        Hint(lib, "附加时域使用垂向仿真中的路面输入，在同一工况下逐挡计算单角非线性响应。");
        Controls(lib, "按目标匹配", () => Job(ranking, (s, w) => DamperStudy.Rank(s, index, w)));
        var live = Put(output, new StackPanel());
        if (Result(key, out var t))
        {
            var result = Card(output, "扫描结果", t.Note);
            Btn(result, "采用最低代价阻尼比", () => { Check(D.Current(key, t), "工况已变化，请重算"); Edit(() => D.Set(c + "z", t.Rows.MinBy(r => r[5])![0].ToString("R"))); });
            Graph(result, t, 5);
        }
        if (Result(ranking, out var match))
        {
            var box = Card(output, "型号排名", match.Note);
            var names = match.Input!.Where(p => p.Key.StartsWith("damper:") && p.Value != "").Select(k => k.Key).Order().ToArray();
            foreach (var r in match.Rows)
                Hint(box, names[(int)r[0] - 1][7..] + "    ζ " + F(r[3]) + "   代价 " + F(r[6]) + (r.Length > 9 && double.IsFinite(r[8]) ? $"    动载 RMS {F(r[7])}    加速度 {F(r[8])} m/s²    行程 {F(r[9])} mm" : ""));
            if (names.Length > 0)
            {
                var details = Put(box, new StackPanel());
                void InspectCandidate(int selected)
                {
                    details.Children.Clear();
                    var snapshot = new Design { V = new(match.Input!) };
                    var curve = snapshot.Curve(names[selected]);
                    double target = 2 * snapshot.N(c + "z") * Sqrt(Mass(snapshot, index) * Rate(snapshot, index))
                        * Sq(snapshot.N(c + "r")) * SuspensionArchitecture.Mult(snapshot, index);
                    Mini(details, "选中挡位与理想阻尼", new(["活塞 mm/s", "厂家曲线 N", "理想力 N"],
                        curve.Select(row => new[] { row[0], row[1], target * row[0] / 1000 }).ToList()), 1, 2);
                    snapshot.Set(c + "fv", snapshot.S(names[selected]));
                    snapshot.Set(c + "damp", "台架曲线");
                    var frequency = new AxlePoint(snapshot, index).Bode(snapshot.N("damperLow", .5), snapshot.N("damperHigh", 35));
                    Mini(details, "选中挡位线性频响", frequency, 3);
                    if (D.Results.TryGetValue("标定", out var measured) && measured.Input != null &&
                        D.Current("标定", measured) && measured.Input.GetValueOrDefault("methodLog") == "速度直方图" &&
                        measured.Input.GetValueOrDefault("channel", "FL") == c)
                    {
                        var sample = Signals.Series(new Design { V = new(D.V), Raw = new(D.Raw) }, c);
                        double outside = 100d * sample.Rows.Count(row => row[2] < curve[0][0] || row[2] > curve[^1][0]) / sample.Rows.Count;
                        Hint(details, $"当前标定速度有 {F(outside)}% 超出台架曲线范围", outside > 0 ? "warn" : "ok");
                        Mini(details, "同角实测活塞速度分布", measured);
                    }
                    else
                        Btn(details, "打开实测验证 · 生成同角速度直方图", () => ShowPage(9));
                }
                Combo(box, names.Select(name => name[7..]), names[0][7..],
                    name => InspectCandidate(Array.IndexOf(names, "damper:" + name)), 205);
                InspectCandidate(0);
            }
            if (names.Length > 1)
            {
                var snapshot = new Design { V = match.Input! };
                var curves = names.Select(name => snapshot.Curve(name)).ToArray();
                double span = curves.Min(x => Min(-x[0][0], x[^1][0]));
                var overlay = Enumerable.Range(-100, 201).Select(n => { double v = n * span / 100; return new[] { v }.Concat(curves.Select(a => Interp(a, v))).ToArray(); }).ToList();
                Mini(output, "厂家曲线对照", new(["活塞 mm/s", .. names.Select(n => n[7..])], overlay), 1, 2);
            }
            Graph(box, match, 6);
        }
        recalc = () =>
        {
            live.Children.Clear();
            var panel = Card(live, "压缩与复原");
            var v = Spring(D, index);
            Formula(panel, "c꜀ᵣ = 2 √(mₛ kᵥ)", $"临界 {F(v[9].Value)} N·s/m    实配 ζ {F(v[12].Value)}");
            if (!double.IsFinite(v[11].Value))
            {
                Hint(panel, "填写弹簧参数后，可扫描理想阻尼或导入实测曲线。");
                return;
            }
            var a = new AxlePoint(D, index);
            Formula(panel, $"cᵈ = {F(a.Cw)} × {F(a.R)}² × {a.Factor}", $"等效 {F(v[11].Value)} N·s/m   ·   ζ = {F(a.Z)}");
            var data = Enumerable.Range(-80, 161).Select(j =>
            {
                double speed = j * (a.FV == null ? .005 : Min(-a.FV[0][0], a.FV[^1][0]) / 80000);
                double actual = a.Damper(speed) * a.Factor, target = speed * D.N(c + "z") * v[9].Value * Sq(a.R) * a.Factor;
                return new[] { speed * 1000, actual, target, actual - target, speed == 0 ? double.NaN : actual / speed / (Sq(a.R) * v[9].Value * a.Factor) };
            }).ToList();
            Mini(live, "力–速度", new(["mm/s", "当前力 N", "目标力 N", "偏差 N", "等效 ζ"], data), 1, double.IsFinite(D.N(c + "z")) ? 2 : -1);
            Mini(live, "割线阻尼比", new(["mm/s", "ζ"], data.Where(r => r[0] != 0).Select(r => new[] { r[0], r[4] }).ToList()));
        };
    }
}
