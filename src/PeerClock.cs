using System;

namespace Duet
{
    /// <summary>
    /// Maps the partner's clock onto ours, in microseconds. Each packet waits for a frame before it is
    /// read, and that wait differs per direction. The quickest trip out and the quickest trip back are
    /// therefore picked separately, from different replies if need be. The window is short enough for
    /// two PC clocks not to drift apart noticeably inside it.
    /// </summary>
    internal sealed class PeerClock
    {
        private const long Window = 10000000;
        // A ring that never allocates while a song is playing.
        private readonly (long at, long rtt, long ahead, long back)[] _samples = new (long, long, long, long)[256];
        private int _count, _last = -1;

        /// <summary>Latest round trip in milliseconds, or -1 before the first reply.</summary>
        public int Rtt => _count == 0 ? -1 : (int)(_samples[_last].rtt / 1000);
        public long Offset { get; private set; }

        public void Add(long sent, long remote, long received)
        {
            long rtt = Math.Max(0, received - sent);
            _last = (_last + 1) % _samples.Length;
            _count = Math.Min(_count + 1, _samples.Length);
            _samples[_last] = (received, rtt, remote - sent, received - remote);
            long ahead = long.MaxValue, back = long.MaxValue;
            for (int i = 0; i < _count; i++)
            {
                var s = _samples[(_last - i + _samples.Length) % _samples.Length];
                if (received - s.at > Window) break;
                ahead = Math.Min(ahead, s.ahead);
                back = Math.Min(back, s.back);
            }
            // Trip times cancel when the quickest ones are equal. What is left is the clock difference.
            Offset = (ahead - back) / 2;
        }

        /// <summary>The slowest recent reply, in milliseconds. Scheduled messages must outrun it.</summary>
        public int Slowest
        {
            get
            {
                long worst = 0;
                for (int i = 0; i < _count; i++)
                {
                    var s = _samples[(_last - i + _samples.Length) % _samples.Length];
                    if (_samples[_last].at - s.at > Window) break;
                    worst = Math.Max(worst, s.rtt);
                }
                return (int)((worst + 999) / 1000);
            }
        }
    }
}
