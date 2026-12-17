using System.IO;
using Xunit;
using VD;

namespace Checks;

public sealed class ConditionTests
{
    [Fact]
    public void LegacyConditionsMigrateWithoutGuessingRollingRadius()
    {
        var old = new Project { Version = 2 };
        var d = old.D;
        d.Set("loaded", "220");
        d.Set("speed", "48");
        d.Set("seed", "17");
        d.Set("low", "2");
        d.Set("handlingModel", "14 DOF");
        d.Record("瞬态", new(["t", "v"], [new[] { 0d, 0d }]));
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".vdproj");
        try
        {
            old.Save(path);
            var project = Project.Load(path);
            Assert.Equal(3, project.Version);
            d = project.D;
            Assert.Equal("220", d.S("loaded"));
            Assert.Empty(d.S("rollingRadius"));
            Assert.All(new[] { "previewSpeed", "verticalSpeed", "steadySpeed", "transientSpeed" }, key => Assert.Equal("48", d.S(key)));
            Assert.Equal("17", d.S("roadSeed"));
            Assert.Equal("17", d.S("searchSeed"));
            Assert.Equal("2", d.S("frequencyLow"));
            Assert.Equal("2", d.S("damperLow"));
            Assert.False(d.Current("瞬态", d.Results["瞬态"]));
            project.Save(path);
            Assert.Equal(d.V.OrderBy(entry => entry.Key), Project.Load(path).D.V.OrderBy(entry => entry.Key));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void UnrelatedStudiesRemainCurrent()
    {
        var d = new Design();
        foreach (var key in new[] { "时域", "频响 FL", "理想阻尼 FL", "稳态" })
            d.Record(key, new(["t", "v"], [new[] { 0d, 0d }]));
        d.Set("steadySpeed", "80");
        d.Set("searchSeed", "4");
        d.Set("damperLow", "3");
        Assert.True(d.Current("时域", d.Results["时域"]));
        Assert.True(d.Current("频响 FL", d.Results["频响 FL"]));
        Assert.False(d.Current("稳态", d.Results["稳态"]));
        Assert.False(d.Current("理想阻尼 FL", d.Results["理想阻尼 FL"]));
        d.Set("roadSeed", "5");
        Assert.False(d.Current("时域", d.Results["时域"]));
    }

    [Fact]
    public void CapacityMapInterpolatesAndRejectsMissingCoverage()
    {
        var d = new Design();
        d.Set("evCapacityMode", "整车轮端能力表");
        d.Set("wheelCapacity", "0 1200 1600\n72 800 1400".Replace("\\n", Environment.NewLine));
        var map = EventCapacity.From(d, 2, 72, 300);
        Assert.Equal(500, map.Drive(10, .5), 8);
        Assert.Equal(5, map.Brake(10), 8);
        Assert.Throws<ArgumentException>(() => EventCapacity.From(d, 2, 73, 300));
    }
}
