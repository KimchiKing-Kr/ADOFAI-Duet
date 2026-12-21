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
    public long Now;
    public long RedOrigin = 5_000_000, BlueOrigin = 2_000_000;
    public Session Red { get; }
    public Session Blue { get; }
    public int RedSent => _redOut.Count;
    public int BlueSent => _blueOut.Count;
    public bool Drop { get; set; }
    public bool Duplicate { get; set; }
    public Network(long delay = 0, bool create = true)
    {
        _delay = delay;
        if (!create) return;
        Red = new Session(true, s => Queue(false, s, _redOut), () => Now + RedOrigin);
        Blue = new Session(false, s => Queue(true, s, _blueOut), () => Now + BlueOrigin);
    }
    private void Queue(bool toRed, string text, List<string> log)
    {
        log.Add(text);
        if (Drop) return;
        _packets.Add(new Packet(Now + _delay, toRed, text));
        if (Duplicate) _packets.Add(new Packet(Now + _delay, toRed, text));
    }
    public void Step(long ms = 10)
    {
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
        n.Blue.Loaded(blueSignature);
        n.Red.Loaded(redSignature);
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
        int before = n.BlueSent;
        n.Red.Pause(true); n.Until(() => n.Blue.Paused);
        Check.Eq(before, n.BlueSent, "receiving pause echoed another pause packet");
        int resumeBefore = n.BlueSent;
        n.Red.Pause(false); n.Until(() => !n.Blue.Paused);
        Check.Eq(resumeBefore, n.BlueSent, "receiving resume echoed another resume packet");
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
    public static void Main()
    {
        var tests = new Action[] { HandshakeStartAndHighDelay, MismatchStops, HitsDeathsAndJointFinish, LastNoteLossAndSimultaneousLosses, StaleDuplicateMalformed, TimeoutAndDisconnect, LastTilePause, RealDelayLastNoteCapsScoresAndKeepsInFlightSix, ReturnGuardsOldMissAndPauseDoesNotEcho, IncomingHitOnlyChangesScore };
        foreach (var test in tests) { test(); Console.WriteLine("PASS " + test.Method.Name); }
    }
}
