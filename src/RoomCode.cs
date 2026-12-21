using System.Globalization;
using System.Text;

namespace Duet
{
    /// <summary>Strict textual representation of a Steam lobby ID.</summary>
    internal static class RoomCode
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        public static string Format(ulong id)
        {
            if (id == 0) return "";
            char[] chars = new char[13];
            for (int i = chars.Length - 1; i >= 0; i--) { chars[i] = Alphabet[(int)(id & 31)]; id >>= 5; }
            string code = new string(chars);
            return code.Substring(0, 4) + "-" + code.Substring(4, 4) + "-" + code.Substring(8, 5);
        }

        public static bool TryParse(string code, out ulong id)
        {
            id = 0;
            if (string.IsNullOrEmpty(code)) return false;
            if (code.Length <= 20 && code.AllDigits())
                return ulong.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != 0;
            if (code.Length != 15 || code[4] != '-' || code[9] != '-') return false;
            string compact = code.Remove(9, 1).Remove(4, 1).ToUpperInvariant();
            if (compact.Length != 13) return false;
            foreach (char c in compact)
            {
                int value = Alphabet.IndexOf(c);
                if (value < 0 || (id & 0xF800000000000000UL) != 0) { id = 0; return false; }
                id = (id << 5) | (uint)value;
            }
            return id != 0;
        }
    }

    internal static class RoomCodeText
    {
        public static bool AllDigits(this string value)
        { foreach (char c in value) if (c < '0' || c > '9') return false; return true; }
    }
}
