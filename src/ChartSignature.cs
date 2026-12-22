using System;

namespace Duet
{
    // Build both descriptions in one pass. Keep the old calculation for mixed-version rooms.
    internal sealed class ChartSignature
    {
        private long _legacy = 17, _extended = 17;
        private int _count;
        private double _origin;

        public void Add(double entryTime, bool midSpin, bool auto, int holdLength, int planetCount)
        {
            if (_count++ == 0) _origin = entryTime;
            long relativeTime = (long)Math.Round((entryTime - _origin) * 10000);
            int flags = (midSpin ? 1 : 0) + (auto ? 2 : 0);
            unchecked
            {
                _legacy = (_legacy * 31 + relativeTime) * 7 + flags;
                _extended = (_extended * 31 + relativeTime) * 7 + flags;
                _extended = (_extended * 31 + holdLength) * 7 + planetCount;
            }
        }

        public string Describe(int difficulty, int hitMargin, bool extended) =>
            _count + "-" + (extended ? _extended : _legacy).ToString("x") + "-" + difficulty + "-" + hitMargin;
    }
}
