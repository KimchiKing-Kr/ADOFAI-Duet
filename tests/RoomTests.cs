using Duet;

public static class RoomTests
{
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
