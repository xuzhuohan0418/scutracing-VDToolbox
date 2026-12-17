namespace VD;

// 2026 年中国大学生方程式系列赛事规则，电车组 D6.8 / D5.8 / D7.8 / D8.19。
// 每行是一轮，耐久行记录两位车手的合计用时。先判罚，再选最佳有效成绩。
public static class RaceScore
{
    public static readonly string[] Clauses = ["D 6.7–6.8", "D 5.6–5.8", "D 7.4–7.8", "D 8.17–8.19"];
    static readonly double[] Ratio = [1.25, 1.50, 1.45, 1.50], Base = [2.5, 3.5, 7.5, 50], Bonus = [47.5, 71.5, 142.5, 250];
    public static string Rule(int i) => $"{Clauses[i]}    Tmax = {F(Ratio[i])} × Tmin\nS = {F(Base[i])} + {F(Bonus[i])} × max(0, ((Tmax / T){(i == 0 ? "²" : "")} − 1) / ((Tmax / Tmin){(i == 0 ? "²" : "")} − 1))";
    public static Table Run(Design d, int i)
    {
        string prefix = "score" + i;
        var lines = d.S(prefix + "Runs").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Check(lines.Length > 0 && (i != 3 || lines.Length == 1), "请填写有效记录。耐久只填一行两位车手的合计时间。");
        var rows = new List<double[]>();
        double fastest = d.N(prefix + "Best"), limit = d.N(prefix + "Limit", fastest * Ratio[i]);
        int idx = 0;
        foreach (var line in lines)
        {
            var cells = line.Split([' ', ',', '，', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (line.ToUpperInvariant() is "DNF" or "DQ" or "DNS")
            {
                Check(i != 3 || line.ToUpperInvariant() != "DNF", "耐久未完赛请填 DNF 已完成圈数 总圈数");
                rows.Add([++idx, double.NaN, 0, double.NaN, 0, 0]);
                continue;
            }
            if (i == 3 && cells.Length == 3 && cells[0].ToUpperInvariant() == "DNF")
            {
                double done = Parse(cells[1]), all = Parse(cells[2]);
                Check(all > 0 && done >= 0 && done <= all && done == Floor(done) && all == Floor(all), "请核对已完成圈数及总圈数");
                rows.Add([++idx, double.NaN, 0, double.NaN, 20 * done / all, 0]);
                continue;
            }
            var r = cells.Select(Parse).ToArray();
            Check(r.Length == 5 && r.All(v => double.IsFinite(v) && v >= 0) && r[0] > 0 && (i == 0 ? r[1] > 0 : r[1] == 0) && Floor(r[2]) == r[2] && Floor(r[3]) == r[3], "每行五列。非绕环项目第二列填 0，判罚次数用非负整数。");
            double raw = i == 0 ? (r[0] + r[1]) / 2 : r[0];
            double penalty = r[2] * (i == 0 ? .25 : 2) + r[3] * 20 + r[4];
            if (i < 2 && r[3] > 0)
            {
                rows.Add([++idx, raw, 0, double.NaN, 0, 0]);
                continue;
            }
            double t = raw + penalty;
            Check(fastest > 0 && fastest <= t, "请输入赛事最快修正用时。不能慢于本车最快有效成绩。");
            Check(limit >= fastest * Ratio[i] && (i == 3 || limit == fastest * Ratio[i]), "请检查耐久 Tmax，只允许按裁判决定调高");
            int power = i == 0 ? 2 : 1;
            double points = Base[i] + Bonus[i] * Max(0, (Pow(limit / t, power) - 1) / (Pow(limit / fastest, power) - 1));
            rows.Add([++idx, raw, penalty, t, points, 1]);
        }
        var best = rows.OrderByDescending(r => r[4]).ThenBy(r => r[5] == 1 ? r[3] : double.PositiveInfinity).First();
        return new(["轮次", "原始时间 s", "罚时 s", "修正时间 s", "项目分", "完赛标记"], rows, $"2026 电车组参考试算 · {Clauses[i]} · {F(best[4])} 分" + (best[5] == 1 ? $"   第 {best[0]} 轮   T = {F(best[3])} s   Tmin = {F(fastest)} s   Tmax = {F(limit)} s" : "   无完赛记录"));
    }
}
public partial class Studio
{
    void ScorePage()
    {
        int i = discipline;
        string prefix = "score" + i, key = "计分" + Events.Names[i];
        var (input, output) = Split();
        var entry = Card(input, "成绩与判罚", "2026 电车组 · 公开版本试算。请核对当季规则、补充通知与裁判判罚。");
        Field(entry, prefix + "Best", "赛事最快修正时间 Tmin / s", "", 235);
        if (i == 3)
            Field(entry, prefix + "Limit", "裁判调高的 Tmax / s · 可留空", "", 244);
        Hint(entry, i == 0 ? "每行依次填右圈秒、左圈秒、碰锥数、出界数、其他罚秒。" : (i == 3 ? "两位车手的合计净用时" : "每轮原始用时") + "（秒）、0、碰锥数、出界数、其他罚秒。");
        Hint(entry, (i < 2 ? "出界按本轮未完赛。" : "经裁判确认的漏桩按出界计，避免重复计罚。") + (i == 3 ? "未完赛填 DNF 已完成圈数 总圈数。" : "可单独填 DNF。") + "未出发填 DNS，取消资格填 DQ。");
        Choice(entry, prefix + "Source", "成绩来源", ["实测", "预测"]);
        Field(entry, prefix + "Runs", "每次一行 · 空格或制表符分隔", "", 247, 5);
        Btn(entry, "计算得分", () => { D.Record(key, RaceScore.Run(D, i)); Touch(); ShowPage(17, true); }, true);
        Btn(entry, "追加当前预测用时", () => Edit(() =>
        {
            Check(D.Results.ContainsKey(Events.Names[i]), "先完成当前赛项的预测");
            var t = D.Results[Events.Names[i]];
            Check(D.Current(Events.Names[i], t), "请先重新计算赛项预测");
            if (i == 3)
                Check(t.Rows.All(r => r[8] >= 0) && D.S(prefix + "Runs").Trim() == "", "耐久电量不足或已有记录，请核对");
            var raw = i == 0 ? $"{t.Rows[0][1]:R} {t.Rows[1][1]:R}" : $"{t.Rows[^1][2]:R} 0";
            Check(D.S(prefix + "Runs").Trim() == "" || D.S(prefix + "Source") == "预测", "请先清空实测记录或另存方案");
            D.Set(prefix + "Source", "预测");
            D.Set(prefix + "Runs", (D.S(prefix + "Runs") + "\n" + raw + " 0 0 0").Trim());
        }));
        Hint(entry, "追加后形成独立记录，不会随预测刷新。计分仅取本次填写的记录。");
        var p = Card(output, "计分依据");
        Formula(p, RaceScore.Rule(i), "T 为修正用时。只计四项动态成绩，效率分另计。");
        if (D.Results.TryGetValue(key, out var data))
        {
            if (!D.Current(key, data))
                Hint(p, "记录有变动，请重新计分", "warn");
            Hint(p, data.Note, "blue");
            foreach (var row in data.Rows)
                Hint(p, $"第 {row[0]} 轮    " + (row[5] == 1 ? $"{F(row[1])} + {F(row[2])} = {F(row[3])} s" : "未完赛或无效") + $"    {F(row[4])} 分");
        }
        var total = Card(output, "四项合计");
        double sum = 0;
        int count = 0;
        foreach (var name in Events.Names)
        {
            string id = "计分" + name;
            if (!D.Results.TryGetValue(id, out var t) || !D.Current(id, t))
            {
                Hint(total, name + "    待计分");
                continue;
            }
            double s = t.Rows.Max(x => x[4]);
            sum += s;
            count++;
            Hint(total, name + "    " + F(s) + " 分");
        }
        Hint(total, count == 4 ? $"{F(sum)} / 575 分" : "四项全部计算后汇总。", "blue");
    }
}
