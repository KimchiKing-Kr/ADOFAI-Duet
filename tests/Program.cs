using Duet;

static class Check
{
    public static void Is(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Eq<T>(T expected, T actual, string message) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message}: expected {expected}, got {actual}"); }
}

sealed class Network
{
    private sealed record Packet(long Due, bool ToRed, string Text);
    private readonly List<Packet> _packets = [];
    private readonly List<string> _redOut = [];
    private readonly List<string> _blueOut = [];
    private readonly long _delay;
    public long ReturnDelay;
    public bool Legacy;
    public string Ignore;
    public long RedPaused, BluePaused;
    public long Now;
    public long RedOrigin = 5_000_000, BlueOrigin = 2_000_000;
    public Session Red { get; }
    public Session Blue { get; }
    public int RedSent => _redOut.Count;
    public int BlueSent => _blueOut.Count;
    public int BluePauses => _blueOut.Count(s => s.Contains("|pause") || s.Contains("|resume"));
    public bool Drop { get; set; }
    public bool Duplicate { get; set; }
    // Extra one-way delay per packet. The channel is ordered, so a slow packet holds back the rest.
    public Func<bool, long> Jitter;
    private readonly long[] _lastDue = new long[2];
    public Network(long delay = 0, bool create = true)
    {
        _delay = ReturnDelay = delay;
        if (!create) return;
        Red = new Session(true, s => Queue(false, s, _redOut), () => Now + RedOrigin);
        Blue = new Session(false, s => Queue(true, s, _blueOut), () => Now + BlueOrigin);
    }
    private void Queue(bool toRed, string text, List<string> log)
    {
        log.Add(text);
        if (Drop || Ignore != null && text.EndsWith(Ignore) || Legacy && text.Contains("|timing|")) return;
        long due = Now + (toRed ? ReturnDelay : _delay) + (Jitter?.Invoke(toRed) ?? 0);
        int lane = toRed ? 1 : 0;
        if (Jitter != null) due = _lastDue[lane] = Math.Max(due, _lastDue[lane]);
        var packet = new Packet(due, toRed, text);
        _packets.Add(packet);
        if (Duplicate) _packets.Add(packet);
    }
    public void Step(long ms = 10)
    {
        if (Red.Paused) RedPaused += ms;
        if (Blue.Paused) BluePaused += ms;
        Now += ms;
        Red.Tick(); Blue.Tick();
        foreach (var p in _packets.Where(p => p.Due <= Now).ToArray())
        {
            _packets.Remove(p);
            (p.ToRed ? Red : Blue).Receive(p.Text);
        }
        Red.Tick(); Blue.Tick();
    }
    public void Until(Func<bool> done, int timeout = 30000)
    {
        for (int i = 0; i < timeout / 10 && !done(); i++) Step();
        Check.Is(done(), "virtual-time condition timed out");
    }
    public string HostPacket(string op) => _redOut.Last(s => s.Split('|').Skip(2).First() == op);
}

static class Tests
{
    static void Pair(Network n) { n.Until(() => n.Red.Paired && n.Blue.Paired); }
    static void Start(Network n, string blueSignature = "same", string redSignature = "same", int speed = 125, bool practice = true)
    {
        Pair(n);
        n.Red.Offer("b:1-X", speed, practice);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Blue.Loaded(blueSignature, blueSignature);
        n.Red.Loaded(redSignature, redSignature);
        try { n.Until(() => n.Red.State == Phase.Countdown && n.Blue.State == Phase.Countdown, 15000); }
        catch { Console.WriteLine($"states {n.Red.State}/{n.Blue.State} RTT {n.Red.Rtt}/{n.Blue.Rtt} ready {n.Red.Ready}/{n.Blue.Ready} status {n.Red.Error}/{n.Blue.Error}"); throw; }
        long host = n.Red.StartAt, guest = n.Blue.StartAt;
        Check.Is(Math.Abs((guest - n.BlueOrigin) - (host - n.RedOrigin)) <= 50, "clock-origin adjusted start differs by more than 50 ms");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing, 15000);
        Check.Eq(speed, n.Blue.Speed, "practice speed not copied");
        Check.Eq(practice, n.Blue.Practice, "practice flag not copied");
    }
    static void HandshakeStartAndHighDelay()
    {
        var n = new Network(300); Start(n);
        Check.Is(n.Red.Rtt >= 500 && n.Blue.Rtt >= 500, "high-delay RTT not measured");
        Check.Eq("b:1-X", n.Blue.Song, "song did not transfer");
        Check.Is(n.Blue.Active && n.Red.Active, "both peers must start");
    }
    static void MismatchStops()
    {
        var n = new Network(20); Pair(n); n.Red.Offer("w:123456789", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading); n.Blue.Loaded("blue"); n.Red.Loaded("red");
        n.Until(() => n.Red.State == Phase.Error || n.Blue.State == Phase.Error);
        Check.Eq(Phase.Error, n.Red.State, "host should reject different charts");
    }
    static void HitsDeathsAndJointFinish()
    {
        var n = new Network(5); Start(n, speed: 175, practice: true);
        n.Red.Hit(1, 10, true); n.Red.Hit(1, 20, false); n.Red.Hit(2, -15, false);
        n.Until(() => n.Blue.Fire.Count == 2);
        Check.Eq(1, n.Blue.Fire.Exact, "duplicate tile counted");
        n.Red.Finish(); n.Until(() => n.Red.State == Phase.Waiting);
        for (int i = 0; i < 5; i++) n.Step();
        n.Blue.Finish(); n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
    }
    static void LastNoteLossAndSimultaneousLosses()
    {
        var n = new Network(0); Start(n);
        n.Blue.Miss(99); n.Red.Finish(); n.Until(() => n.Blue.State == Phase.Lost && n.Red.State == Phase.Lost);
        Check.Is(n.Red.State != Phase.Won, "finish incorrectly overruled last-note loss");
        Check.Eq(Phase.Lost, n.Red.State, "loss did not converge to host");

        var m = new Network(0); Start(m); m.Red.Miss(8); m.Blue.Miss(8);
        m.Until(() => m.Red.State == Phase.Lost && m.Blue.State == Phase.Lost);
        for (int i = 0; i < 3; i++) m.Step();
        Check.Is(m.Red.FailedRed && m.Blue.FailedRed, "simultaneous tie must select red failure");
        Check.Eq(1, m.Red.Fire.Deaths, "red death duplicated in tie");
        Check.Eq(0, m.Red.Ice.Deaths, "blue death should be removed in tie");
    }
    static void StaleDuplicateMalformed()
    {
        var n = new Network(0); Start(n); n.Duplicate = true; n.Red.Hit(1, 5, true); n.Until(() => n.Blue.Fire.Count == 1);
        string header = n.HostPacket("hit").Split('|')[0] + "|" + n.Red.Round + "|";
        n.Blue.Receive(header + "hit|1|5|1"); n.Blue.Receive(header + "hit|2|999999|1");
        n.Blue.Receive(header + "hit|999999999|0|1");
        Check.Eq(1, n.Blue.Fire.Count, "duplicate or malformed hit was accepted");
        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Blue.Loaded("x"); n.Red.Loaded("x");
        n.Step();
        n.Blue.Receive(header + "ready|stale");
        Check.Is(n.Blue.Ready && n.Blue.State == Phase.Loading, "stale round changed state");
        n.Until(() => n.Blue.State == Phase.Playing && n.Red.State == Phase.Playing);
    }
    static void LastTilePause()
    {
        var n = new Network(100); Start(n);
        n.Red.Finish(); n.Blue.Pause(true);
        n.Until(() => n.Red.Paused);
        for (int i = 0; i < 1900; i++) n.Step();
        Check.Eq(Phase.Waiting, n.Red.State, "pause expired the partner's finish");
        n.Blue.Pause(false);
        n.Until(() => !n.Red.Paused);
        n.Blue.Finish();
        n.Until(() => n.Blue.State == Phase.Won && n.Red.State == Phase.Won);
    }
    static void FirstContactTimeout()
    {
        var n = new Network { Drop = true };
        for (int i = 0; i < 1499; i++) n.Step();
        Check.Eq(Phase.Pairing, n.Red.State, "first contact expired early");
        n.Step(20);
        Check.Eq(Phase.Closed, n.Red.State, "silent peer left host waiting");
        Check.Eq(Phase.Closed, n.Blue.State, "silent peer left guest waiting");
        Check.Is(!string.IsNullOrEmpty(n.Blue.Error), "no retry explanation");
        int sent = n.RedSent;
        n.Step(1000);
        Check.Eq(sent, n.RedSent, "closed connection kept greeting");
        var slow = new Network { Drop = true };
        slow.Step(13700); slow.Drop = false; Pair(slow);
        slow.Step(1500);
        Check.Is(slow.Red.Paired && slow.Blue.Paired, "old deadline cut off working pair");
    }
    static void PauseDurationAcrossPeers()
    {
        var n = new Network(170);
        Start(n);
        n.ReturnDelay = 50;
        for (int turn = 0; turn < 6; turn++)
        {
            var sender = turn % 2 == 0 ? n.Red : n.Blue;
            var other = turn % 2 == 0 ? n.Blue : n.Red;
            sender.Pause(true);
            Check.Is(sender.Paused, "local pause delayed");
            n.Until(() => other.Paused);
            n.Step(180);
            (turn % 3 == 0 ? other : sender).Pause(false);
            n.Until(() => !n.Red.Paused && !n.Blue.Paused, 2000);
            Console.WriteLine($"pause {turn + 1}: {n.RedPaused}/{n.BluePaused} ms");
            Check.Is(Math.Abs(n.RedPaused - n.BluePaused) <= 10, "pause drift accumulated");
        }
    }
    static void ExtendedChartAndLegacyPeer()
    {
        var n = new Network(20); Pair(n);
        n.Red.Offer("b:1-1", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Red.Loaded("same", "hold-2");
        n.Blue.Loaded("same", "hold-4");
        n.Until(() => n.Red.State == Phase.Error && n.Blue.State == Phase.Error);
        Check.Is(n.Red.Error.Contains("채보"), "extended chart mismatch was not explained");
        var old = new Network(50) { Legacy = true };
        Start(old);
        Check.Is(!old.Red.TimedPause && !old.Blue.TimedPause, "old peer negotiated timed pauses");
        old.Red.Pause(true); old.Until(() => old.Blue.Paused);
        old.Blue.Pause(false);
        Check.Is(!old.Blue.Paused, "legacy pause didn't resume immediately");
        old.Until(() => !old.Red.Paused);
    }
    static void PauseRaceAndStaleResume()
    {
        var n = new Network(160) { Duplicate = true }; Start(n);
        n.Red.Pause(true); n.Blue.Pause(true);
        n.Step(200);
        n.Red.Pause(false); n.Step(60); n.Blue.Pause(false);
        Check.Is(n.Red.Paused && n.Blue.Paused, "native playback would resume before agreement");
        n.Until(() => !n.Red.Paused && !n.Blue.Paused, 2000);
        Check.Eq(n.RedPaused, n.BluePaused, "simultaneous resumes picked different targets");
        string old = n.HostPacket("resume");
        n.Blue.Pause(true); n.Until(() => n.Red.Paused);
        n.Blue.Receive(old); n.Step(1000);
        Check.Is(n.Blue.Paused, "stale resume released a newer pause");
        n.Red.Pause(false); n.Until(() => !n.Red.Paused && !n.Blue.Paused, 2000);
        Check.Eq(n.RedPaused, n.BluePaused, "cross-player resume changed relative timing");
    }
    static void TimeoutAndDisconnect()
    {
        var n = new Network(0); Pair(n); n.Drop = true;
        for (int i = 0; i < 8100; i++) n.Step();
        Check.Eq(Phase.Closed, n.Red.State, "disconnect timeout did not close");

        var m = new Network(0); Pair(m); m.Red.Offer("b:1-X", 100, false);
        for (int i = 0; i < 15010; i++) m.Step(10);
        Check.Eq(Phase.Error, m.Red.State, "load timeout did not abort");
    }
    static void RealDelayLastNoteCapsScoresAndKeepsInFlightSix()
    {
        var n = new Network(245); Start(n, "chart", "chart");
        for (int tile = 1; tile <= 8; tile++) n.Red.Hit(tile, tile == 6 ? 50 : -tile, tile == 6);
        for (int tile = 1; tile <= 6; tile++) n.Blue.Hit(tile, tile == 6 ? -50 : tile, tile == 6);
        n.Blue.Miss(7);
        Check.Eq(0, n.Blue.Fire.Count, "remote hits should not score before network delivery");
        Check.Eq(0, n.Red.Ice.Count, "remote hits should not score before network delivery");
        n.Until(() => n.Red.State == Phase.Lost && n.Blue.State == Phase.Lost);
        for (int i = 0; i < 60; i++) n.Step();
        foreach (Session peer in new[] { n.Red, n.Blue })
        {
            Check.Is(peer.Fire.Tile <= 6 && peer.Ice.Tile <= 6, "score advanced past the shared failed tile");
            Check.Eq(6, peer.Fire.Count, "fire score should include delivered tiles 1 through 6 only");
            Check.Eq(6, peer.Ice.Count, "ice score should include delivered tiles 1 through 6 only");
        }
        Check.Eq(50, n.Blue.Fire.Offset, "positive hit offset was not preserved");
        Check.Eq(-50, n.Red.Ice.Offset, "negative hit offset was not preserved");
    }
    static void ReturnGuardsOldMissAndPauseDoesNotEcho()
    {
        var n = new Network(245); Start(n);
        string old = n.HostPacket("song").Split('|')[0] + "|" + n.Red.Round + "|miss|7";
        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 100, false); n.Until(() => n.Blue.State == Phase.Loading);
        n.Blue.Receive(old);
        Check.Eq(Phase.Loading, n.Blue.State, "stale previous-round miss changed the new round");

        n.Blue.Loaded("same"); n.Red.Loaded("same");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing, 15000);
        int before = n.BluePauses;
        n.Red.Pause(true); n.Until(() => n.Blue.Paused);
        Check.Eq(before, n.BluePauses, "receiving pause echoed another pause packet");
        int resumeBefore = n.BluePauses;
        n.Red.Pause(false); n.Until(() => !n.Blue.Paused);
        Check.Eq(resumeBefore, n.BluePauses, "receiving resume echoed another resume packet");
    }
    static void IncomingHitOnlyChangesScore()
    {
        var n = new Network(0); Start(n);
        string[] hostHeader = n.HostPacket("song").Split('|');
        string packet = hostHeader[0] + "|" + n.Red.Round + "|hit|99|50|1";
        int sent = n.BlueSent;
        n.Blue.Receive(packet);
        Check.Eq(sent, n.BlueSent, "incoming hit caused an outgoing callback or packet");
        Check.Is(n.Blue.Fire.Tile == 99 && n.Blue.Fire.Offset == 50, "incoming hit did not only update remote score");
    }
    static void HostColorAuthorityAndOffer()
    {
        var oldVersion = new Network(0);
        oldVersion.Blue.Receive("DUET3|guest|0123456789abcdef0123456789abcdef|old-peer");
        Check.Eq(Phase.Closed, oldVersion.Blue.State, "legacy peer did not receive an incompatible-version rejection");
        Check.Is(oldVersion.Blue.Error?.Contains("듀엣 버전", StringComparison.Ordinal) == true, "legacy handshake did not explain version mismatch");

        var n = new Network(245); Pair(n);
        Session host = n.Red, guest = n.Blue;
        Check.Is(host.Host && !guest.Host, "host identity changed with color");
        Check.Is(host.Red && !guest.Red, "default colors should be host red and guest blue");
        n.Duplicate = true;
        guest.ChooseColor(true);
        Check.Is(!guest.Red, "guest changed color in lobby");
        host.ChooseColor(false);
        n.Until(() => !host.Red && guest.Red);
        host.ChooseColor(true);
        n.Until(() => host.Red && !guest.Red);
        // Miss the preview entirely. The round offer must still carry the final assignment.
        n.Drop = true;
        host.ChooseColor(false);
        n.Drop = false;
        Check.Is(!guest.Red, "guest must not have seen the dropped preview");
        guest.Offer("b:1-1", 100, false);
        Check.Eq(Phase.Lobby, guest.State, "guest gained host authority");
        host.Offer("b:1-X", 150, true);
        n.Until(() => guest.State == Phase.Loading);
        host.ChooseColor(true);
        Check.Is(!host.Red && guest.Red, "color changed outside lobby");
        guest.Loaded("chart"); host.Loaded("chart");
        n.Until(() => host.State == Phase.Playing && guest.State == Phase.Playing, 15000);
        Check.Is(!host.Red && guest.Red, "normal Offer did not carry authoritative host color");
        host.Hit(1, 7, true); guest.Hit(2, -9, false);
        n.Until(() => host.Ice.Count == 1 && host.Fire.Count == 1 && guest.Fire.Count == 1 && guest.Ice.Count == 1);
        Check.Eq(7, guest.Ice.Offset, "host hit did not score as ice");
        Check.Eq(-9, host.Fire.Offset, "guest hit did not score as fire");
        host.Miss(3);
        n.Until(() => host.State == Phase.Lost && guest.State == Phase.Lost);
        Check.Is(!host.FailedRed && !guest.FailedRed, "failure color followed host role instead of current blue color");
        Check.Eq(1, host.Ice.Deaths, "blue host death was attributed to red");
        Check.Eq(1, guest.Ice.Deaths, "guest did not receive blue death attribution");
    }
    static void ColorSwapRoundsKeepHumanDeaths()
    {
        var n = new Network(80); Pair(n);
        Session host = n.Red, guest = n.Blue;
        host.ChooseColor(false); n.Until(() => guest.Red);
        host.Offer("b:1-X", 100, false);
        n.Until(() => guest.State == Phase.Loading);
        guest.Loaded("same"); host.Loaded("same");
        n.Until(() => host.State == Phase.Playing && guest.State == Phase.Playing, 15000);
        host.Miss(5); n.Until(() => host.State == Phase.Lost && guest.State == Phase.Lost);
        int deathsAfterFirst = host.Fire.Deaths + host.Ice.Deaths;
        Check.Eq(1, deathsAfterFirst, "host's first death was not recorded");

        host.Return(); n.Until(() => guest.State == Phase.Lobby);
        host.ChooseColor(true); n.Until(() => guest.Red == false);
        host.Offer("b:1-X", 100, false);
        n.Until(() => guest.State == Phase.Loading);
        Check.Is(host.Red && !guest.Red, "round color swap did not follow host choice");
        guest.Loaded("same"); host.Loaded("same");
        n.Until(() => host.State == Phase.Playing && guest.State == Phase.Playing, 15000);
        Check.Eq(deathsAfterFirst, host.Fire.Deaths, "same-song swap did not keep deaths with the host");
        Check.Eq(deathsAfterFirst, guest.Fire.Deaths, "guest sees the wrong death count for host");
        Check.Eq(0, guest.Ice.Deaths, "guest inherited the host's deaths");
        guest.Miss(6); n.Until(() => host.State == Phase.Lost && guest.State == Phase.Lost);
        Check.Eq(2, host.Fire.Deaths + host.Ice.Deaths, "new human death was not cumulative after swap");

        host.Return(); n.Until(() => guest.State == Phase.Lobby);
        host.Offer("w:987654321", 100, false);
        n.Until(() => guest.State == Phase.Loading);
        Check.Eq(0, host.Fire.Deaths + host.Ice.Deaths, "new song did not clear cumulative deaths");
        Check.Eq(0, guest.Fire.Deaths + guest.Ice.Deaths, "new song did not clear guest cumulative deaths");
    }
    static void PracticeRangeRoundTripsAndRetries()
    {
        var n = new Network(35); Pair(n);
        n.Red.Offer("b:1-X", 125, true, 7, 32);
        Check.Eq(7, n.Red.PracticeFirst, "host practice start was not stored");
        Check.Eq(32, n.Red.PracticeLength, "host practice length was not stored");
        Check.Eq(38, n.Red.PracticeEnd, "host practice end was not inclusive");
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(7, n.Blue.PracticeFirst, "practice start was not transmitted");
        Check.Eq(32, n.Blue.PracticeLength, "practice length was not transmitted");
        Check.Eq(38, n.Blue.PracticeEnd, "guest practice end was not inclusive");
        n.Blue.Loaded("same"); n.Red.Loaded("same");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing, 15000);

        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 100, true, 2, 4);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(2, n.Red.PracticeFirst, "retry kept stale practice start");
        Check.Eq(4, n.Red.PracticeLength, "retry kept stale practice length");
        Check.Eq(5, n.Blue.PracticeEnd, "retry range did not reach guest");

        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(1, n.Red.PracticeFirst, "non-practice host start default changed");
        Check.Eq(20, n.Red.PracticeLength, "non-practice host length default changed");
        Check.Eq(1, n.Blue.PracticeFirst, "non-practice defaults were not transmitted");
        Check.Eq(20, n.Blue.PracticeLength, "non-practice defaults were not transmitted");
    }
    static void PracticeRangeRejectsInvalidOffersAndLegacyProtocol()
    {
        var n = new Network(0); Pair(n);
        int sent = n.RedSent;
        n.Red.Offer("b:1-X", 100, true, 0, 20);
        n.Red.Offer("b:1-X", 100, true, 1, 0);
        n.Red.Offer("b:1-X", 100, true, 999_982, 20);
        Check.Eq(Phase.Lobby, n.Red.State, "invalid local practice range changed state");
        Check.Eq(sent, n.RedSent, "invalid local practice range was sent");

        // Queue a maximum-boundary valid offer to obtain the current session key. The packet has
        // not yet been delivered, so malformed variants can be tested against the guest's lobby.
        n.Red.Offer("b:1-X", 100, true, 999_981, 20);
        string[] header = n.HostPacket("song").Split('|');
        string key = header[0];
        string round = header[1];
        n.Blue.Receive(key + "|" + round + "|song|b:1-X|100|1|r|0|20|0|0");
        Check.Eq(Phase.Lobby, n.Blue.State, "peer offer with zero start was accepted");
        n.Blue.Receive(key + "|" + round + "|song|b:1-X|100|1|r|1|0|0|0");
        Check.Eq(Phase.Lobby, n.Blue.State, "peer offer with zero length was accepted");
        n.Blue.Receive(key + "|" + round + "|song|b:1-X|100|1|r|999982|20|0|0");
        Check.Eq(Phase.Lobby, n.Blue.State, "peer offer whose end exceeds limit was accepted");
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(1_000_000, n.Blue.PracticeEnd, "maximum valid practice end was rejected or changed");

        var old = new Network(0, create: false);
        var guest = new Session(false, _ => { }, () => old.Now);
        guest.Receive("DUET2|r|0123456789abcdef0123456789abcdef|old-peer");
        Check.Eq(Phase.Closed, guest.State, "older practice protocol did not close pairing");
        Check.Is(guest.Error?.Contains("듀엣 버전", StringComparison.Ordinal) == true, "protocol mismatch did not explain the required update");
    }
    static void NoFailOverlapsAndCheckpointRetry()
    {
        var n = new Network(40); Pair(n);
        n.Red.Offer("b:1-X", 100, false, noFail: true);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Red.Loaded("same"); n.Blue.Loaded("same");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing, 15000);
        Check.Is(n.Blue.NoFail && n.Red.NoFail, "no-fail option was not synchronized");
        n.Red.Hit(1, 0, true); n.Blue.Hit(1, 0, true);
        int redSent = n.RedSent, blueSent = n.BlueSent;
        n.Red.Overlap(2); n.Red.Overlap(2); n.Blue.Miss(3); n.Blue.Miss(3);
        Check.Eq(redSent + 1, n.RedSent, "duplicate overlap emitted more than one packet");
        Check.Eq(blueSent + 1, n.BlueSent, "duplicate no-fail miss emitted more than one packet");
        n.Red.CheckpointReached(4); n.Blue.CheckpointReached(4);
        n.Until(() => n.Red.Checkpoint == 4 && n.Blue.Checkpoint == 4);
        n.Red.Hit(5, 0, false); n.Blue.Hit(5, 0, false);
        n.Red.Miss(6); n.Blue.Overlap(6);
        n.Until(() => n.Red.Fire.Misses == 1 && n.Red.Ice.Misses == 1 && n.Red.Ice.Overlaps == 1);
        Check.Eq(1, n.Red.Fire.Overlaps, "repeated overlap on one tile counted twice");
        Check.Eq(Phase.Playing, n.Red.State, "no-fail miss ended the run");

        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Red.Loaded("same"); n.Blue.Loaded("same");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing, 15000);
        n.Red.Hit(1, 0, true); n.Blue.Hit(1, 0, true);
        n.Red.CheckpointReached(4); n.Blue.CheckpointReached(4);
        n.Until(() => n.Red.Checkpoint == 4 && n.Blue.Checkpoint == 4);
        n.Red.Hit(5, 0, false); n.Blue.Hit(5, 0, false);
        n.Red.Miss(6);
        n.Until(() => n.Red.State == Phase.Lost && n.Blue.State == Phase.Lost);
        string[] header = n.HostPacket("song").Split('|');
        n.Red.Receive(header[0] + "|" + n.Red.Round + "|cp|7");
        Check.Eq(4, n.Red.Checkpoint, "late checkpoint beyond failure advanced restart point");
        int nextRound = n.Red.Round + 1;
        n.Blue.Receive(header[0] + "|" + nextRound + "|song|b:1-X|100|0|r|1|20|0|5");
        Check.Eq(Phase.Lost, n.Blue.State, "peer offer beyond common checkpoint was accepted");
        n.Blue.Receive(header[0] + "|" + nextRound + "|song|b:1-X|100|0|r|1|20|1|4");
        Check.Eq(Phase.Lost, n.Blue.State, "checkpoint retry with changed failure rules was accepted");
        n.Red.Offer("b:1-X", 100, false, resume: 4);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(4, n.Blue.Resume, "checkpoint resume was not transmitted");
        Check.Eq(1, n.Red.Fire.Count, "checkpoint retry kept later local hits");
        Check.Eq(1, n.Red.Ice.Count, "checkpoint retry kept later remote hits");
        Check.Eq(0, n.Red.Fire.Misses, "checkpoint retry kept post-checkpoint miss");
        Check.Eq(1, n.Red.Fire.Deaths, "checkpoint retry discarded death count");
        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        Check.Eq(0, n.Red.Checkpoint, "return did not clear checkpoint");
        int sent = n.RedSent;
        n.Red.Offer("b:1-X", 100, false, noFail: true, resume: 4);
        Check.Eq(sent, n.RedSent, "stale checkpoint resume after return was sent");

        var clean = new Network(0); Start(clean, practice: false);
        clean.Red.Hit(1, 0, true); clean.Blue.Hit(1, 0, true);
        clean.Red.Finish(); clean.Until(() => clean.Red.State == Phase.Waiting);
        clean.Blue.Finish(); clean.Until(() => clean.Red.CleanDuet && clean.Blue.CleanDuet);
    }

    static void CheckpointRaceAndLastBeat()
    {
        var n = new Network(245); Start(n, practice: false);
        n.Red.CheckpointReached(5); n.Blue.CheckpointReached(6);
        n.Step(250);
        Check.Eq(0, n.Red.Checkpoint, "different checkpoints were treated as a match");
        Check.Eq(0, n.Blue.Checkpoint, "peer invented a common checkpoint");
        n.Red.CheckpointReached(10); n.Blue.CheckpointReached(10);
        n.Red.Overlap(16); n.Blue.Overlap(16);
        n.Red.Miss(13);
        n.Step(250);
        Check.Eq(10, n.Red.Checkpoint, "in-flight earlier checkpoint ignored after local loss");
        Check.Eq(10, n.Blue.Checkpoint, "in-flight earlier checkpoint missing at peer");
        Check.Eq(0, n.Red.Fire.Misses + n.Blue.Fire.Misses, "death also counted as no-fail miss");
        Check.Eq(0, n.Red.Ice.Overlaps + n.Blue.Fire.Overlaps + n.Red.Fire.Overlaps + n.Blue.Ice.Overlaps, "overlap after loss counted");
        n.Red.Return();
        n.Until(() => n.Blue.State == Phase.Lobby);
        Check.Eq(0, n.Blue.Checkpoint, "peer kept the old checkpoint on lobby return");

        var p = new Network(30); Start(p, practice: false);
        foreach (int tile in new[] { 2, 5, 11 })
        {
            p.Red.CheckpointReached(tile); p.Blue.CheckpointReached(tile);
            p.Step(50);
        }
        p.Blue.Miss(5);
        p.Step(50);
        Check.Eq(2, p.Blue.Checkpoint, "failed tile became a checkpoint");
        Check.Eq(2, p.Red.Checkpoint, "peer clamped to a fictitious checkpoint");
        p.Red.Offer("b:1-X", 125, false);
        p.Until(() => p.Blue.State == Phase.Loading);
        Check.Eq(0, p.Red.Checkpoint + p.Blue.Checkpoint, "restart kept stale CP");

        var f = new Network(245); Pair(f);
        f.Red.Offer("b:1-1", 100, false, noFail: true);
        f.Until(() => f.Blue.State == Phase.Loading);
        f.Red.Loaded("match"); f.Blue.Loaded("match");
        f.Until(() => f.Red.State == Phase.Playing && f.Blue.State == Phase.Playing);
        f.Blue.Overlap(8); f.Blue.Miss(9); f.Red.Finish(); f.Blue.Finish();
        f.Until(() => f.Red.State == Phase.Won && f.Blue.State == Phase.Won);
        Check.Eq(1, f.Red.Ice.Misses, "last no-fail miss lost in transit");
        Check.Eq(1, f.Red.Ice.Overlaps, "last overlap lost in transit");
    }

    static void EarlierSharedRetryAfterJitter()
    {
        var n = new Network(70); Start(n, practice: false);
        n.Red.CheckpointReached(2); n.Blue.CheckpointReached(2);
        n.Until(() => n.Red.Checkpoint == 2 && n.Blue.Checkpoint == 2);
        n.Red.CheckpointReached(5); n.Step(80);
        n.Blue.CheckpointReached(5);
        n.Red.Miss(7);
        Check.Eq(2, n.Red.Checkpoint, "host already saw delayed checkpoint");
        Check.Eq(5, n.Blue.Checkpoint, "guest did not see the later checkpoint");
        n.Red.Offer("b:1-X", 125, false, resume: 2);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(2, n.Blue.Resume, "older verified checkpoint was rejected");
        n.Red.Loaded("ok"); n.Blue.Loaded("ok");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing);
        n.Red.Hit(3, 0, true); n.Blue.Hit(4, 0, true);
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(!n.Red.CleanDuet && !n.Blue.CleanDuet, "checkpoint retry awarded a clean full run");
    }

    static void CountPressesOnce()
    {
        PartnerPresses p = default;
        Check.Eq(1, p.Observe(2, 20, 1, false), "missing polled tap");
        Check.Eq(0, p.Observe(2, 20, 1, true), "same press from Hit and poll counted twice");
        Check.Eq(2, p.Observe(2, 20, 2, true), "two physical presses on one frame lost");
        Check.Eq(0, p.Observe(2, 20, 2, false), "duplicate poll counted twice");
        Check.Eq(3, p.Observe(2, 21, 0, true), "second frame hit ignored");
        Check.Eq(0, p.Observe(2, 21, 1, false), "Hit before poll counted twice");
        Check.Eq(2, p.Observe(4, 28, 2, false), "tap count leaked across tiles");
        Check.Eq(0, p.Observe(2, 29, 1, true), "stale tile accepted");
    }
    static void ExtraPressTotals()
    {
        var n = new Network(180); Start(n, practice: false);
        Check.Is(n.Red.PeerCountsPresses && n.Blue.PeerCountsPresses, "peer capability missing");
        n.Duplicate = true;
        n.Red.Overlap(2, 1); n.Red.Overlap(2, 3); n.Red.Overlap(2, 2);
        n.Red.CheckpointReached(3); n.Blue.CheckpointReached(3);
        n.Until(() => n.Red.Checkpoint == 3 && n.Blue.Checkpoint == 3);
        n.Red.Overlap(4, 2); n.Blue.Overlap(5, 3);
        n.Step(200);
        Check.Eq(5L, n.Blue.Fire.ExtraPresses, "duplicate or stale packet changed tap total");
        Check.Eq(2, n.Blue.Fire.Overlaps, "distinct overlapped beats counted incorrectly");
        Check.Eq(3L, n.Red.Ice.ExtraPresses, "remote presses missing");
        string header = n.HostPacket("song").Split('|')[0] + "|" + n.Red.Round + "|overlap|";
        foreach (string data in new[]{"3|-1", "6|0", "7|2147483647", "4|1", "4|3|9", "2|not-a-number"})
            n.Blue.Receive(header + data);
        Check.Eq(5L, n.Blue.Fire.ExtraPresses, "invalid or reordered report changed total");
        n.Blue.Miss(5); n.Step(200);
        Check.Eq(0L, n.Red.Ice.ExtraPresses, "failure did not trim speculative taps");
        n.Red.Offer("b:1-X", 125, false, resume: 3);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(3L, n.Red.Fire.ExtraPresses, "restart did not trim taps");
        Check.Eq(n.Red.Fire.ExtraPresses, n.Blue.Fire.ExtraPresses, "checkpoint totals disagree");
        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        n.Red.Offer("b:1-X", 125, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        Check.Eq(0L, n.Red.Fire.ExtraPresses + n.Blue.Fire.ExtraPresses, "new attempt kept taps");
    }

    static void SharedPressBoundaries()
    {
        Check.Is(Timing.SharedPress(.05, .5, .5, 1), "ordinary shared press inside 70 ms was rejected");
        Check.Is(Timing.SharedPress(-.05, .5, .5, 1), "negative shared press inside 70 ms was rejected");
        Check.Is(!Timing.SharedPress(.071, .5, .5, 1), "press beyond 70 ms was accepted");
        Check.Is(Timing.SharedPress(.02, .08, .2, 1), "press inside narrow-note limit was rejected");
        Check.Is(!Timing.SharedPress(.03, .05, .2, 1), "press outside narrow-note limit was accepted");
        Check.Is(Timing.SharedPress(.09, .5, .5, 2), "pitch-scaled shared press was rejected");
        Check.Is(!Timing.SharedPress(.02, 0, .5, 1), "invalid previous interval was accepted");
        Check.Is(!Timing.SharedPress(.02, .5, -1, 1), "invalid next interval was accepted");
        Check.Is(!Timing.SharedPress(.02, .5, .5, 0), "invalid pitch was accepted");
    }

    static void WithdrawReadyDuringOffer()
    {
        var n = new Network(245);
        Pair(n);
        n.Red.Offer("b:1-1", 100, false);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Red.Loaded("host-level");
        n.Blue.Return();
        n.Until(() => n.Red.State == Phase.Lobby);
        Check.Is(n.Blue.State == Phase.Lobby && n.Blue.Error == null && n.Red.Error == null, "withdrawal should keep both peers in the room");
        Start(n);
        Check.Eq(2, n.Blue.Round, "next offer after withdrawal");
    }
    static void LobbyPreviewAndSilentMarks()
    {
        var n = new Network(40);
        Pair(n);
        n.Red.ShowSelection("b:1-X", 12, true);
        n.Until(() => n.Blue.Preview != null);
        Check.Is(n.Blue.Preview == "b:1-X" && n.Blue.IdleSeconds == 12 && n.Blue.PeerIsPicking, "selection preview");
        n.Red.ShowSelection("w:bad", 0, true);
        n.Step(100);
        Check.Eq("b:1-X",n.Blue.Preview,"invalid preview");
        Start(n);
        Check.Is(n.Blue.Preview == null && n.Blue.PeerMarks && n.Red.PeerMarks, "visual negotiation");
        var visuals = new List<(int, int, int)>();
        n.Blue.PartnerMark = (tile, grade, ms) => visuals.Add((tile, grade, ms));
        n.Red.Judge(2, 50, false, 6);
        n.Red.Overpress(3, 13);
        n.Red.Overpress(3, 99);
        n.Until(() => visuals.Count == 2);
        Check.Eq((2,6,50), visuals[0], "preserve partner grade and local offset");
        Check.Eq((3,13,0), visuals[1], "overload visual");
        string stale=n.HostPacket("hit");
        n.Blue.Receive(stale);
        Check.Is(visuals.Count==2 && n.Blue.Fire.Count==1 && n.Blue.Fire.Overlaps==0, "no replay or overlap penalty");
        n.Red.Finish();
        n.Step(360);
        Check.Is(!n.Red.LongWait && n.Red.State==Phase.Waiting,"short waits must be silent");
        n.Step(970);
        Check.Is(n.Red.LongWait, "long wait feedback");
        n.Blue.Miss(3);
        n.Until(()=>n.Red.State==Phase.Lost);
        n.Red.Offer("b:1-X",125,true);
        n.Until(()=>n.Blue.State==Phase.Loading);
        Check.Is(n.Red.Retry && n.Blue.Retry, "retry did not skip UX countdown");
        n.Blue.Receive(stale);
        Check.Eq(2,visuals.Count,"stale mark");
    }

    static void PartnerTurnOverloadIsAttributedAndNoFailCountsIt()
    {
        var n = new Network(0); Start(n, practice: false);
        n.Red.Hit(1, 0, true); n.Blue.Hit(1, 0, true);
        n.Blue.Overlap(2, 3);
        n.Blue.Overload(2);
        n.Until(() => n.Red.State == Phase.Lost && n.Blue.State == Phase.Lost);
        Check.Is(n.Red.Overloaded && n.Blue.Overloaded, "partner overload was not shared as overload");
        Check.Eq(2, n.Red.FailedAt, "overload failure tile changed");
        Check.Is(!n.Red.FailedRed && !n.Blue.FailedRed, "partner overload blamed the wrong player");
        Check.Eq(1, n.Red.Ice.Deaths, "partner overload death was not attributed to partner");
        Check.Eq(3L, n.Red.Ice.ExtraPresses, "partner-turn extra presses were lost at overload tile");
        Check.Eq(1L, n.Red.Ice.Overlaps, "partner-turn overloaded beat was not counted");
        Check.Eq(1, n.Blue.Ice.Deaths, "overload was not attributed to the guest who pressed");

        var safe = new Network(0); Pair(safe);
        safe.Red.Offer("b:1-X", 125, false, noFail: true);
        safe.Until(() => safe.Blue.State == Phase.Loading);
        safe.Red.Loaded("same"); safe.Blue.Loaded("same");
        safe.Until(() => safe.Red.State == Phase.Playing && safe.Blue.State == Phase.Playing);
        safe.Blue.Overlap(2, 4);
        safe.Blue.Overload(2);
        safe.Until(() => safe.Red.Ice.Misses == 1);
        Check.Eq(Phase.Playing, safe.Red.State, "no-fail partner overload ended the run");
        Check.Is(!safe.Red.Overloaded, "no-fail partner overload marked round as lost");
        Check.Eq(4L, safe.Red.Ice.ExtraPresses, "no-fail overload discarded partner press count");
        safe.Blue.Overload(2);
        safe.Step(50);
        Check.Eq(1, safe.Red.Ice.Misses, "repeated no-fail overload counted same beat twice");
    }
    static void Play(Network n, string song = "b:1-X", bool noFail = false, string file = null)
    {
        n.Red.Offer(song, 100, false, noFail: noFail, file: file);
        n.Until(() => n.Blue.State == Phase.Loading);
        n.Red.Loaded("same", "same"); n.Blue.Loaded("same", "same");
        n.Until(() => n.Red.State == Phase.Playing && n.Blue.State == Phase.Playing);
    }
    static void Run(Network n, int steps) { for (int i = 0; i < steps; i++) n.Step(); }

    static void ReturnCrossingCheckpointRetry()
    {
        var n = new Network(50); Pair(n); Play(n);
        n.Red.CheckpointReached(4); n.Blue.CheckpointReached(4); Run(n, 10);
        n.Red.Miss(8); Run(n, 50);
        n.Blue.Return();
        n.Red.Offer("b:1-X", 100, false, resume: n.Red.Checkpoint);
        Check.Eq(Phase.Loading, n.Red.State, "retry should already be in flight");
        n.Until(() => n.Red.State == Phase.Lobby, 1000);
        Check.Eq(n.Red.Round, n.Blue.Round, "peers disagree about the round after a crossed return");
        n.Red.ChooseColor(false); n.Until(() => n.Blue.Red, 1000);
        Play(n, "b:1-1");

        // A host that never saw the refusal still repairs the round by returning to the lobby.
        var m = new Network(50); Pair(m); Play(m);
        string key = m.HostPacket("song").Split('|')[0];
        m.Blue.Return(); Run(m, 20);
        m.Blue.Receive(key + "|5|lobby");
        Check.Eq(5, m.Blue.Round, "guest did not follow the host's round");
    }
    static void RetryWaitsForTheEarlierLoss()
    {
        var n = new Network(100); Pair(n); Play(n);
        n.Red.CheckpointReached(3); n.Blue.CheckpointReached(3);
        n.Red.CheckpointReached(7); n.Blue.CheckpointReached(7); Run(n, 20);
        n.Blue.Overload(7); n.Red.Miss(8);
        n.Red.Offer("b:1-X", 100, false, resume: n.Red.Checkpoint);
        Check.Eq(Phase.Lost, n.Red.State, "retry left before the partner's loss could arrive");
        n.Until(() => n.Blue.State == Phase.Loading && n.Red.State == Phase.Loading, 1000);
        foreach (var peer in new[] { n.Red, n.Blue })
        {
            Check.Eq(0, peer.Fire.Deaths, "host blamed for the later loss");
            Check.Eq(1, peer.Ice.Deaths, "guest's earlier loss was dropped");
            Check.Eq(3, peer.Resume, "retry kept a checkpoint on the failed tile");
        }
        var left = new Network(100); Pair(left); Play(left);
        left.Red.Miss(8); left.Red.Offer("b:1-X", 100, false); left.Red.Return();
        Run(left, 100);
        Check.Is(left.Red.State == Phase.Lobby && left.Blue.State == Phase.Lobby, "a withdrawn retry started anyway");
    }
    static void ChosenChartTravels()
    {
        string mark = LevelFile.Mark("Hard.adofai");
        Check.Eq(mark, LevelFile.Mark("hard.ADOFAI"), "file name case changed the mark");
        Check.Is(LevelFile.ValidMark(mark) && !LevelFile.ValidMark("..\\evil") && !LevelFile.ValidMark(null), "mark validation");
        var n = new Network(30); Pair(n); Play(n, "w:123", file: mark);
        Check.Eq(mark, n.Blue.File, "guest would open another chart");
        n.Blue.Miss(3); n.Until(() => n.Red.State == Phase.Lost); Run(n, 20);
        Play(n, "w:123", file: mark);
        Check.Is(n.Blue.File == mark && n.Blue.Ice.Deaths == 1, "retry lost the chart or the tally");
        n.Red.Return(); n.Until(() => n.Blue.State == Phase.Lobby);
        Play(n, "w:123");
        Check.Is(n.Blue.File == null && n.Blue.Ice.Deaths == 0, "main chart inherited the other chart's state");

        foreach (string path in new[] { @"D:\Steam\steamapps\workshop\content\977950\123", @"D:\Steam\steamapps\workshop\content\977950\123\main.adofai", "/s/steamapps/workshop/content/977950/123/a.adofai" })
            Check.Is(LevelFile.TryWorkshopId(path, out ulong id) && id == 123, "workshop path not recognized: " + path);
        foreach (string path in new[] { null, @"D:\levels\123\main.adofai", @"D:\steamapps\workshop\content\977950\abc\main.adofai", @"D:\steamapps\workshop\content\1\123\main.adofai" })
            Check.Is(!LevelFile.TryWorkshopId(path, out _), "unrelated path accepted: " + path);
    }
    static void TimingVerdict()
    {
        var n = new Network(120); Pair(n); Play(n);
        n.Red.Hit(1, 10, true); n.Red.Hit(3, -10, true);
        n.Blue.Hit(2, 11, true); n.Blue.Hit(4, 11, true);
        Check.Eq(0, n.Red.Verdict, "verdict before the end");
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == 1 && n.Blue.Verdict == -1, "one millisecond must decide, the same way on both screens");
        Check.Is(n.Red.Fire.AverageOffset == 0 && n.Blue.Ice.AverageOffset == 1100, "early and late lean");
        Check.Is(n.Red.LocalWins == 1 && n.Blue.RemoteWins == 1 && n.Red.RemoteWins == 0, "win tally");

        Play(n, "b:1-1", noFail: true);
        n.Red.Hit(1, 5, true); n.Red.Miss(3); n.Blue.Hit(2, -40, false);
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == -1 && n.Blue.Verdict == 1, "a dropped beat must cost more than a loose one");
        Check.Is(n.Red.LocalWins == 1 && n.Red.RemoteWins == 1 && n.Blue.LocalWins == 1, "tally must survive a song change");

        Play(n);
        n.Red.Hit(1, 7, true); n.Blue.Hit(2, -7, true);
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == 0 && n.Red.LocalWins == 1 && n.Red.RemoteWins == 1, "exact tie");

        Play(n);
        n.Red.JudgeFine(1, 7990, true, 4); n.Blue.JudgeFine(2, -7000, true, 4);
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == 0 && n.Blue.Verdict == 0 && n.Red.LocalWins == 1 && n.Red.RemoteWins == 1, "a gap under 1 ms is a draw");

        Play(n);
        n.Red.JudgeFine(1, 8010, true, 4); n.Blue.JudgeFine(2, -7010, true, 4);
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == -1 && n.Blue.Verdict == 1, "exactly 1 ms must decide, the same way on both screens");
        Check.Is(n.Blue.Fire.AverageError == 801 && n.Blue.Fire.Offset == 8, "microseconds lost on the wire");
        string hit = n.HostPacket("hit");
        Check.Is(hit.EndsWith("|1|8|1|4|8010"), "0.6.1 fields must keep their places: " + hit);

        // 0.6.1 ignores the capability and sends whole milliseconds. Both sides must then use those.
        var old = new Network(20) { Ignore = "|precise" }; Pair(old); Play(old);
        old.Red.JudgeFine(1, 7400, true, 4); old.Blue.JudgeFine(2, 6450, true, 4);
        old.Red.Finish(); old.Blue.Finish();
        old.Until(() => old.Red.State == Phase.Won && old.Blue.State == Phase.Won);
        Check.Is(old.Red.Verdict == -1 && old.Blue.Verdict == 1, "mixed precision split the verdict");
    }
    static void MissingEveryBeatStillLoses()
    {
        var n = new Network(30); Pair(n); Play(n, noFail: true);
        for (int tile = 1; tile <= 8; tile += 2) { n.Red.Hit(tile, 12, true); n.Blue.Miss(tile + 1); }
        n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == 1 && n.Blue.Verdict == -1, "missing every beat avoided the loss");
        Check.Is(n.Red.LocalWins == 1 && n.Blue.RemoteWins == 1 && n.Red.RemoteWins == 0, "win was not counted");
        foreach (var peer in new[] { n.Red, n.Blue })
            Check.Is(peer.Ice.Rated && peer.Ice.AverageError == 20000 && peer.Fire.AverageError == 1200, "average error of the missed side");

        // Having no beat at all, as in a one-tile practice, is not a loss.
        Play(n, "b:1-1", noFail: true);
        n.Red.Hit(1, 12, true); n.Red.Finish(); n.Blue.Finish();
        n.Until(() => n.Red.State == Phase.Won && n.Blue.State == Phase.Won);
        Check.Is(n.Red.Verdict == 0 && n.Red.LocalWins == 1 && !n.Red.Ice.Rated, "a player without a beat was judged");
    }
    static void StartAgreesDespiteJitter()
    {
        long worst = 0, sum = 0; const int seeds = 200;
        for (int seed = 0; seed < seeds; seed++)
        {
            var random = new Random(seed);
            // 25 ms each way, usually a few ms of noise and now and then a one-sided spike.
            var n = new Network(25) { Jitter = _ => random.Next(10) == 0 ? random.Next(40, 200) : random.Next(0, 6) };
            for (int i = 0; i < 15000; i++) n.Step(1);
            n.Red.Offer("b:1-X", 100, false);
            while (n.Blue.State != Phase.Loading) n.Step(1);
            n.Red.Loaded("s", "s"); n.Blue.Loaded("s", "s");
            for (int i = 0; i < 9000 && n.Blue.State != Phase.Countdown; i++) n.Step(1);
            Check.Eq(Phase.Countdown, n.Blue.State, "jitter blocked the start");
            long skew = Math.Abs((n.Blue.StartAt - n.BlueOrigin) - (n.Red.StartAt - n.RedOrigin));
            worst = Math.Max(worst, skew); sum += skew;
        }
        Console.WriteLine($"start skew under jitter: mean {sum / (double)seeds:0.0} ms, worst {worst} ms");
        Check.Is(worst <= 5, "network jitter leaked into the shared start");
    }
    // Two games at 60 and 144 frames per second, with time in microseconds. Packets are only read and
    // answered on a frame, as in the plugin.
    static void StartAcrossFrameRates() { FrameRates(16667, 6944); FrameRates(16667, 16667); FrameRates(4167, 6944); }
    static void FrameRates(int first, int second)
    {
        const int seeds = 100;
        var framed = new List<double>(); var held = new List<double>(); var resumed = new List<double>();
        for (int seed = 0; seed < seeds; seed++)
        {
            var random = new Random(seed);
            long now = 0; long[] origin = { 5_000_000_123, 2_000_000_777 }, period = { first, second };
            long[] next = { random.Next(first), random.Next(second) }, lastDue = new long[2];
            var wire = new[] { new Queue<(long due, string text)>(), new Queue<(long due, string text)>() };
            var peers = new Session[2];
            void Post(int to, string text)
            {
                long delay = 25000 + (random.Next(10) == 0 ? random.Next(40000, 200000) : random.Next(6000));
                lastDue[to] = Math.Max(lastDue[to], now + delay);
                wire[to].Enqueue((lastDue[to], text));
            }
            for (int p = 0; p < 2; p++)
            {
                int me = p;
                peers[p] = new Session(p == 0, t => Post(1 - me, t), () => (now + origin[me]) / 1000, () => now + origin[me]);
            }
            var frameStart = new long[2]; var exactStart = new long[2]; var exactResume = new long[2]; var listen = new long[2];
            void Frames(Func<bool> done, long timeout)
            {
                for (long end = now + timeout; !done();)
                {
                    Check.Is(now < end, "frame simulation timed out");
                    int p = next[0] <= next[1] ? 0 : 1;
                    // During the countdown the plugin also reads between frames.
                    int heard = -1; long first = next[p];
                    for (int i = 0; i < 2; i++)
                        if (wire[i].Count > 0 && peers[i].Syncing && wire[i].Peek().due < first && wire[i].Peek().due <= listen[i])
                        { heard = i; first = wire[i].Peek().due; }
                    if (heard >= 0)
                    {
                        now = Math.Max(now, first);
                        peers[heard].Receive(wire[heard].Dequeue().text); peers[heard].Tick();
                        continue;
                    }
                    now = next[p]; next[p] += period[p] + random.Next(-300, 300);
                    listen[p] = now + Math.Min(12000, period[p] * 6 / 10);
                    var s = peers[p];
                    while (wire[p].Count > 0 && wire[p].Peek().due <= now) s.Receive(wire[p].Dequeue().text);
                    long edge = s.UntilEdge;
                    if (edge <= period[p] * 5 / 4)
                    {
                        if (s.State == Phase.Countdown && exactStart[p] == 0) exactStart[p] = now + Math.Max(0, edge);
                        if (s.Paused && exactResume[p] == 0) exactResume[p] = now + Math.Max(0, edge);
                    }
                    bool counting = s.State == Phase.Countdown;
                    s.Tick();
                    if (counting && s.State == Phase.Playing) frameStart[p] = now;
                }
            }
            Frames(() => peers.All(s => s.Paired), 5_000_000);
            long lobby = now + 15_000_000; Frames(() => now > lobby, 20_000_000);
            peers[0].Offer("b:1-X", 100, false);
            Frames(() => peers[1].State == Phase.Loading, 5_000_000);
            long load = now + 1_100_000; Frames(() => now > load, 5_000_000);
            foreach (var s in peers) s.Loaded("s", "s");
            Frames(() => peers.All(s => s.State == Phase.Playing), 15_000_000);
            framed.Add(Math.Abs(frameStart[0] - frameStart[1]) / 1000d);
            held.Add(Math.Abs(exactStart[0] - exactStart[1]) / 1000d);
            peers[0].Pause(true); long stopped0 = now; Frames(() => peers[1].Paused, 2_000_000); long stopped1 = now;
            peers[1].Pause(false); Frames(() => peers.All(s => !s.Paused), 5_000_000);
            resumed.Add(Math.Abs((exactResume[0] - stopped0) - (exactResume[1] - stopped1)) / 1000d);
        }
        Console.WriteLine($"start skew at {1000000d / first:0}/{1000000d / second:0} fps: next frame mean {framed.Average():0.000} worst {framed.Max():0.000} ms, exact moment mean {held.Average():0.000} worst {held.Max():0.000} ms");
        Console.WriteLine($"  pause length difference: mean {resumed.Average():0.000} worst {resumed.Max():0.000} ms");
        Check.Is(held.Average() < framed.Average() && held.Max() <= 4, "frame or network timing leaked into the shared start");
        Check.Is(resumed.Max() <= .01, "the two pauses differ by more than 0.00001 s");
    }
    static void OfficialIds()
    {
        foreach (string id in new[] { "1-X", "12-3", "MN-EX", "a-b" }) Check.Is(LevelFile.IsOfficialId(id), "rejected " + id);
        foreach (string id in new[] { null, "", "-", "1-", "-X", "1-X-2", "1 -X", "1-X\n", "\u0661-X", "scnGame" }) Check.Is(!LevelFile.IsOfficialId(id), "accepted " + id);
    }
    static void ScoreStaysCheapAndExact()
    {
        var random = new Random(1); var score = new Score(); var all = new List<(int tile, int us)>();
        for (int tile = 1; tile <= 20000; tile++)
        {
            int us = random.Next(-300000, 300000);
            score.Add(tile, us, false); all.Add((tile, us));
        }
        score.TruncateAfter(12345); all.RemoveAll(e => e.tile > 12345);
        Check.Eq((int)Math.Round(all.Sum(e => (decimal)Math.Min(200000, Math.Abs(e.us))) / (10m * all.Count), MidpointRounding.AwayFromZero), score.AverageError, "running error sum drifted");
        Check.Eq((int)Math.Round(all.Sum(e => (decimal)e.us) / (10m * all.Count), MidpointRounding.AwayFromZero), score.AverageOffset, "running offset sum drifted");
        long before = GC.GetAllocatedBytesForCurrentThread(); long sink = 0;
        for (int i = 0; i < 10000; i++) sink += score.AverageError + score.AverageOffset;
        Check.Is(GC.GetAllocatedBytesForCurrentThread() - before < 1000 && sink != 1, "reading a result allocates memory");
        var clock = new PeerClock(); clock.Add(0, 0, 1);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i < 5000; i++) clock.Add(i * 1000, i * 1000, i * 1000 + 40000);
        Check.Is(GC.GetAllocatedBytesForCurrentThread() - before < 1000, "clock sampling allocates memory");
    }
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--game") return GameCheck.Run(args);
        var tests = new Action[] { RoomTests.Run, RoomTests.SameAccountRejoinsBetweenPolls, ChartTests.RelativeChartRules, ExtendedChartAndLegacyPeer, PauseRaceAndStaleResume, PauseDurationAcrossPeers, FirstContactTimeout, WithdrawReadyDuringOffer, PartnerTurnOverloadIsAttributedAndNoFailCountsIt, LobbyPreviewAndSilentMarks, HandshakeStartAndHighDelay, MismatchStops, HitsDeathsAndJointFinish, LastNoteLossAndSimultaneousLosses, StaleDuplicateMalformed, TimeoutAndDisconnect, LastTilePause, RealDelayLastNoteCapsScoresAndKeepsInFlightSix, ReturnGuardsOldMissAndPauseDoesNotEcho, IncomingHitOnlyChangesScore, HostColorAuthorityAndOffer, ColorSwapRoundsKeepHumanDeaths, PracticeRangeRoundTripsAndRetries, PracticeRangeRejectsInvalidOffersAndLegacyProtocol, NoFailOverlapsAndCheckpointRetry, CheckpointRaceAndLastBeat, EarlierSharedRetryAfterJitter, CountPressesOnce, ExtraPressTotals, SharedPressBoundaries, ReturnCrossingCheckpointRetry, RetryWaitsForTheEarlierLoss, ChosenChartTravels, TimingVerdict, StartAgreesDespiteJitter, StartAcrossFrameRates, OfficialIds, MissingEveryBeatStillLoses, SongTests.WorkshopUpdateIsNotSkipped, ScoreStaysCheapAndExact, HostileTests.RandomMessagesNeverBreakTheSession, HostileTests.RoomCodesRejectGarbage, GameCheck.FindsDifferences, GameCheck.ColourNamesIgnoreGameNumbers };
        foreach (var test in tests) { test(); Console.WriteLine("PASS " + test.Method.Name); }
        return 0;
    }
}
