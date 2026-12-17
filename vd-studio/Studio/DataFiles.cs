using ClosedXML.Excel;
using CsvHelper;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
namespace VD;

public static class DataFiles
{
    public static string[][] Read(string file)
    {
        if (Path.GetExtension(file).ToLower() == ".xlsx")
        {
            using var book = new XLWorkbook(file);
            var sh = book.Worksheets.First();
            int n = sh.LastColumnUsed()?.ColumnNumber() ?? 0;
            Check(n > 0 && n <= 500, "空工作表或列数过多");
            return sh.RowsUsed().Select(row => Enumerable.Range(1, n).Select(i => row.Cell(i).CachedValue.ToString(CultureInfo.InvariantCulture).Trim()).ToArray()).ToArray();
        }
        using var sr = new StreamReader(file, Encoding.UTF8, true);
        using var csv = new CsvReader(sr, new CsvHelper.Configuration.CsvConfiguration(CultureInfo.InvariantCulture) { DetectDelimiter = true, HasHeaderRecord = false });
        List<string[]> rows = [];
        while (csv.Read())
            rows.Add(csv.Parser.Record!.Select(x => x.Trim()).ToArray());
        return rows.ToArray();
    }
    public static void Write(string file, IEnumerable<string[]> rows)
    {
        using var sw = new StreamWriter(file, false, new UTF8Encoding(true));
        using var csv = new CsvWriter(sw, CultureInfo.InvariantCulture);
        foreach (var row in rows)
        {
            foreach (string x in row)
                csv.WriteField(x.Length > 0 && "=+-@".Contains(x[0]) && !double.IsFinite(Parse(x)) ? "'" + x : x);
            csv.NextRecord();
        }
    }
    public static void Csv(string file, Table t) => Write(file, new[] { t.Head }.Concat(t.Rows.Select(r => r.Select(v => double.IsFinite(v) ? v.ToString("R") : "").ToArray())));
    public static void Excel(string file, Dictionary<string, Table> tables, Project? p = null)
    {
        using var book = new XLWorkbook();
        if (p != null)
        {
            var sp = book.AddWorksheet("方案输入");
            sp.Cell(1, 1).InsertData(new[] { new[] { "方案", "字段", "输入" } }.Concat(p.Cases.SelectMany(d => d.V.Select(k => new[] { d.Name, k.Key, k.Value[..Min(k.Value.Length, 32767)] }))));
            sp.Column(1).Width = 22;
            sp.Column(2).Width = 24;
            sp.Column(3).Width = 55;
            var comparison = book.AddWorksheet("设计结果");
            comparison.Cell(1, 1).InsertData(Results(p));
        }
        foreach (var (key, t) in tables)
        {
            var sh = book.AddWorksheet(key);
            for (int j = 0; j < t.Head.Length; j++)
                sh.Cell(1, j + 1).Value = t.Head[j];
            sh.Cell(2, 1).InsertData(t.Rows.Select(row => row.Select(v => double.IsFinite(v) ? (double?)v : null).ToArray()));
        }
        foreach (var sh in book.Worksheets)
        {
            sh.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#196DD7");
            sh.Row(1).Style.Font.FontColor = XLColor.White;
            sh.Row(1).Style.Font.Bold = true;
            sh.SheetView.FreezeRows(1);
            if (sh.Name != "方案输入")
                sh.ColumnsUsed().Width = 22;
        }
        book.SaveAs(file);
    }
    public static IEnumerable<string[]> Results(Project project)
    {
        yield return ["方案", "位置", "指标", "结果", "单位", "计算依据"];
        foreach (var d in project.Cases)
        {
            foreach (var v in Vehicle(d))
                yield return [d.Name, "整车", v.Label, F(v.Value), v.Unit, v.Detail];
            for (int i = 0; i < 4; i++)
                foreach (var v in Spring(d, i))
                    yield return [d.Name, Corners[i], v.Label, F(v.Value), v.Unit, v.Detail];
        }
    }
    public static void Pdf(string file, Project p)
    {
        PdfSharp.Fonts.GlobalFontSettings.FontResolver ??= new ReportFonts();
        using var doc = new PdfDocument();
        doc.Info.Title = "VD Studio · " + p.Name;
        XGraphics g = null!;
        double y = 0;
        var font = new XFont("Microsoft YaHei", 10);
        var title = new XFont("Microsoft YaHei", 16, XFontStyleEx.Bold);
        void Add()
        {
            g?.Dispose();
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            g = XGraphics.FromPdfPage(page);
            g.DrawString("VD STUDIO    /    SUSPENSION                                      " + DateTime.Now.ToString("yyyy-MM-dd") + "     •     " + doc.PageCount, font, XBrushes.RoyalBlue, 38, 36);
            g.DrawLine(XPens.LightGray, 38, 47, 556, 47);
            y = 70;
        }
        void Line(string text, bool heading = false)
        {
            if (y > (heading ? 740 : 792))
                Add();
            var f = heading ? title : font;
            var buf = "";
            foreach (var c in text.Replace("\r", "").Replace('\n', ' '))
            {
                if (g.MeasureString(buf + c, f).Width > 512)
                {
                    g.DrawString(buf, f, XBrushes.Black, 38, y);
                    y += 19;
                    if (y > 792)
                        Add();
                    buf = "";
                }
                buf += c;
            }
            if (buf.Length > 0)
                g.DrawString(buf, f, heading ? XBrushes.RoyalBlue : XBrushes.Black, 38, y);
            y += heading ? 29 : 18;
        }
        Add();
        Line(p.Name + "   /   " + p.D.Name, true);
        Line("工程初算   ·   空白数据以横线表示。未纳入焊缝、疲劳、衬套柔度与实车校验。");
        Line("来源   " + p.D.S("source", "用户录入"));
        Line("MR = 轮跳 / 弹簧行程。计算使用 SI 单位。模型版本 0.9.3");
        foreach (var d in p.Cases)
        {
            Line("方案   " + d.Name, true);
            foreach (var v in Vehicle(d))
                Line($"{v.Label}    {F(v.Value)}  {v.Unit}     {v.Detail}");
            for (int i = 0; i < 4; i++)
            {
                Line(Corners[i] + "   " + CN[i], true);
                foreach (var v in Spring(d, i))
                    Line($"{v.Label}    {F(v.Value)}  {v.Unit}     {v.Detail}");
            }
        }
        Add();
        Line("当前方案   /   输入与硬点", true);
        foreach (var v in p.D.V.OrderBy(k => k.Key))
            Line(v.Key + "    " + (v.Value.Length > 160 ? v.Value[..160] + " … 详见工程文件" : v.Value));
        foreach (var (k, t) in p.D.Results)
        {
            if (t.Rows.Count == 0)
                continue;
            Add();
            Line(k + (!p.D.Current(k, t) ? "   /   输入已改变，历史结果" : "  /   当前结果"), true);
            Line(t.Note);
            Line($"记录 {t.Rows.Count} 行");
            for (int j = 1; j < t.Head.Length; j++)
            {
                var vals = t.Rows.Select(r => r[j]).Where(double.IsFinite).ToArray();
                if (vals.Length == 0)
                    continue;
                Line($"{t.Head[j]}     min  {F(vals.Min())}       max  {F(vals.Max())}       RMS  {F(Rms(vals))}");
            }
            if (k == "时域")
            {
                double min = t.Rows.Min(x => x[8]), travel = t.Rows.Max(x => x[7]);
                var input = t.Input!;
                if (min < Parse(input.GetValueOrDefault("minclear")))
                    Line("警告   最小离地不足");
                if (travel > Parse(input.GetValueOrDefault("maxtravel")))
                    Line("警告   行程超出约束");
            }
            if (y > 595)
                Add();
            var plot = new Plot(t, k == "优化" ? 2 : 1) { Paper = true, Scatter = k == "优化" };
            using var stream = new MemoryStream(plot.Png());
            using var img = XImage.FromStream(stream);
            g.DrawImage(img, 38, y, 515, 185);
            y += 205;
        }
        g.Dispose();
        doc.Save(file);
    }
}

