using Duet;
using Steamworks;
using Steamworks.Ugc;

internal static class SongTests
{
    private static string Open(Songs songs, string file)
    {
        songs.Request("w:123", file);
        for (int i = 0; i < 10 && songs.Loading; i++) { UnityEngine.Time.frameCount++; songs.Poll(); }
        Check.Is(!songs.Failed && !songs.Loading, "level did not open: " + songs.Status);
        return Path.GetFileName(GCS.customLevelPaths[0]);
    }

    internal static void WorkshopUpdateIsNotSkipped()
    {
        string root = Path.Combine(Path.GetTempPath(), "duet-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "steamapps", "workshop", "content", "977950", "123");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "main.adofai"), "");
            var state = Item.Steam[123] = new Item.State { Directory = folder };
            SteamUGC.OnDownload = () => { state.Installed = true; state.NeedsUpdate = false; };
            var songs = new Songs();
            Check.Is(Songs.NeedsDownload("w:123"), "a missing item needs no download");
            Check.Eq("main.adofai", Open(songs, null), "first download");
            Check.Eq(1, SteamUGC.Downloads, "first download count");
            Check.Is(!Songs.NeedsDownload("w:123"), "an up-to-date item asks for consent again");
            Open(songs, null);
            Check.Eq(1, SteamUGC.Downloads, "a retry went back to Steam");

            // The author publishes an update with a new chart while the game stays open.
            state.NeedsUpdate = true;
            SteamUGC.OnDownload = () => { File.WriteAllText(Path.Combine(folder, "Hard.adofai"), ""); state.NeedsUpdate = false; };
            Check.Is(Songs.NeedsDownload("w:123"), "an outdated item was treated as ready");
            Check.Eq("Hard.adofai", Open(songs, LevelFile.Mark("Hard.adofai")), "the host's new chart");
            Check.Eq(2, SteamUGC.Downloads, "the update was not requested");

            // Steam has not flagged the update yet, but the host's chart is not in the folder.
            SteamUGC.OnDownload = () => File.WriteAllText(Path.Combine(folder, "Extra.adofai"), "");
            string extra = LevelFile.Mark("Extra.adofai");
            Check.Is(Songs.NeedsDownload("w:123", extra) && !Songs.NeedsDownload("w:123"), "a missing chart must go through download consent");
            Check.Eq("Extra.adofai", Open(songs, extra), "missing chart was not fetched");
        }
        finally { Directory.Delete(root, true); }
    }
}
