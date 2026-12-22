using Duet;

// A public room lets strangers in, so everything a partner sends is treated as hostile here.
internal static class HostileTests
{
    private static readonly string[] Ops = ["c", "d", "p", "q", "color", "view", "file", "song", "lobby", "abort", "visuals", "precise",
        "press-counts", "sync", "timing", "ready", "go", "cp", "miss", "overload", "hit", "x", "overlap", "end", "pause", "resume", "", "HIT", "zzz"];
    private static readonly string[] Values = ["", "0", "1", "2", "-1", "7", "9", "100", "r", "b", "b:1-X", "w:123", "w:0", "b:../../x", "w:99999999999999999999",
        "2147483647", "-2147483648", "2147483648", "9999999", "10000000", "100000000000000", "9223372036854775807", "1e9", "NaN", " 1", "+1", "0x10", "1.5",
        "\0", "\uD800", "가나다", "%s{0}", "../..", "0123456789abcdef", "<size=9999>"];

    internal static void RandomMessagesNeverBreakTheSession()
    {
        int received = 0;
        var reached = new HashSet<Phase>();
        for (int seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            bool host = seed % 2 == 0;
            long now = 1_000_000;
            var sent = new List<string>();
            var peerOut = new List<string>();
            var victim = new Session(host, sent.Add, () => now, () => now * 1000);
            var peer = new Session(!host, peerOut.Add, () => now + 777, () => (now + 777) * 1000);
            int marks = 0;
            victim.PartnerMark = (tile, grade, ms) => { marks++; Check.Is(tile > 0 && tile < 10000000 && grade is >= 1 and <= 13 && Math.Abs((long)ms) <= 10000, "bad mark"); };
            int fromVictim = 0, fromPeer = 0;
            void Honest(int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    now += 10; victim.Tick(); peer.Tick();
                    for (int end = sent.Count; fromVictim < end;) peer.Receive(sent[fromVictim++]);
                    for (int end = peerOut.Count; fromPeer < end;) victim.Receive(peerOut[fromPeer++]);
                }
            }
            // Walk a different distance into a real game before attacking.
            Honest(100);
            Check.Is(victim.Paired, "honest pairing failed");
            var leader = host ? victim : peer;
            if (seed % 5 > 0) { leader.Offer("b:1-X", 100, false, noFail: seed % 3 == 0); Honest(20); }
            if (seed % 5 > 1) { victim.Loaded("s", "s"); peer.Loaded("s", "s"); Honest(20); }
            if (seed % 5 > 2) Honest(600);
            if (seed % 5 > 3) { victim.Hit(1, 5, true); peer.Hit(2, -5, true); Honest(20); }
            string key = peerOut.Last(m => !m.StartsWith("DUET")).Split('|')[0];

            // Without the key nothing may change, however good the rest looks.
            var before = (victim.State, victim.Round, victim.Song, victim.Red, victim.Paused, victim.Fire.Count, victim.Ice.Count);
            for (int i = 0; i < 100; i++) victim.Receive(Message(random, "wrong", victim.Round, peerOut));
            Check.Is(before == (victim.State, victim.Round, victim.Song, victim.Red, victim.Paused, victim.Fire.Count, victim.Ice.Count), "a message without the key was believed");

            for (int i = 0; i < 1000 && victim.State != Phase.Closed; i++)
            {
                if (random.Next(8) == 0) { now += random.Next(40); victim.Tick(); }
                var mine = victim.Red ? victim.Fire : victim.Ice;
                int hits = mine.Count, answers = sent.Count;
                bool red = victim.Red;
                string message = Message(random, key, victim.Round, peerOut);
                try { victim.Receive(message); }
                catch (Exception e) { throw new Exception($"seed {seed}: '{message}' threw {e.GetType().Name}: {e.Message}"); }
                received++;
                reached.Add(victim.State);
                Check.Is(sent.Count - answers <= 8, $"seed {seed}: '{message}' made us send {sent.Count - answers} messages");
                Check.Is(victim.Red != red || mine.Count <= hits, $"seed {seed}: '{message}' added a hit to our own score");
                foreach (var score in new[] { victim.Fire, victim.Ice })
                    Check.Is(score.AverageError is >= 0 and <= 20000 && Math.Abs(score.AverageOffset) <= 1000000 && score.ExtraPresses >= 0 &&
                        score.Exact >= 0 && score.Exact <= score.Count, $"seed {seed}: '{message}' broke a score");
                Check.Is(victim.Speed is >= 0 and <= 1000 && victim.Rtt >= -1, $"seed {seed}: '{message}' set an impossible value");
            }
            Check.Is(sent.All(m => m.Length <= 170), "we sent a message the partner would refuse");
            // The player can always get out.
            victim.Close();
            Check.Is(victim.State == Phase.Closed, "could not leave");
        }
        Check.Is(received > 100000, "the attack ended early: " + received);
        Check.Is(reached.Contains(Phase.Playing) && reached.Contains(Phase.Loading) && reached.Contains(Phase.Lobby) && reached.Contains(Phase.Countdown), "some states were never attacked");
    }

    private static string Message(Random random, string key, int round, List<string> real)
    {
        if (random.Next(3) == 0)
        {
            // Damage a message that was really sent.
            var parts = real[random.Next(real.Count)].Split('|');
            if (parts[0].Length == 64) parts[0] = key;
            parts[random.Next(parts.Length)] = Values[random.Next(Values.Length)];
            return string.Join("|", parts);
        }
        // "bye" is left out: it legitimately ends the session.
        string text = key + "|" + (random.Next(4) == 0 ? round + 1 : random.Next(20) == 0 ? int.MaxValue : round) + "|" + Ops[random.Next(Ops.Length)];
        for (int i = random.Next(9); i > 0; i--)
            text += "|" + (random.Next(2) == 0 ? random.Next(-5, 400).ToString() : Values[random.Next(Values.Length)]);
        return text;
    }

    internal static void RoomCodesRejectGarbage()
    {
        var random = new Random(7);
        const string letters = "0123456789ABCXYZIOLU-_ \0가|/";
        for (int i = 0; i < 200000; i++)
        {
            var text = new char[random.Next(24)];
            for (int j = 0; j < text.Length; j++) text[j] = letters[random.Next(letters.Length)];
            string code = new(text);
            if (RoomCode.TryParse(code, out ulong id))
                Check.Is(id != 0 && RoomCode.TryParse(RoomCode.Format(id), out ulong again) && again == id, "code does not survive a round trip: " + code);
        }
    }
}
