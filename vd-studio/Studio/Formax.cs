namespace VD;

public partial class Studio
{
    int discipline; bool scoring;
    void EventPage()
    {
        int m = discipline;
        Segments(main, Events.Names, m, i => { discipline = i; focusTitle = focusKey = ""; ShowPage(17); });
        Segments(main, ["性能预测", "规则计分"], scoring ? 1 : 0, j => { scoring = j == 1; focusTitle = focusKey = ""; ShowPage(17); });
        if (scoring)
        {
            ScorePage();
            return;
        }
        string key = Events.Names[m];
        var (input, output) = Split();
        var p = Card(input, "赛项输入", "用于方案初筛。请按本次测试填写，不预设赛事规则。");
        if (m == 0)
            Fields(p, "evRight:右圈轨迹半径 m|evLeft:左圈轨迹半径 m");
        if (m == 1)
            Field(p, "evLength", "计时距离 m");
        if (m >= 2)
        {
            string route = m == 2 ? "evCross" : "evEnd";
            Field(p, route, "距离 m、曲率 1/m · " + (m == 3 ? "单圈" : "完整路线"), "", 249, 4);
            Btn(p, "导入路线 CSV / Excel", () => ImportCurve(route, 2));
            if (m == 3)
                Field(p, "evLaps", "耐久圈数");
        }
        Field(p, "evCap", "车速上限 km/h");
        if (m != 1)
            Field(p, "evLat", "横向极限 g");
        if (m > 0)
        {
            Choice(p, "evCapacityMode", "纵向能力来源", ["恒力与恒功率", "整车轮端能力表"], 188);
            if (D.S("evCapacityMode") == "整车轮端能力表")
                Btn(p, "检查或导入整车轮端能力表", () => ShowPage(1));
            else
            {
                Fields(p, "evForce:轮端总牵引力 N|evPower:轮端总功率 kW");
                if (m > 1)
                    Field(p, "evBrake", "制动极限 g");
            }
            Fields(p, "evStep:距离步长 m:0.5|evDrag:阻力面积 CdA m²:0|evRho:空气密度 kg/m³:1.225|evRR:滚阻系数:0");
            Btn(p, "设置整车质量", () => ShowPage(1));
        }
        if (m == 3)
            Fields(p, "evEnergy:可用电量 kWh|evEff:驱动效率 %|evRegen:有效回收比例 %:0|evAux:辅机功率 kW:0");
        Controls(p, "计算" + key, () => Job(key, (d, w) => Events.Run(d, m, w)));
        var q = Card(output, "评价方法");
        Formula(q, new[] { "v = √(aᵧ R)     t = 2πR / v", "F = min(F₀, P / v)     a = (F − F阻) / m", "aᵧ = v² κ     Δt = 2 Δs / (v₁ + v₂)", "E = Σ P电池 Δt / 3600   [kWh]" }[m], new[] { "Seward 第 19 页式 1.11 推导。分别计算两个方向的稳定计时圈。", "静止起步，低速牵引和高速功率取较小值。阻力见 Seward 第 209 页式 9.9。", "沿实际路径向前计算牵引，向后计算制动。使用简化附着椭圆，不判断碰桩。", "输入闭合单圈，首圈静止起步，跨圈车速连续。电池端按固定效率估算，回收按轮端制动能量比例折算。" }[m]);
        Hint(q, m == 0 ? "横向极限需来自定圆实测或已验证的稳态分析。" : "质量来自整车模型。轮端能力表或手动极限需要标定。点质量估算与车手反应、正式计分分开记录。");
        EventComparison(output);
        if (!D.Results.TryGetValue(key, out var t))
            return;
        var card = Card(output, "预测结果");
        if (!D.Current(key, t))
            Hint(card, "输入已改变，请重新计算", "warn");
        if (m == 0)
        {
            Hint(card, $"右圈  {F(t.Rows[0][2])} km/h    左圈  {F(t.Rows[1][2])} km/h");
            var start = t.Rows.Min(r => r[4]) * .8;
            var end = t.Rows.Max(r => r[4]) * 1.2;
            var snapshot = new Design { V = t.Input! };
            var curve = Enumerable.Range(0, 81).Select(j =>
            {
                var radius = start + (end - start) * j / 80;
                return new[] { radius, Tau * radius / Min(snapshot.N("evCap") / 3.6, Sqrt(G * snapshot.N("evLat") * radius)) };
            }).ToList();
            Mini(output, "半径变化对圈时的影响", new(["半径 m", "稳定圈 s"], curve), 1, -1, t.Rows[0][4]);
        }
        else
            Graph(card, t);
        if (m > 0)
            Mini(output, m == 3 ? "电量余量" : "纵向加速度", t, m == 3 ? 8 : 3);
        if (m == 3)
        {
            double last = 0;
            foreach (var end in t.Rows.GroupBy(r => r[9]).Select(g => g.Last()))
            {
                Hint(card, $"第 {end[9]} 圈    {F(end[2] - last)} s    剩余 {F(end[8])} kWh");
                last = end[2];
            }
        }
    }
    static readonly string[] Lessons = [
    "先确定测试目标和基准方案，每次只改一项，再比较收益和代价。",
 "按含车手状态检查质量、轴荷和质心。制动时前轴增载，后轴等量减载。",
 "先确认坐标原点和轴向，再检查全行程杆长残差、前束与外倾。",
 "保持目标偏频与保持实配弹簧会得到不同结论。先选设计方向。",
 "用同一活塞速度范围比较压缩和复原，并用实测路面核对动载。",
 "比较侧倾刚度和实际轮荷转移，两者受几何与轮胎柔度影响。见 Milliken 第 684 页。",
 "扫频应同时覆盖车身和轮跳模态，观察动载、加速度和行程。",
 "减半时间步长复算，检查峰值、离地和限位工况。",
 "固定同一工况和种子。先排除违反约束的候选，再比较目标。",
 "检查采样单位、同步和零点。保留未参与拟合的独立数据段。",
 "先核对车速、输入和通道单位，再解释方案差异。",
 "按型号、批次和单位区分零件。实配后重新计算偏频。",
 "导出前复算历史结果，并在报告中保留假设和未验证项。",
 "检查试验载荷、侧偏方向和滑移率单位。峰值以实测范围为准。",
 "定圆时固定半径，升速观察转角需求与内轮卸载。",
 "阶跃测试先确认末值稳定，再解释响应时间和超调。",
 "可降低透明度，提高曲线和数字的对比度。",
 "先固定路线、载荷和边界。步长减半后再比较用时差异。"];
    string focusKey = "", focusTitle = ""; bool pinned;
    void FocusGuide(FrameworkElement field, string k, string name)
    {
        field.GotKeyboardFocus += (_, _) =>
        {
            focusKey = k;
            focusTitle = name;
            if (!pinned)
            {
                Inspect();
                if (inspector.Child is ScrollViewer sv)
                    sv.ScrollToTop();
                if (inspector.Visibility != Visibility.Visible)
                {
                    var tip = new ToolTip { MaxWidth = 320 };
                    tip.Content = Txt(Advice(k), 13);
                    tip.Background = B("card");
                    tip.PlacementTarget = field;
                    tip.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
                    tip.StaysOpen = true;
                    tip.IsOpen = true;
                    void Lost(object sender, KeyboardFocusChangedEventArgs e)
                    {
                        tip.IsOpen = false;
                        field.LostKeyboardFocus -= Lost;
                    }
                    field.LostKeyboardFocus += Lost;
                }
            }
        };
    }
    string frozen = "", frozenKey = "";
    void Teach()
    {
        string title = pinned ? frozen : focusTitle, k = pinned ? frozenKey : focusKey;
        var r = Row(checks);
        Put(r, Txt("设计指引   ", 16, "ink", true));
        Btn(r, pinned ? "取消固定" : "固定", () => { pinned = !pinned; frozen = focusTitle; frozenKey = focusKey; Inspect(); });
        if (title != "")
            Put(checks, Txt(title, 14, "blue", true)).Margin = new(0, 6, 0, 7);
        Hint(checks, Advice(k), "ink");
        Put(checks, new Border { Height = 1, Background = B("line"), Margin = new(0, 3, 0, 12) });
    }
    string Advice(string k)
    {
        if (k.Length > 2 && Corners.Contains(k[..2]))
            k = k[2..];
        if (k.StartsWith("score"))
            return "Tmin 取全场最快有效修正时间。若用目标时间代替，得分仅代表假设场景。录入原始时间时避免重复计罚。";
        return k switch
        {
            "r" => "MR = 轮跳 / 弹簧压缩。Milliken 第 596 页的 IR = 1/MR。固定主簧时 MR 增大会降低轮心刚度，固定偏频时则需要更硬的主簧。试着切换正算与反算。",
            "h" or "L" or "previewAx" or "verticalAx" => "前移载荷 = 质量 × 制动减速度 × 质心高度 / 轴距。质心越高或轴距越短，制动时后轴越容易卸载。核对前后轴合力。Seward 式 1.10，Milliken 第 684–685 页。",
            "frontPct" => "前轴静载占比增加，前轮静载增加。总质量、轴距与质心高度固定时，制动转移量不变。前移 1 个百分点后对比同半径转角。",
            "u" => "单轮簧下质量包括车轮及随轮跳运动的等效质量。增大时轮跳频率一般降低，比较轮胎动载峰值。",
            "kt" => "用指定胎压及载荷附近的力与压缩量斜率。增大时静态压缩减少，检查轮跳峰值是否移动。",
            "f" or "k" => "固定质量和安装比时，偏频提高 10% 需约 21% 更多刚度。检查车高改善是否伴随动载增加。",
            "z" or "fv" => "台架模式下目标阻尼比仅作对照。加大阻尼可压低共振，也可能增加高频传递。按同一温度和速度范围比较台架曲线。",
            "evLat" or "evRight" or "evLeft" => "使用车身质心实际行驶半径和稳定圈横向加速度。半径增大允许更高车速，但路程也变长。请将左右圈分开核对。",
            "evCross" or "evEnd" => "第一列从 0 开始并递增，第二列为带符号曲率。直线填 0，圆弧取 ±1/R。过度平滑会低估弯道时间。",
            "evLength" or "evLaps" => "按试验方案填写实际计时距离或圈数。延长距离后，功率限制或能量余量可能成为主要约束。",
            "evForce" or "evPower" or "evCap" => "使用整车轮端可持续能力，不能直接填单电机峰值。牵引力影响起步，功率影响高速。核对 P/F 对应的转换车速与传动限速。",
            "evDrag" or "evRho" or "evRR" => "无风时阻力功率随车速三次方增长。提高阻力会增加直道时间与用电。用滑行试验核对滚阻和风阻。Seward 式 9.9。",
            "evEnergy" or "evEff" or "evRegen" or "evAux" => "用电池端数据。提高回收比例会减少净耗电，高荷电状态时可能无法回收。把回收设为零再看余量。",
            "evBrake" => "用可重复的制动减速度绝对值。过高会推迟预测制动点。对照实测减速度与轮速检查锁止。",
            _ => Lessons[page]
        };
    }
}
