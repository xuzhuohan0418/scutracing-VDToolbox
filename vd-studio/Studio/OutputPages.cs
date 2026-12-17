using System.Text.Json;
namespace VD;

public partial class Studio
{
    string[][]? ReadFile()
    {
        var o = new OpenFileDialog { Filter = "数据文件|*.csv;*.xlsx" };
        if (o.ShowDialog() != true)
            return null;
        var rows = DataFiles.Read(o.FileName);
        Check(rows.Length > 1, "未找到数据行");
        return rows;
    }
    void ImportCurve(string key, int n)
    {
        var rows = ReadFile();
        if (rows == null)
            return;
        Edit(() => { D.Set(key, string.Join("\n", rows.Skip(1).Select(row => string.Join("\t", row)))); D.Curve(key, n); });
    }
    internal static bool VehicleField(string key) => "frontPct curb driver L tf tr h cg Ix Iy Iz radius loaded clear speed previewSpeed rollingRadius bf br minclear maxtravel maxload".Split().Contains(key) || Corners.Any(c => key.StartsWith(c) && "w u kt ct f r z travel stop".Split().Contains(key[2..]));
    void ImportVehicle()
    {
        var a = ReadFile();
        if (a == null)
            return;
        Edit(() =>
        {
            var filled = a.Skip(1).Where(r => r.Length >= 2 && r[1] != "").Select(r => r[0]).ToHashSet();
            if (Corners.Any(c => filled.Contains(c + "w")))
                D.Set("massMode", "四轮秤");
            else if (filled.Contains("frontPct"))
                D.Set("massMode", "轴荷设计");
            foreach (var row in a.Skip(1))
            {
                Check(row.Length >= 2, "格式应为字段、数值");
                if (row[1] == "")
                    continue;
                Check(VehicleField(row[0]) && double.IsFinite(Parse(row[1])), "字段或数值无效 " + row[0]);
                D.Set(row[0] == "speed" ? "previewSpeed" : row[0], row[1]);
            }
        });
    }
    void Calibration()
    {
        var p = Card(main, "采样数据", "读取 CSV 或 Excel 第一张表，首行为唯一通道名。位移统一换算成避振器压缩量 mm，时间为秒。原始采样与处理设置随项目保存。");
        var bar = Row(p);
        Btn(bar, "打开数据文件", () =>
        {
            var rows = ReadFile();
            if (rows == null)
                return;
            Check(rows[0].All(s => s != "") && rows[0].Distinct().Count() == rows[0].Length, "首行通道名不能为空或重复");
            D.Raw["log"] = rows;
            D.Revision++;
            undo.Clear();
            redo.Clear();
            foreach (string ch in Channels)
            {
                D.Set("map" + ch, rows[0].Contains(ch) ? ch : "");
                D.Set("scale" + ch, "1");
            }
            Touch();
            ShowPage(9);
        }, true);
        if (!D.Raw.TryGetValue("log", out var raw))
            return;
        Hint(p, $"{raw.Length - 1} 行   /   {raw[0].Length} 通道");
        var map = Card(main, "通道映射", "换算系数可为负，例如毫秒转秒填 0.001。只需映射当前分析所需通道。");
        var r = Row(map);
        Field(r, "template", "模板名称", "默认", 150);
        Btn(r, "保存模板", () => { project.Maps[D.S("template", "默认")] = JsonSerializer.Serialize(D.V.Where(x => x.Key.StartsWith("map") || x.Key.StartsWith("scale")).ToDictionary()); Touch(); ShowPage(9, true); });
        foreach (var k in project.Maps.Keys)
            Btn(r, "应用 " + k, () => Edit(() => { foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, string>>(project.Maps[k])!) D.Set(kv.Key, kv.Value); }));
        var all = Row(map);
        foreach (string key in Channels)
        {
            var cell = Label(all, key, 262);
            var line = Row(cell);
            Combo(line, new[] { "" }.Concat(raw[0]), D.S("map" + key), s => Edit(() => D.Set("map" + key, s), false), 170);
            Box(line, D.S("scale" + key, "1"), s => Edit(() => D.Set("scale" + key, s), false)).Width = 73;
        }
        p = Card(main, "分析工况", "起止时间按原始秒数截取，截取后时间从零开始并加偏移。仿真叠加使用上一次时域结果，请先确认工况。");
        r = Row(p);
        Choice(r, "channel", "主通道", Channels.Skip(1).ToArray());
        Choice(r, "methodLog", "处理", ["波形", "速度直方图", "频谱", "通道对照", "仿真对照", "台架拟合"]);
        Choice(r, "other", "对照通道", Channels.Skip(2).ToArray());
        if (D.Results.TryGetValue("时域", out var sim))
            Choice(r, "simCol", "仿真信号", sim.Head.Skip(1).ToArray(), 200);
        Fields(p, "from:开始 s|to:结束 s|offset:时间偏移 s:0|cut:低通 Hz:0|limit:低速阈值 mm/s:50|bin:组距:10|bumpstop:限位 mm|span:有效总行程 mm");
        Formula(p, "vᵢ ≈ (sᵢ₊₁ − sᵢ₋₁) / (2 Δt)       Δf = fₛ / N", "数据先对齐到统一时间步。速度按活塞行程换算，频谱使用 Hann 窗。");
        Controls(p, "分析数据", () => Job("标定", (d, w) =>
        {
            string mode = d.S("methodLog", "波形");
            var t = Signals.Series(d, mode == "台架拟合" ? "Velocity" : d.S("channel", "FL"));
            if (mode == "频谱")
                return Signals.Spectrum(t, 1);
            if (mode == "速度直方图")
            {
                Check(Corners.Contains(d.S("channel", "FL")), "速度直方图需要四角位移信号");
                var hist = Signals.Hist(t, d.N("limit", 50), d.N("bin", 10), d.N("bumpstop"));
                double span = d.N("span");
                if (span > 0)
                    hist = hist with
                    {
                        Note = hist.Note + $" · 峰峰行程利用率 {F(100 * (t.Rows.Max(r => r[1]) - t.Rows.Min(r => r[1])) / span)}%"
                    };
                return hist;
            }
            if (mode == "通道对照")
                return Signals.Overlay(t, 1, Signals.Series(d, d.S("other", "FR")), 1);
            if (mode == "仿真对照")
            {
                Check(sim != null, "请先执行时域仿真");
                int k = Array.IndexOf(sim!.Head, d.S("simCol", sim.Head[1]));
                Check(k > 0, "请重选仿真信号");
                var val = Signals.Overlay(t, 1, sim, k);
                return val with
                {
                    Note = val.Note + " · 对照历史仿真，注意参数版本"
                };
            }
            if (mode == "台架拟合")
            {
                var f = Signals.Series(d, "Force");
                var v = t;
                double bin = d.N("bin", 10);
                Check(bin > 0, "检查组距");
                var pairs = Signals.Overlay(v, 1, f, 1).Rows;
                return new Table(["速度 mm/s", "力 N"], pairs.GroupBy(z => Round(z[1] / bin)).OrderBy(g => g.Key).Select(g => new[] { bin * g.Key, g.Key == 0 ? 0 : g.Average(r => r[2]) }).ToList(), "分箱均值拟合，零速强制过原点，应用前检查符号及覆盖范围");
            }
            return t;
        }));
        if (Result("标定", out var t))
        {
            var box = Card(main, "信号结果");
            var a = t.Rows.Select(z => z[1]);
            if (t.Head[0] == "时间 s")
                Hint(box, $"首列信号 RMS {F(Rms(a))}    峰值 {F(a.Max(x => Abs(x)))}");
            Graph(box, t);
            if (t.Head[1] == "力 N")
            {
                Corner(box);
                Btn(box, "写入当前减振器曲线", () => Edit(() =>
                {
                    Check(t.Revision == D.Revision, "标定数据已改变，请重新计算");
                    string c = Corners[corner];
                    D.Set(c + "damp", "台架曲线");
                    D.Set(c + "fv", string.Join("\n", t.Rows.Select(z => $"{z[0]:R}\t{z[1]:R}")));
                    D.Curve(c + "fv");
                }));
            }
        }
    }
    static readonly string[] Channels = ["Time", "FL", "FR", "RL", "RR", "Ax", "Ay", "Az", "Roll", "Pitch", "Force", "Velocity", "WheelLoad", "Speed"];
    void Compare()
    {
        var box = Card(main, "方案快照", "复制后可独立调整参数。数据修改不会回写原始方案。");
        Corner(box);
        foreach (var d in project.Cases)
        {
            var bar = Row(box);
            int idx = project.Cases.IndexOf(d);
            Btn(bar, d.Name, () => { project.Active = idx; ShowPage(10); }, d == D);
            var v = Spring(d, corner);
            Put(bar, Txt($"   偏频 {F(v[5].Value)} Hz     主簧 {F(v[2].Value)} N/mm     减振器 {F(v[11].Value)} N·s/m", 14));
            if (d == D)
                Box(Label(box, "修改当前方案名称", 230), d.Name, x => { d.Name = x; Touch(); });
        }
        Btn(box, "复制当前方案", Duplicate, true);
        var damp = new List<(string name, AxlePoint a)>();
        int count = 0;
        foreach (var d in project.Cases)
        {
            count++;
            try
            {
                damp.Add(($"{count} {d.Name}", new AxlePoint(d, corner)));
            }
            catch (ArgumentException) { }
        }
        if (damp.Count >= 2)
            Graph(Card(main, "阻尼叠加   /   N"), new Table(["速度 mm/s", .. damp.Select(z => z.name)], Enumerable.Range(-100, 201).Select(i => new[] { i * 5d }.Concat(damp.Select(x => x.a.Damper(.005 * i) * x.a.Factor)).ToArray()).ToList()));
        foreach (var key in new[] { "频响 " + Corners[corner], "时域", "标定", "稳态", "瞬态", "八字绕环", "直线加速", "高速避障", "耐久测试" })
        {
            var ds = project.Cases.Where(d => d.Results.ContainsKey(key)).ToArray();
            if (ds.Length < 2)
                continue;
            var a = ds[0].Results[key];
            var valid = ds.Where(d => d.Results[key].Head[0] == a.Head[0] && d.Results[key].Head[1] == a.Head[1] && d.Results[key].Rows.Count > 1).ToList();
            if (valid.Count < 2)
                continue;
            if (valid.Any(d => !d.Current(key, d.Results[key])))
                Hint(main, key + " 含历史记录，请注意版本", "warn");
            var card = Card(main, key);
            var view = new StackPanel();
            var channels = a.Head.Skip(1).Where(s => valid.All(d => d.Results[key].Head.Contains(s))).Distinct().ToArray();
            string channel = key == "瞬态" ? "横摆 °/s" : channels[0];
            void Draw(string name)
            {
                view.Children.Clear();
                var tables = valid.Select(d => d.Results[key]).ToArray();
                var columns = tables.Select(t => Array.IndexOf(t.Head, name)).ToArray();
                var sorted = tables.Select(t => t.Rows.OrderBy(r => r[0]).ToList()).ToArray();
                double lo = sorted.Max(r => r[0][0]), hi = sorted.Min(r => r[^1][0]);
                var rows = sorted[0].Where(r => r[0] >= lo && r[0] <= hi).Select(r => new[] { r[0] }.Concat(sorted.Select((s, i) => Interp(s, r[0], columns[i]))).ToArray()).ToList();
                if (rows.Count < 2)
                {
                    Hint(view, "所选序列的横轴没有足够重叠区间。", "warn");
                    return;
                }
                var t = new Table([a.Head[0], .. valid.Select(d => $"{project.Cases.IndexOf(d) + 1} {d.Name}")], rows, name + " · 按第一组结果在共同范围内插值。");
                Graph(view, t, 1, 2);
            }
            Combo(card, channels, channel, Draw, 220);
            Put(card, view);
            Draw(channel);
        }
    }
    void Library()
    {
        Corner(main);
        var sp = Card(main, "项目零件库", "按模板导入类别、型号、数值、单位、备注。弹簧按当前目标的刚度偏差排序，点击应用后切换至反算。");
        var r = Row(sp);
        Btn(r, "批量导入", () =>
        {
            var data = ReadFile();
            if (data == null)
                return;
            Check(data.Skip(1).All(row => row.Length >= 4 && !string.IsNullOrEmpty(row[1])), "至少需要 4 列和有效型号");
            project.Parts.AddRange(data.Skip(1));
            Touch();
            ShowPage(11);
        }, true);
        Btn(r, "导出零件库", () => Output("csv", file => DataFiles.Write(file, new[] { new[] { "类别", "型号", "数值", "单位", "备注" } }.Concat(project.Parts))));
        var name = Box(Label(sp, "筛选类别或型号", 300), "", _ => { });
        var area = Put(sp, new StackPanel());
        void Draw()
        {
            area.Children.Clear();
            string c = Corners[corner];
            double target = Rate(D, corner) * Sq(D.N(c + "r")) * SuspensionArchitecture.Mult(D, corner) / 1000;
            double Diff(string[] x) => x[0] == "弹簧" ? Abs(Parse(x[2]) * Factor(x[3]) - target) : double.MaxValue;
            foreach (var part in project.Parts.Where(x => string.Join(" ", x).Contains(name.Text, StringComparison.OrdinalIgnoreCase)).OrderBy(Diff))
            {
                var row = Row(area);
                string cat = part[0];
                if (cat is "弹簧" or "轮胎" or "减振器" or "防倾杆" or "材料")
                    Btn(row, "应用", () => Edit(() =>
                    {
                        if (cat == "材料")
                        {
                            string side = corner < 2 ? "f" : "r";
                            var props = part[2].Split('/');
                            Check(props.Length == 3 && props.All(z => Parse(z) > 0), "材料数值请输入 E/G/屈服，单位 GPa/GPa/MPa");
                            D.Set(side + "material", part[1]);
                            D.Set(side + "E", props[0]);
                            D.Set(side + "G", props[1]);
                            D.Set(side + "yield", props[2]);
                            return;
                        }
                        double v = Parse(part[2]);
                        Check(v > 0, "数值应为正");
                        if (cat == "弹簧")
                        {
                            Check(new[] { "N/mm", "lb/in", "N/m", "kgf/mm" }.Contains(part[3]), "刚度单位不支持");
                            D.Set(c + "mode", "反算");
                            D.Set(c + "k", part[2]);
                            D.Set(c + "unit", part[3]);
                        }
                        else if (cat == "轮胎")
                        {
                            Check(part[3] == "N/mm", "需要 N/mm");
                            D.Set(c + "kt", part[2]);
                        }
                        else if (cat == "减振器")
                        {
                            Check(part[3] == "N·s/m", "需要 N·s/m");
                            D.Set(c + "cd", part[2]);
                        }
                        else
                        {
                            Check(part[3] == "N·m/°", "需要 N·m/°");
                            D.Set(corner < 2 ? "bf" : "br", part[2]);
                        }
                    }));
                Put(row, Txt(string.Join("   ", part) + (cat == "弹簧" ? "    Δ " + F(Diff(part)) + " N/mm" : "")));
            }
        }
        name.TextChanged += (_, _) => Draw();
        Draw();
    }
    void Report()
    {
        var p = Card(main, "工程输出", "项目输入、计算依据、方案对比及当前方案的分析结果。过期结果请先复算。");
        var row = Row(p);
        Btn(row, "导出 PDF", () => Output("pdf", f => DataFiles.Pdf(f, project)), true);
        Btn(row, "导出工作簿", () => Output("xlsx", f => DataFiles.Excel(f, D.Results.ToDictionary(x => x.Key + (D.Current(x.Key, x.Value) ? "" : " 历史"), x => x.Value), project)));
        Btn(row, "导出计算表", () => Output("csv", f => DataFiles.Write(f, DataFiles.Results(project))));
        var list = Card(main, "本方案分析记录", "各记录保留运行时输入快照。修改任意参数后保守标为待复算。");
        foreach (var (k, t) in D.Results)
        {
            var r = Row(list);
            Btn(r, "导出快照", () => Output("json", f => File.WriteAllText(f, JsonSerializer.Serialize(t.Input))));
            Put(r, Txt($"{k}     {t.Rows.Count} 行    " + (D.Current(k, t) ? "当前" : "待复算"), 14, D.Current(k, t) ? "ok" : "warn"));
        }
        var info = Card(main, "模型边界");
        Hint(info, "频域采用线性名义参数。七自由度垂向模型不预测横摆和圈速。材料与杆件结果仅用于初选，需独立核验强度、疲劳与装车间隙。");
    }
}
