namespace VD;

// 该表给定直线轮端可用力，供距离域赛项预测使用。
public sealed class EventCapacity
{
    readonly double[][]? map;
    readonly double force, power, brake, mass;
    public bool FromMap => map != null;

    EventCapacity(double mass, double force, double power, double brake, double[][]? map)
    {
        this.mass = mass;
        this.force = force;
        this.power = power;
        this.brake = brake;
        this.map = map;
    }

    public static EventCapacity From(Design design, int mode, double maxKmh, double mass)
    {
        if (design.S("evCapacityMode") == "整车轮端能力表")
        {
            var points = design.Curve("wheelCapacity", 3);
            Check(points[0][0] == 0 && points[^1][0] + 1e-8 >= maxKmh &&
                points.All(row => row[1] >= 0 && row[2] > 0), "轮端能力表须从 0 km/h 覆盖至限速，牵引力非负，制动力为正");
            return new(mass, 0, 0, 0, points);
        }

        return new(mass, design.Need("evForce", "轮端总牵引力"), 1000 * design.Need("evPower", "轮端功率"),
            mode == 1 ? G : design.Need("evBrake", "制动极限") * G, null);
    }

    public double Drive(double velocity, double lateralScale) => map == null
        ? Min(force * lateralScale, power / Max(.001, velocity))
        : Interp(map, velocity * 3.6) * lateralScale;

    public double Brake(double velocity) => map == null ? brake : Interp(map, velocity * 3.6, 2) / mass;
}
