using Duet;

internal static class ChartTests
{
    internal static void RelativeChartRules()
    {
        static string Chart(bool extended, double start = 10, int hold = 0, int planets = 2)
        {
            var chart = new ChartSignature();
            chart.Add(start, false, false, 0, 2);
            chart.Add(start + 0.5, false, false, hold, planets);
            return chart.Describe(1, 2, extended);
        }

        // Frozen 0.6.0 result for two tiles half a second apart.
        Check.Eq("2-" + (((17L * 31 * 7) * 31 + 5000) * 7).ToString("x") + "-1-2",
            Chart(false), "mixed-version signature changed");
        Check.Eq(Chart(false), Chart(false, hold: 2, planets: 3), "legacy signature leaked new fields");
        Check.Eq(Chart(true), Chart(true, start: 27.05), "absolute offset affected chart matching");
        Check.Is(Chart(true) != Chart(true, hold: 2), "different hold lengths matched");
        Check.Is(Chart(true) != Chart(true, planets: 3), "different planet counts matched");
    }
}
