using System;

namespace Duet
{
    // Polling can see multiple keys in the same frame. Hit also reports some of
    // those keys individually. Reconcile the two counts instead of adding them.
    internal struct PartnerPresses
    {
        private int _tile, _frame, _callbacks, _observed, _total;

        public int Observe(int tile, int frame, int polled, bool hit)
        {
            if (tile < 1 || tile < _tile) return 0;
            if (tile != _tile)
            {
                _tile = tile;
                _total = _callbacks = _observed = 0;
            }
            if (frame != _frame)
            {
                _frame = frame;
                _callbacks = _observed = 0;
            }
            if (hit) _callbacks++;
            int count = Math.Max(polled, _callbacks);
            if (count <= _observed) return 0;
            _total += count - _observed;
            _observed = count;
            return _total;
        }
    }

    internal static class Timing
    {
        // All times are in song seconds. Keep the edges between fast notes unscored.
        public static bool SharedPress(double difference, double before, double after, double pitch) =>
            before > 0 && after > 0 && pitch > 0 &&
            Math.Abs(difference) <= Math.Min(.070 * pitch, Math.Min(before, after) * .32);
    }
}
