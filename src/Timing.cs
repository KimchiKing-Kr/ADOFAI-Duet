using System;

namespace Duet
{
    internal static class Timing
    {
        // All times are in song seconds. Keep the edges between fast notes unscored.
        public static bool SharedPress(double difference, double before, double after, double pitch) =>
            before > 0 && after > 0 && pitch > 0 &&
            Math.Abs(difference) <= Math.Min(.070 * pitch, Math.Min(before, after) * .32);
    }
}
