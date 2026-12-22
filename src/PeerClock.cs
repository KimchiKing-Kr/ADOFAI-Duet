using System;
using System.Collections.Generic;

namespace Duet
{
    /// <summary>
    /// Maps the partner's clock onto ours. The quickest recent round trip has the least room
    /// for a one-sided delay, so one slow reply must never replace a better measurement.
    /// </summary>
    internal sealed class PeerClock
    {
        private const long Window = 30000;
        private readonly List<(long at, int rtt, long offset)> _samples = new List<(long, int, long)>();

        public int Rtt => _samples.Count == 0 ? -1 : _samples[_samples.Count - 1].rtt;
        public long Offset { get; private set; }

        public void Add(long sent, long remote, long received)
        {
            int rtt = (int)Math.Max(0, received - sent);
            _samples.RemoveAll(s => received - s.at > Window);
            _samples.Add((received, rtt, remote - sent - rtt / 2));
            var best = _samples[0];
            foreach (var s in _samples)
                if (s.rtt <= best.rtt) best = s;
            Offset = best.offset;
        }

        /// <summary>The slowest of the last few replies. Scheduled messages must outrun it.</summary>
        public int Slowest
        {
            get
            {
                int worst = Rtt;
                for (int i = Math.Max(0, _samples.Count - 8); i < _samples.Count; i++)
                    worst = Math.Max(worst, _samples[i].rtt);
                return worst;
            }
        }
    }
}
