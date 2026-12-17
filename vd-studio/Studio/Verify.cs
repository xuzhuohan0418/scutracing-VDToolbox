using System.Windows.Media.Imaging;
namespace VD;

public partial class Studio
{
    public void Verify(string directory)
    {
        verifying = true;
        Directory.CreateDirectory(directory);
        string Out(string f) => Path.Combine(directory, f);
        if (File.Exists(Out("input.vdproj")))
            project = Project.Load(Out("input.vdproj"));
        Width = 1280;
        Height = 830;
        var root = (FrameworkElement)Content;
        bool thorough = directory.Contains("quality");
        var measure = new List<string>();
        var sheet = new DrawingVisual();
        using (var preview = sheet.RenderOpen())
        {

            MotionService.Reduce = true;
            for (int pass = 0; pass < (thorough ? 4 : 1); pass++)
                for (int i = 0; i < titles.Length * 2; i++)
                {
                    if (i % titles.Length == 0)
                    {
                        night = i >= titles.Length;
                        Theme();
                    }
                    int wide = new[] { 1280, 1190, 1024, 960 }[pass], high = new[] { 830, 780, 700, 600 }[pass];
                    Width = wide;
                    Height = high;
                    ShowPage(i % titles.Length);
                    if (i % titles.Length == 17)
                    {
                        focusKey = "evRight";
                        focusTitle = "右圈轨迹半径 m";
                        Inspect();
                    }
                    main.BeginAnimation(OpacityProperty, null);
                    root.Measure(new(wide, high));
                    root.Arrange(new Rect(0, 0, wide, high));
                    root.UpdateLayout();
                    Check(main.Children.Count > 1, "工作区未生成 " + i);
                    int dpi = new[] { 96, 120, 144, 192 }[pass];
                    var bmp = new RenderTargetBitmap(wide * dpi / 96, high * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                    bmp.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bmp));
                    if (pass == 0)
                        preview.DrawImage(bmp, new Rect(i % 5 * 320, i / 5 * 207, 320, 207));
                    measure.Add($"{dpi},{i},{scroll.ScrollableWidth},{scroll.ViewportWidth},{main.ActualWidth},{top.ActualHeight}");
                    Check(main.ActualWidth <= scroll.ViewportWidth + 1 && top.ActualHeight < 78, "布局溢出 " + measure[^1]);
                    using var fs = File.Create(Out((pass == 0 ? "" : dpi + "-") + i + ".png"));
                    png.Save(fs);
                }
        }
        var cover = new RenderTargetBitmap(1600, 1656, 96, 96, PixelFormats.Pbgra32);
        cover.Render(sheet);
        var save = new PngBitmapEncoder();
        save.Frames.Add(BitmapFrame.Create(cover));
        using (var target = File.Create(Out("sheets.png")))
            save.Save(target);
        File.WriteAllLines(Out("layout.csv"), measure);
        if (thorough)
        {
            Width = 1280;
            Height = 830;
            var live = project;
            project = new Project { Cases = [live.D.Clone()] };
            scoring = true;
            focusKey = "score0Best";
            focusTitle = "赛事最快修正时间 Tmin / s";
            for (discipline = 0; discipline < 4; discipline++)
            {
                focusKey = $"score{discipline}Best";
                ShowPage(17);
                root.Measure(new(1280, 830));
                root.Arrange(new Rect(0, 0, 1280, 830));
                root.UpdateLayout();
                var shot = new RenderTargetBitmap(1280, 830, 96, 96, PixelFormats.Pbgra32);
                shot.Render(root);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(shot));
                using var fs = File.Create(Out($"score-{discipline}.png"));
                enc.Save(fs);
            }
            discipline = 0;
            scoring = false;
            foreach (var name in SuspensionArchitecture.Names)
            {
                D.Set("flayout", name);
                D.Set("frollMR", "1");
                D.Set("frollK", "65");
                ShowPage(3);
                root.Measure(new(1280, 830));
                root.Arrange(new Rect(0, 0, 1280, 830));
                root.UpdateLayout();
            }
            D.Set("tyMetric", "联合滑移包络");
            ShowPage(13);
            root.Measure(new(1280, 830));
            root.Arrange(new Rect(0, 0, 1280, 830));
            root.UpdateLayout();
            project.Cases.Add(D.Clone());
            ShowPage(10);
            root.Measure(new(1280, 830));
            root.Arrange(new Rect(0, 0, 1280, 830));
            root.UpdateLayout();
            project = live;
        }
        project.Save(Out("roundtrip.vdproj"));
        var p = Project.Load(Out("roundtrip.vdproj"));
        DataFiles.Excel(Out("report.xlsx"), p.D.Results, p);
        DataFiles.Pdf(Out("report.pdf"), p);
        foreach (var t in p.D.Results.Values)
        {
            new Plot(t, 1).Svg(Out("chart.svg"));
            break;
        }
        // 用真实 WPF 编辑控件检验输入、重算、撤销、方案隔离。
        autosave.Stop();
        var original = project;
        project = new Project();
        project.Cases[0] = original.D.Clone();
        Width = 1280;
        Height = 830;
        ShowPage(3);
        IEnumerable<TextBox> Inputs(DependencyObject o)
        {
            if (o is TextBox box)
            {
                yield return box;
                yield break;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                foreach (var child in Inputs(VisualTreeHelper.GetChild(o, i)))
                    yield return child;
        }
        var form = Inputs(main).Where(b => b.Tag != null).ToDictionary(b => (string)b.Tag);
        foreach (var (key, value) in original.D.V)
            if (form.TryGetValue(key, out var box))
                box.Text = value;
        if (Rate(original.D, 0) > 0)
        {
            Check(Rate(original.D, 0) == Rate(D, 0), "控件未更新弹簧计算");
            string prev = D.S("FLr");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int j = 0; j < 30; j++)
            {
                form["FLr"].Text = (1 + .01 * j).ToString();
                root.Measure(new(1280, 830));
                root.Arrange(new Rect(0, 0, 1280, 830));
                root.UpdateLayout();
            }
            File.WriteAllText(Out("input-ms.txt"), (watch.Elapsed.TotalMilliseconds / 30).ToString("F3"));
            form["FLr"].Text = prev;
            form["FLr"].Text = "";
            History(true);
            Check(D.S("FLr") == prev, "撤销失败");
            History(false);
            Check(D.S("FLr") == "", "重做失败");
            History(true);
            Duplicate();
            D.Set("FLr", "");
            Check(project.Cases[0].S("FLr") == prev, "方案未隔离");
        }
        dirty = false;
        File.WriteAllText(Out("ok.txt"), "VD Studio desktop verification OK");
    }
}
