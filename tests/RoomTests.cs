using Duet;

public static class RoomTests
{
    public static void SameAccountRejoinsBetweenPolls()
    {
        var binding = new PeerBinding();
        binding.Bind(2);
        binding.Joined(2);
        binding.Left(3);
        binding.Joined(3);
        Check.Is(!binding.Changed(2), "an unrelated or late join reset the pair");
        binding.Left(2);
        Check.Is(!binding.Changed(2), "Steam may still list the departing member");
        binding.Joined(2);
        Check.Is(binding.Changed(2), "the same account rejoined while the host was leaving the song");
        binding.Bind(2);
        binding.Joined(2);
        Check.Is(!binding.Changed(2), "a single rejoin caused a second reconnect");
        binding.Left(2);
        binding.Joined(2);
        binding.Left(2);
        Check.Is(!binding.Changed(2) && binding.Changed(0), "a second departure left a pending reconnect");
        binding.Bind(0);
        Check.Is(binding.Changed(2) && binding.Changed(3), "an empty seat cannot accept a new peer");
    }

    public static void Run()
    {
        if (!RoomCode.TryParse("12345678901234567", out ulong parsed) || parsed != 12345678901234567UL)
            throw new Exception("A valid Steam lobby ID should parse.");
        string shortCode = RoomCode.Format(parsed);
        if (shortCode.Length != 15 || !shortCode.Contains('-') || !RoomCode.TryParse(shortCode, out ulong roundTrip) || roundTrip != parsed)
            throw new Exception("The short Steam lobby code should round trip.");
        foreach (string invalid in new[] { null, "", "0", " 123", "+123", "1.0", "１２３", "ZZZZ-ZZZZ-ZZZZZ", "18446744073709551616", "123456789012345678901" })
            if (RoomCode.TryParse(invalid, out _)) throw new Exception("Invalid lobby code was accepted: " + invalid);
    }
}
