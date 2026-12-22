using System;
using System.Globalization;

namespace Duet
{
    /// <summary>Names one chart inside a Workshop item without sending its file name.</summary>
    internal static class LevelFile
    {
        private const string Folder = "/workshop/content/977950/";

        // FNV-1a over the lower-case name. Both peers hash their own local files.
        public static string Mark(string fileName)
        {
            uint hash = 2166136261;
            foreach (char c in fileName.ToLowerInvariant())
                unchecked { hash = (hash ^ c) * 16777619; }
            return hash.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>One dash between two runs of ASCII letters or digits, such as 1-X.</summary>
        public static bool IsOfficialId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            int dash = -1;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (c == '-' && dash < 0) { dash = i; continue; }
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) return false;
            }
            return dash > 0 && dash < id.Length - 1;
        }

        public static bool ValidMark(string mark)
        {
            if (mark == null || mark.Length != 8) return false;
            foreach (char c in mark)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        /// <summary>Accepts the item's folder or any file inside it.</summary>
        public static bool TryWorkshopId(string fullPath, out ulong id)
        {
            id = 0;
            if (string.IsNullOrEmpty(fullPath)) return false;
            string path = fullPath.Replace('\\', '/');
            int index = path.IndexOf(Folder, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return false;
            string tail = path.Substring(index + Folder.Length);
            int end = tail.IndexOf('/');
            if (end >= 0) tail = tail.Substring(0, end);
            return ulong.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }
    }
}
