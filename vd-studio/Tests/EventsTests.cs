using VD;
using Xunit;
using static System.Math;
namespace Checks;

public class EventsTests
{
    static Design Car()
    {
        var d = new Design();
        foreach (string v in "curb 250|frontPct 45|evLat 1.2|evCap 180|evForce 1000|evBrake 1|evPower 100|evLength 60|evLeft 10|evRight 10|evLaps 2|evEff 90|evEnergy 2".Split('|'))
        {
            var p = v.Split(' ');
            d.Set(p[0], p[1]);
        }
        d.Set("evCross", "0 0\n50 0\n55 .1\n80 .1\n85 0\n130 0");
        d.Set("evEnd", d.S("evCross"));
        return d;
    }
    [Fact]
    public void Skid()
    {
        var t = Events.Run(Car(), 0, new());
        Assert.Equal(Tau * Sqrt(10 / (1.2 * Calc.G)), t.Rows[1][1], 9);
        Assert.Equal(t.Rows[0][1], t.Rows[1][1]);
    }
    [Fact]
    public void Sprint()
    {
        var d = Car();
        d.Set("evLat", "");
        var t = Events.Run(d, 1, new());
        Assert.Equal(Sqrt(30), t.Rows[^1][2], 5);
        d.Set("evPower", "8");
        t = Events.Run(d, 1, new());
        Assert.True(t.Rows.Max(r => r[5]) < 8.001);
        Assert.True(t.Rows[^1][2] > Sqrt(30));
    }
    [Fact]
    public void Bend()
    {
        var d = Car();
        var a = Events.Run(d, 2, new());
        Assert.Contains(a.Rows, r => r[0] < 55 && r[3] < 0);
        Assert.All(a.Rows, r => Assert.True(Abs(r[4]) <= 1.200001));
        d.Set("evStep", "0.25");
        Assert.InRange(Abs(a.Rows[^1][2] / Events.Run(d, 2, new()).Rows[^1][2] - 1), 0, .01);
    }
    [Fact]
    public void Energy()
    {
        var d = Car();
        var t = Events.Run(d, 3, new());
        Assert.Equal(260, t.Rows[^1][0]);
        Assert.True(t.Rows[260][1] > 0);
        d.Set("evRegen", "50");
        d.Set("evEnergy", "0.001");
        var s = Events.Run(d, 3, new());
        Assert.True(s.Rows[^1][7] < t.Rows[^1][7]);
        Assert.Contains("不足", s.Note);
        d.Set("evEnd", "0 0\n130 .1");
        Assert.Throws<ArgumentException>(() => Events.Run(d, 3, new()));
    }
}
