// UI only. All inputs retain their original simulation units and precision.
internal static class BaiyeUnits
{
    private static string Number(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
        if (value != 0 && System.Math.Abs(value) < .005)
            return (value < 0 ? "＞−" : "＜") + .01.ToString("0.00");
        return value.ToString("0.##");
    }

    internal static string Mass(double kg)
    {
        double magnitude = System.Math.Abs(kg);
        if (magnitude >= .999995 || kg == 0) return Number(kg) + " kg";
        if (magnitude >= .000999995) return Number(kg * 1000) + " g";
        return Number(kg * 1000000) + " mg";
    }

    internal static string Rate(double kgPerSecond) =>
        kgPerSecond == 0 ? "0 g/s" : Mass(kgPerSecond) + "/s";

    internal static string Power(double watts) =>
        System.Math.Abs(watts) >= 1000 ? Number(watts / 1000) + " kW" : Number(watts) + " W";

    internal static string Energy(double joules) =>
        System.Math.Abs(joules) >= 1000 ? Number(joules / 1000) + " kJ" : Number(joules) + " J";

    internal static string Heat(double kiloDtuPerSecond)
    {
        double magnitude = System.Math.Abs(kiloDtuPerSecond);
        if (magnitude >= 1000) return Number(kiloDtuPerSecond / 1000) + " MDTU/s";
        if (magnitude >= 1 || magnitude == 0) return Number(kiloDtuPerSecond) + " kDTU/s";
        return Number(kiloDtuPerSecond * 1000) + " DTU/s";
    }
}
