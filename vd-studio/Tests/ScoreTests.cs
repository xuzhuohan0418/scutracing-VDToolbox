using Xunit;
using VD;
namespace Checks;

public class ScoreTests
{
    static Design Trial(int i, string raw)
    {
        var d = new Design();
        d.Set($"score{i}Best", "10");
        d.Set($"score{i}Runs", raw);
        return d;
    }
    [Theory]
    [InlineData(0, 50, 2.5)]
    [InlineData(1, 75, 3.5)]
    [InlineData(2, 150, 7.5)]
    [InlineData(3, 300, 50)]
    public void Limits(int i, double max, double min)
    {
        Assert.Equal(max, RaceScore.Run(Trial(i, i == 0 ? "9 11 0 0 0" : "10 0 0 0 0"), i).Rows.Single()[4], 8);
        Assert.Equal(min, RaceScore.Run(Trial(i, i == 0 ? "30 30 0 0 0" : "30 0 0 0 0"), i).Rows.Single()[4], 8);
    }
    [Fact]
    public void Penalties()
    {
        var d = Trial(0, "9 11 2 0 0\n10 10 0 1 0\nDNF");
        var r = RaceScore.Run(d, 0).Rows;
        Assert.Equal(10.5, r[0][3]);
        Assert.Equal(2.5 + 47.5 * ((12.5 / 10.5) * (12.5 / 10.5) - 1) / .5625, r[0][4], 7);
        Assert.Equal(0, r[1][4]);
        Assert.Equal(0, r[2][4]);
        Assert.Equal(34, RaceScore.Run(Trial(2, "10 0 1 1 2"), 2).Rows[0][3]);
        Assert.Equal(0, RaceScore.Run(Trial(1, "10 0 0 1 0"), 1).Rows[0][4]);
    }
    [Fact]
    public void Partial()
    {
        Assert.Equal(12, RaceScore.Run(Trial(3, "DNF 6 10"), 3).Rows[0][4]);
        var d = Trial(3, "16 0 0 0 0");
        d.Set("score3Limit", "20");
        Assert.Equal(112.5, RaceScore.Run(d, 3).Rows[0][4]);
        Assert.Throws<ArgumentException>(() => RaceScore.Run(Trial(0, "8 8 0 0 0"), 0));
    }
    [Fact]
    public void ScoreVersion()
    {
        var d = Trial(2, "10 0 0 0 0");
        var name = "计分高速避障";
        d.Record(name, RaceScore.Run(d, 2));
        d.Set("score3Best", "15");
        Assert.True(d.Current(name, d.Results[name]));
        d.Set("score2Best", "9");
        Assert.False(d.Current(name, d.Results[name]));
    }
}
