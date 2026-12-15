// IC-R3 memory layout, as decoded from real dumps. Fields marked UNVERIFIED
// are best guesses. Every bit not listed here is preserved untouched.
//
// 0x0000-0x18FF  400 memory channels (A00..H49), 16 bytes each
// 0x1900-0x1C1F  50 scan edges (00A/00b .. 24A/24b), same 16-byte format
// 0x1C20-...     per-band VFO settings (10-byte records), TV channel table
// 0x1F60-0x1F6F  16-character comment (ASCII, space padded)
// 0x1F70-0x1F7F  "IcomCloneFormat3"
//
// Channel record (16 bytes):
//  0-4  frequency, BCD, in Hz (10 digits). Top nibble: bits 0-1 = thousands
//       digit, bit 2 (0x40 of byte 0) = 6.25 kHz-grid flag.  Empty: byte 0 = FF
//  5-7  duplex offset, BCD, 6 digits in units of 100 Hz
//  8    bits 6-7 mode (0 FM, 1 WFM, 2 AM); bits 0-5 tone index (UNVERIFIED)
//  9    bits 0-3 tuning step index; bits 4-7 unknown (duplex/tsql/skip?)
//  10-15 name, ASCII padded with spaces; FF x6 = no name

using System;
using System.Globalization;
using System.Text;

namespace ICR3Clone
{
    public static class R3Mem
    {
        public const int Channels = 400, Edges = 50, Rows = Channels + Edges;
        public const int EdgeBase = 0x1900, CommentAddr = 0x1F60, CommentLen = 16;

        public static readonly string[] Steps =
            { "5", "6.25", "10", "12.5", "15", "20", "25", "30", "50", "100" };
        public static readonly string[] Modes = { "FM", "WFM", "AM" };
        public static readonly double[] Tones = {
            67.0, 69.3, 71.9, 74.4, 77.0, 79.7, 82.5, 85.4, 88.5, 91.5,
            94.8, 97.4, 100.0, 103.5, 107.2, 110.9, 114.8, 118.8, 123.0, 127.3,
            131.8, 136.5, 141.3, 146.2, 151.4, 156.7, 159.8, 162.2, 165.5, 167.9,
            171.3, 173.8, 177.3, 179.9, 183.5, 186.2, 189.9, 192.8, 196.6, 199.5,
            203.5, 206.5, 210.7, 218.1, 225.7, 229.1, 233.6, 241.8, 250.3, 254.1 };
        // Characters the radio offers for names (manual p.17)
        public const string NameChars =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789?!$%#+-/=():;.,_'~ ";

        // Factory-default channel content (seen in every bank) used for new channels.
        static readonly byte[] Template =
            { 0x01, 0x46, 0x01, 0x00, 0x00, 0x00, 0x60, 0x00, 0x08, 0x04,
              0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };

        // Receive coverage (manual, specifications). Non-U.S. versions: 0.495-2450.095 MHz.
        // U.S. version: 0.495-815.995 and 902-2450.095 MHz. A U.S. radio resets its whole
        // memory ("CLEAR" at power-on) if a stored channel is inside the 816-902 MHz gap.
        public const long MinHz = 495000, MaxHz = 2450095000L;
        public const long UsGapLow = 815995000, UsGapHigh = 902000000;

        public static bool InUsGap(long hz) { return hz > UsGapLow && hz < UsGapHigh; }

        // Rows (channels and scan edges) whose frequency a U.S. radio can't store.
        public static System.Collections.Generic.List<int> UsGapRows(byte[] m)
        {
            var rows = new System.Collections.Generic.List<int>();
            for (int r = 0; r < Rows; r++)
            {
                int o = Offset(r);
                if (o + 16 <= m.Length && !IsEmpty(m, o) && InUsGap(GetFreqHz(m, o))) rows.Add(r);
            }
            return rows;
        }

        public static int Offset(int row) { return row < Channels ? row * 16 : EdgeBase + (row - Channels) * 16; }

        public static string Label(int row)
        {
            if (row < Channels) return "ABCDEFGH"[row / 50] + (row % 50).ToString("00");
            int e = row - Channels;
            return (e / 2).ToString("00") + (e % 2 == 0 ? "A" : "b");
        }

        public static bool IsEmpty(byte[] m, int o) { return m[o] == 0xFF; }

        public static void Clear(byte[] m, int o) { for (int i = 0; i < 16; i++) m[o + i] = 0xFF; }

        public static void Init(byte[] m, int o) { Array.Copy(Template, 0, m, o, 16); }

        static int Nib(byte[] m, int o, int i) { return (i % 2 == 0) ? m[o + i / 2] >> 4 : m[o + i / 2] & 0xF; }

        // ---- frequency ----
        public static long GetFreqHz(byte[] m, int o)
        {
            long v = Nib(m, o, 0) & 3;
            for (int i = 1; i < 10; i++)
            {
                int d = Nib(m, o, i);
                if (d > 9) return -1;
                v = v * 10 + d;
            }
            return v;
        }

        public static bool Flag625(byte[] m, int o) { return (m[o] & 0x40) != 0; }

        // Decide the 6.25 kHz-grid flag. Throws if the frequency can't be tuned.
        public static bool ChooseFlag(long hz, int stepIdx)
        {
            bool on5 = hz % 5000 == 0, on625 = hz % 6250 == 0;
            if (!on5 && !on625)
            {
                if (hz < 1620000 && hz % 1000 == 0) return false; // 9 kHz broadcast steps
                throw new ArgumentException("The radio can only tune multiples of 5 kHz or 6.25 kHz.");
            }
            if (!on5) return true;
            if (!on625) return false;
            return stepIdx == 1 || stepIdx == 3; // 6.25 / 12.5 kHz step: 6.25 grid
        }

        public static void SetFreqHz(byte[] m, int o, long hz)
        {
            if (hz < MinHz || hz > MaxHz)
                throw new ArgumentException("The IC-R3 receives 0.495 - 2450.095 MHz.");
            bool flag = ChooseFlag(hz, m[o + 9] & 0x0F);
            string d = hz.ToString("0000000000");
            if (d[0] > '3') throw new ArgumentException("Frequency out of range.");
            int top = (d[0] - '0') | (flag ? 4 : 0) | ((m[o] >> 4) & 8); // keep unknown bit 3
            m[o] = (byte)((top << 4) | (d[1] - '0'));
            for (int i = 1; i < 5; i++) m[o + i] = (byte)(((d[i * 2] - '0') << 4) | (d[i * 2 + 1] - '0'));
        }

        public static string FormatMHz(long hz)
        {
            if (hz < 0) return "?";
            string s = (hz / 1e6).ToString("0.000000", CultureInfo.InvariantCulture);
            while (s.EndsWith("0") && s.IndexOf('.') < s.Length - 4) s = s.Substring(0, s.Length - 1);
            return s;
        }

        public static long ParseMHz(string s)
        {
            decimal v;
            s = s.Trim().Replace(',', '.');
            if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new ArgumentException("Not a number: " + s);
            decimal hz = v * 1000000m;
            if (hz != Math.Round(hz)) throw new ArgumentException("Frequency has more than 6 decimal places.");
            return (long)hz;
        }

        // ---- offset ----
        public static long GetOffsetHz(byte[] m, int o)
        {
            long v = 0;
            for (int i = 10; i < 16; i++)
            {
                int d = Nib(m, o, i);
                if (d > 9) return -1;
                v = v * 10 + d;
            }
            return v * 100;
        }

        public static void SetOffsetHz(byte[] m, int o, long hz)
        {
            if (hz < 0 || hz > 99999900 || hz % 100 != 0)
                throw new ArgumentException("Offset must be 0-99.9999 MHz in 100 Hz steps.");
            string d = (hz / 100).ToString("000000");
            for (int i = 0; i < 3; i++) m[o + 5 + i] = (byte)(((d[i * 2] - '0') << 4) | (d[i * 2 + 1] - '0'));
        }

        // ---- mode / tone / step ----
        public static int GetMode(byte[] m, int o) { return m[o + 8] >> 6; }
        public static void SetMode(byte[] m, int o, int mode) { m[o + 8] = (byte)((m[o + 8] & 0x3F) | (mode << 6)); }

        public static int GetTone(byte[] m, int o) { return m[o + 8] & 0x3F; }
        public static void SetTone(byte[] m, int o, int idx) { m[o + 8] = (byte)((m[o + 8] & 0xC0) | idx); }

        public static int GetStep(byte[] m, int o) { return m[o + 9] & 0x0F; }
        public static void SetStep(byte[] m, int o, int idx) { m[o + 9] = (byte)((m[o + 9] & 0xF0) | idx); }

        // ---- name ----
        public static string GetName(byte[] m, int o)
        {
            bool allFF = true;
            var sb = new StringBuilder();
            for (int i = 10; i < 16; i++)
            {
                byte b = m[o + i];
                if (b != 0xFF) allFF = false;
                sb.Append(b >= 32 && b < 127 ? (char)b : ' ');
            }
            return allFF ? "" : sb.ToString().TrimEnd();
        }

        public static void SetName(byte[] m, int o, string name)
        {
            name = (name ?? "").TrimEnd();
            if (name.Length > 6) throw new ArgumentException("Names are at most 6 characters.");
            foreach (char c in name)
                if (NameChars.IndexOf(c) < 0) throw new ArgumentException("The radio can't display '" + c + "'.");
            for (int i = 0; i < 6; i++)
                m[o + 10 + i] = name.Length == 0 ? (byte)0xFF : (byte)(i < name.Length ? name[i] : ' ');
        }

        // ---- labels for list boxes (include raw values so nothing is lost) ----
        public static string ModeLabel(int v) { return v < Modes.Length ? Modes[v] : "raw " + v; }
        public static string StepLabel(int v) { return v < Steps.Length ? Steps[v] : "raw " + v; }
        public static string ToneLabel(int v) { return v < Tones.Length ? Tones[v].ToString("0.0", CultureInfo.InvariantCulture) : "raw " + v; }

        public static string Comment(byte[] m)
        {
            if (m.Length < CommentAddr + CommentLen) return "";
            return Encoding.ASCII.GetString(m, CommentAddr, CommentLen).TrimEnd();
        }

        public static void SetComment(byte[] m, string s)
        {
            if (m.Length < CommentAddr + CommentLen) return;
            s = (s ?? "");
            if (s.Length > CommentLen) s = s.Substring(0, CommentLen);
            for (int i = 0; i < CommentLen; i++)
            {
                char c = i < s.Length ? s[i] : ' ';
                m[CommentAddr + i] = (byte)(c >= 32 && c < 127 ? c : '?');
            }
        }
    }
}
