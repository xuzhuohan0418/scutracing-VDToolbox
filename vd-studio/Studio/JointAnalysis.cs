namespace VD;

public partial class Studio
{
    void SuspensionBudget(Panel parent)
    {
        var card = Card(parent, "前后轴联合校核", "同一侧倾目标下评估当前主簧和防倾杆。分配指弹性刚度。");
        double target = Enumerable.Range(0, 4).Sum(i => Mass(D, i)) * G * D.N("rollh") / 1000 / D.N("gradient");
        double frontShare = D.N("share") / 100;
        for (int i = 0; i < 4; i += 2)
        {
            double spring = SuspensionArchitecture.Roll(D, i, false);
            double total = SuspensionArchitecture.Roll(D, i);
            double need = target * (i == 0 ? frontShare : 1 - frontShare) - spring;
            string axle = i == 0 ? "前轴" : "后轴";
            Hint(card, $"{axle}  ·  弹簧 {F(spring)}  ·  当前杆贡献 {F(total - spring)}  ·  当前合计 {F(total)} N·m/°");
            if (double.IsFinite(need) && target > 0 && frontShare is >= 0 and <= 1)
                Hint(card, need < 0 ? $"{axle}主簧及侧倾簧已超目标 {F(-need)} N·m/°" : $"{axle}目标杆刚度 {F(need)} N·m/°，距目标 {F(need - (total - spring))} N·m/°", need < 0 ? "warn" : "muted");
        }
        double f = SuspensionArchitecture.Roll(D, 0), r = SuspensionArchitecture.Roll(D, 2);
        if (f >= 0 && r >= 0 && f + r > 0)
            Distribution(card, f / (f + r), "前轴", "后轴", $"前轴弹性侧倾刚度占比 {F(100 * f / (f + r))}%");
        Btn(card, "修改侧倾目标与杆件", () => ShowPage(5));
        string barKey = corner < 2 ? "前杆" : "后杆";
        if (D.Results.TryGetValue(barKey, out var beams) && D.Current(barKey, beams) && beams.Rows.Count > 0)
        {
            double installed = D.N(corner < 2 ? "bf" : "br", 0);
            var candidate = beams.Rows.MinBy(row => Abs(row[1] - installed))!;
            if (Abs(candidate[1] - installed) <= Max(.001, installed * .001))
                Hint(card, $"当前杆件候选 Ø {F(candidate[0])} mm，静强度安全系数 {F(candidate[7])}。");
        }
        if (D.Results.TryGetValue("稳态", out var steady) && D.Current("稳态", steady))
            Hint(card, "最高已解横向加速度下的四轮载荷 N   " +
                string.Join(" / ", steady.Rows.MaxBy(row => Abs(row[1]))!.Skip(10).Take(4).Select(value => F(value))));
    }

    void HandlingCrossCheck(Panel parent, Table steady)
    {
        var card = Card(parent, "稳态与瞬态互查", "按选中工况保持同一初始车速和等效前轮角，检查稳定响应。");
        var labels = steady.Rows.Select((r, i) => $"{i + 1}   {F(r[2])}°   {F(r[1])} g").ToArray();
        int selected = labels.Length - 1;
        Combo(card, labels, labels[selected], label => selected = Array.IndexOf(labels, label), 183);
        Controls(card, "运行同工况阶跃", () =>
        {
            Check(D.Current("稳态", steady), "请先复算当前稳态工况");
            var row = steady.Rows[selected];
            var snapshot = steady.Input ?? throw new ArgumentException("该稳态记录缺少输入快照");
            double speed = steady.Head[0] == "车速 km/h" ? row[0] : new Design { V = snapshot }.Need("steadySpeed");
            Job("操稳互查", (draft, control) => HandlingComparison.Step(draft, speed, row, control));
        });
        if (!D.Results.TryGetValue("操稳互查", out var comparison))
            return;
        Hint(card, comparison.Note, D.Current("操稳互查", comparison) ? "ink" : "warn");
        if (!D.Current("操稳互查", comparison))
            Hint(card, "参数已变化，请重新运行互查。", "warn");
        Mini(card, "稳态参考与瞬态横摆", comparison, 1, 2);
        Mini(card, "稳态参考与瞬态横向加速度", comparison, 3, 4);
    }

    void EventComparison(Panel parent)
    {
        if (project.Cases.Count < 2)
            return;
        var card = Card(parent, "与基准方案比较", "时间差为当前减基准。负值代表更快。");
        var candidates = project.Cases.Where(d => d != D).ToArray();
        var names = candidates.Select((d, i) => $"{i + 1}   {d.Name}").ToArray();
        var values = Put(card, new StackPanel());
        void Display(int selected)
        {
            values.Children.Clear();
            var baseline = candidates[selected];
            for (int i = 0; i < Events.Names.Length; i++)
            {
                var name = Events.Names[i];
                if (ComparableResult(D, baseline, name, out var current, out var reference))
                {
                    string[] keys = i switch
                    {
                        0 => ["evRight", "evLeft"],
                        1 => ["evLength", "evStep", "evRho"],
                        2 => ["evCross", "evStep", "evRho"],
                        _ => ["evEnd", "evLaps", "evStep", "evRho"]
                    };
                    if (!SameInputs(current, reference, keys))
                        Hint(values, name + "   路线、圈数或试验条件有差异", "warn");
                    else
                    {
                        double Time(Table t) => i == 0 ? t.Rows.Average(r => r[1]) : t.Rows[^1][2];
                        bool depleted = i == 3 && current.Rows.Concat(reference.Rows).Any(r => r[8] < 0);
                        Hint(values, depleted ? name + "   存在电量不足方案" : $"{name}   Δt {F(Time(current) - Time(reference))} s", depleted ? "warn" : "ink");
                        if (i >= 2 && current.Rows.Count == reference.Rows.Count &&
                            current.Rows.Zip(reference.Rows).All(pair => Abs(pair.First[0] - pair.Second[0]) < 1e-8))
                        {
                            var delta = current.Rows.Zip(reference.Rows, (a, b) => new[] { a[0], a[2] - b[2] }).ToList();
                            Mini(values, $"{name}累计时间差", new(["距离 m", "Δt s"], delta));
                        }
                        if (i == 3)
                            Hint(values, $"最低剩余电量  当前 {F(current.Rows.Min(r => r[8]))} kWh   基准 {F(reference.Rows.Min(r => r[8]))} kWh");
                    }
                }
                else
                    Hint(values, name + "   两个方案均需当前预测结果");

                string prefix = "score" + i;
                if (ComparableResult(D, baseline, "计分" + name, out var points, out var basePoints))
                {
                    // 只比较具有相同参照和罚时假设的完赛记录。
                    if (points.Input?.GetValueOrDefault(prefix + "Source") == "预测" &&
                        basePoints.Input?.GetValueOrDefault(prefix + "Source") == "预测" &&
                        SameInputs(points, basePoints, prefix + "Best", prefix + "Limit") &&
                        points.Rows.Count == 1 && basePoints.Rows.Count == 1 &&
                        points.Rows[0][5] == 1 && basePoints.Rows[0][5] == 1 &&
                        points.Rows[0][2] == basePoints.Rows[0][2])
                        Hint(values, $"参考分差 {F(points.Rows[0][4] - basePoints.Rows[0][4])} 分");
                    else
                        Hint(values, "分差需同参照、同罚时的单次预测成绩。", "muted");
                }
            }
        }
        Combo(card, names, names[0], name => Display(Array.IndexOf(names, name)), 190);
        Display(0);
    }

    static bool ComparableResult(Design current, Design baseline, string key, out Table result, out Table reference)
    {
        current.Results.TryGetValue(key, out var currentResult);
        baseline.Results.TryGetValue(key, out var baselineResult);
        result = currentResult!;
        reference = baselineResult!;
        return currentResult?.Input != null && baselineResult?.Input != null &&
            current.Current(key, result) && baseline.Current(key, reference);
    }

    static bool SameInputs(Table a, Table b, params string[] keys) =>
        keys.All(k => a.Input!.GetValueOrDefault(k, "") == b.Input!.GetValueOrDefault(k, ""));
}

public static class HandlingComparison
{
    public static Table Step(Design draft, double speed, double[] steady, RunControl control)
    {
        draft.Set("transientSpeed", speed.ToString("R", CultureInfo.InvariantCulture));
        draft.Set("transientAngle", (steady[2] * draft.N("sr", 1)).ToString("R", CultureInfo.InvariantCulture));
        draft.Set("event", Handling.Events[0]);
        bool full = draft.S("handlingModel") == "14 DOF";
        var motion = new Handling(draft, full, transient: true).Run(full, control);
        var tail = motion.Rows.Where(r => r[0] >= motion.Rows[^1][0] * .8).ToArray();
        double yaw = tail.Average(r => r[6]), lateral = tail.Average(r => r[8]);
        bool stable = tail[^1][0] - tail[0][0] >= .5 &&
            tail.All(r => Abs(r[6] - yaw) <= Max(.05, Abs(yaw) * .02) &&
                          Abs(r[8] - lateral) <= Max(.005, Abs(lateral) * .02) &&
                          Abs(r[4] - speed) <= Max(.1, speed * .01));
        var rows = motion.Rows.Select(r => new[] { r[0], r[6], steady[4], r[8], steady[1] }).ToList();
        string summary = stable
            ? $"尾段横摆 {F(yaw)} °/s，稳态 {F(steady[4])} °/s，差 {F(yaw - steady[4])} °/s。横向加速度差 {F(lateral - steady[1])} g"
            : "尾段未稳定或车速已偏离参考工况。请检查时长、模型和输入。";
        if (stable && Abs(yaw) > .1)
        {
            double band = Max(.05, Abs(yaw) * .02);
            double endOutside = motion.Rows.LastOrDefault(r => Abs(r[6] - yaw) > band)?[0] ?? 0;
            double overshoot = Max(0, motion.Rows.Max(r => r[6] / yaw) - 1) * 100;
            summary += $" · 横摆超调 {F(overshoot)}% · 进入 2% 稳定带约 {F(Max(0, endOutside + motion.Rows[1][0] - .2))} s";
        }
        return new(["时间 s", "瞬态横摆 °/s", "稳态横摆 °/s", "瞬态横向 g", "稳态横向 g"], rows,
            $"{F(speed)} km/h · 等效前轮角 {F(steady[2])}° · {summary}");
    }
}
