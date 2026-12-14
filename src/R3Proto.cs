// Icom clone protocol for the IC-R3 ("capture and replay").
//
// READ : radio in CLonE mode, user presses [SQL]; the radio transmits its
//        memory as a cloning master. We record every frame.
// WRITE: we act as the master: captured header frame(s), data frames rebuilt
//        from the memory image, captured end frame(s).
//
// Frame:  FE FE <to> <from> <cmd> <payload> FD
// E4 data payload = ASCII hex of: addr_hi addr_lo len data[len] checksum
// checksum makes the sum of those bytes == 0 (mod 256).

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace ICR3Clone
{
    public interface IPort
    {
        int Read(byte[] buf, int off, int count); // 0 on timeout
        void Write(byte[] data);
        void DiscardInput();
    }

    public class Frame
    {
        public byte[] Raw;
        public byte To { get { return Raw[2]; } }
        public byte From { get { return Raw[3]; } }
        public byte Cmd { get { return Raw[4]; } }
        public byte[] Payload
        {
            get { var p = new byte[Raw.Length - 6]; Array.Copy(Raw, 5, p, 0, p.Length); return p; }
        }
        public Frame(byte[] raw) { Raw = raw; }
        public override string ToString()
        {
            return string.Format("Frame(cmd={0:X2} to={1:X2} from={2:X2} len={3})",
                Cmd, To, From, Raw.Length - 6);
        }
    }

    public class FrameParser
    {
        readonly List<byte> buf = new List<byte>();
        public int Junk;

        public List<Frame> Feed(byte[] data, int count)
        {
            for (int i = 0; i < count; i++) buf.Add(data[i]);
            var frames = new List<Frame>();
            while (true)
            {
                int start = -1;
                for (int i = 0; i + 1 < buf.Count; i++)
                    if (buf[i] == 0xFE && buf[i + 1] == 0xFE) { start = i; break; }
                if (start < 0)
                {
                    int keep = (buf.Count > 0 && buf[buf.Count - 1] == 0xFE) ? 1 : 0;
                    Junk += buf.Count - keep;
                    buf.RemoveRange(0, buf.Count - keep);
                    break;
                }
                if (start > 0) { Junk += start; buf.RemoveRange(0, start); }
                int j = 2;
                while (j < buf.Count && buf[j] == 0xFE) j++;
                if (j > 2) buf.RemoveRange(0, j - 2);
                int end = buf.IndexOf(0xFD, 2);
                if (end < 0) break;
                var raw = buf.GetRange(0, end + 1).ToArray();
                buf.RemoveRange(0, end + 1);
                if (raw.Length >= 6) frames.Add(new Frame(raw)); else Junk += raw.Length;
            }
            return frames;
        }
    }

    public static class Hex
    {
        public static string Of(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (var x in b) sb.Append(x.ToString("X2"));
            return sb.ToString();
        }
        public static byte[] Parse(string s)
        {
            s = s.Trim();
            if (s.Length % 2 != 0) throw new FormatException("odd hex length");
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }
        public static bool IsHexChar(byte c)
        {
            return (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
        }
    }

    public class CloneImage
    {
        public byte[] Mem = new byte[0];
        public List<int[]> Blocks = new List<int[]>();     // {addr, len} in send order
        public List<byte[]> HeaderFrames = new List<byte[]>();
        public List<byte[]> EndFrames = new List<byte[]>();
        public byte DataTo, DataFrom;

        // Frames the IC-R3 itself sends when cloning (captured from a real radio).
        public static readonly byte[] DefaultHeader = Hex.Parse("FEFEEEEEE323040001FD");
        public static readonly byte[] DefaultEnd = Hex.Parse("FEFEEEEEE549636F6D20496E632EFD");
        public static readonly byte[] ModelId = { 0x23, 0x04, 0x00, 0x01 };
        public const int ImageSize = 8064;

        // Build an image from a raw memory dump (.tr3 / .bin), 16-byte blocks.
        public static CloneImage FromRaw(byte[] raw)
        {
            if (raw.Length != ImageSize)
                throw new InvalidDataException(string.Format(
                    "A raw IC-R3 image is {0} bytes; this file is {1} bytes.", ImageSize, raw.Length));
            var img = new CloneImage();
            img.Mem = (byte[])raw.Clone();
            img.DataTo = 0xEE; img.DataFrom = 0xEE;
            img.HeaderFrames.Add(DefaultHeader);
            img.EndFrames.Add(DefaultEnd);
            for (int a = 0; a < raw.Length; a += 16) img.Blocks.Add(new[] { a, 16 });
            return img;
        }

        public static bool HasIcomTrailer(byte[] mem)
        {
            var t = Encoding.ASCII.GetBytes("IcomCloneFormat3");
            if (mem.Length < t.Length) return false;
            for (int i = 0; i < t.Length; i++) if (mem[mem.Length - t.Length + i] != t[i]) return false;
            return true;
        }

        // Opens .r3img (text) or a raw .tr3/.bin dump, decided by content.
        public static CloneImage LoadAny(string path, Action<string> log)
        {
            var bytes = File.ReadAllBytes(path);
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(11, bytes.Length));
            if (head == "ICR3CLONE 1") return Load(path);
            var img = FromRaw(bytes);
            if (!HasIcomTrailer(img.Mem))
                log("WARNING: file does not end with 'IcomCloneFormat3' - it may not be an IC-R3 image.");
            return img;
        }

        public static void DecodeData(byte[] payload, out int addr, out byte[] data, out bool ok)
        {
            bool isHex = payload.Length >= 8 && payload.Length % 2 == 0;
            foreach (var c in payload) if (!Hex.IsHexChar(c)) { isHex = false; break; }
            if (!isHex)
            {
                int n = Math.Min(16, payload.Length);
                var first = new byte[n]; Array.Copy(payload, first, n);
                throw new InvalidDataException("Data frame is not in the expected ASCII-hex format " +
                    "(first bytes: " + BitConverter.ToString(first).Replace("-", " ") + "). " +
                    "Check the baud rate; if it is right, this radio uses an encoding " +
                    "this program does not support.");
            }
            var b = Hex.Parse(Encoding.ASCII.GetString(payload));
            addr = (b[0] << 8) | b[1];
            int len = b[2];
            if (b.Length != 4 + len)
                throw new InvalidDataException(string.Format("Data frame length mismatch at {0:X4}", addr));
            data = new byte[len];
            Array.Copy(b, 3, data, 0, len);
            int sum = 0; foreach (var x in b) sum += x;
            ok = (sum & 0xFF) == 0;
        }

        public static byte[] EncodeData(int addr, byte[] data)
        {
            var b = new byte[data.Length + 4];
            b[0] = (byte)(addr >> 8); b[1] = (byte)addr; b[2] = (byte)data.Length;
            Array.Copy(data, 0, b, 3, data.Length);
            int sum = 0; for (int i = 0; i < b.Length - 1; i++) sum += b[i];
            b[b.Length - 1] = (byte)(-sum & 0xFF);
            return Encoding.ASCII.GetBytes(Hex.Of(b));
        }

        public static CloneImage FromFrames(List<Frame> frames, Action<string> log)
        {
            var img = new CloneImage();
            var mem = new List<byte>();
            bool seenData = false; int bad = 0;
            foreach (var f in frames)
            {
                if (f.Cmd == 0xE4)
                {
                    int addr; byte[] data; bool ok;
                    DecodeData(f.Payload, out addr, out data, out ok);
                    if (!ok) bad++;
                    if (!seenData) { img.DataTo = f.To; img.DataFrom = f.From; }
                    seenData = true;
                    while (mem.Count < addr + data.Length) mem.Add(0xFF);
                    for (int i = 0; i < data.Length; i++) mem[addr + i] = data[i];
                    img.Blocks.Add(new[] { addr, data.Length });
                }
                else if (f.Cmd == 0xE3 && !seenData) img.HeaderFrames.Add(f.Raw);
                else if (f.Cmd == 0xE5 && seenData) img.EndFrames.Add(f.Raw);
                else log("  (ignored frame " + f + ")");
            }
            if (!seenData) throw new InvalidDataException("No memory data frames were received.");
            if (bad > 0) log(string.Format("WARNING: {0} data frame(s) had bad checksums.", bad));
            if (img.HeaderFrames.Count == 0) { img.HeaderFrames.Add(DefaultHeader); log("  (no clone header received - using the standard IC-R3 header)"); }
            if (img.EndFrames.Count == 0) { img.EndFrames.Add(DefaultEnd); log("  (no end frame received - using the standard IC-R3 end frame)"); }
            img.Mem = mem.ToArray();
            return img;
        }

        public List<byte[]> BuildFrames()
        {
            var outp = new List<byte[]>(HeaderFrames);
            foreach (var blk in Blocks)
            {
                var data = new byte[blk[1]];
                Array.Copy(Mem, blk[0], data, 0, blk[1]);
                var payload = EncodeData(blk[0], data);
                var fr = new byte[payload.Length + 6];
                fr[0] = 0xFE; fr[1] = 0xFE; fr[2] = DataTo; fr[3] = DataFrom; fr[4] = 0xE4;
                Array.Copy(payload, 0, fr, 5, payload.Length);
                fr[fr.Length - 1] = 0xFD;
                outp.Add(fr);
            }
            outp.AddRange(EndFrames);
            return outp;
        }

        // ---- file format (plain text) ----
        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ICR3CLONE 1");
            sb.AppendLine("TO " + DataTo.ToString("X2"));
            sb.AppendLine("FROM " + DataFrom.ToString("X2"));
            foreach (var h in HeaderFrames) sb.AppendLine("HEADER " + Hex.Of(h));
            foreach (var e in EndFrames) sb.AppendLine("END " + Hex.Of(e));
            foreach (var b in Blocks) sb.AppendLine(string.Format("BLOCK {0:X4} {1:X2}", b[0], b[1]));
            for (int i = 0; i < Mem.Length; i += 32)
            {
                int n = Math.Min(32, Mem.Length - i);
                var c = new byte[n]; Array.Copy(Mem, i, c, 0, n);
                sb.AppendLine(string.Format("MEM {0:X4} {1}", i, Hex.Of(c)));
            }
            File.WriteAllText(path, sb.ToString());
        }

        public static CloneImage Load(string path)
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length == 0 || lines[0].Trim() != "ICR3CLONE 1")
                throw new InvalidDataException("Not an IC-R3 Clone image file.");
            var img = new CloneImage();
            var mem = new List<byte>();
            foreach (var line in lines)
            {
                var p = line.Trim().Split(' ');
                switch (p[0])
                {
                    case "TO": img.DataTo = Convert.ToByte(p[1], 16); break;
                    case "FROM": img.DataFrom = Convert.ToByte(p[1], 16); break;
                    case "HEADER": img.HeaderFrames.Add(Hex.Parse(p[1])); break;
                    case "END": img.EndFrames.Add(Hex.Parse(p[1])); break;
                    case "BLOCK": img.Blocks.Add(new[] { Convert.ToInt32(p[1], 16), Convert.ToInt32(p[2], 16) }); break;
                    case "MEM":
                        int a = Convert.ToInt32(p[1], 16);
                        var d = Hex.Parse(p[2]);
                        while (mem.Count < a + d.Length) mem.Add(0xFF);
                        for (int i = 0; i < d.Length; i++) mem[a + i] = d[i];
                        break;
                }
            }
            img.Mem = mem.ToArray();
            foreach (var b in img.Blocks)
                if (b[0] + b[1] > img.Mem.Length) throw new InvalidDataException("Image file is incomplete.");
            return img;
        }

        public static string HexDump(byte[] mem)
        {
            var sb = new StringBuilder();
            for (int off = 0; off < mem.Length; off += 16)
            {
                sb.AppendFormat("{0:X4}  ", off);
                var asc = new StringBuilder();
                for (int i = 0; i < 16; i++)
                {
                    if (off + i < mem.Length)
                    {
                        byte x = mem[off + i];
                        sb.AppendFormat("{0:X2} ", x);
                        asc.Append(x >= 32 && x < 127 ? (char)x : '.');
                    }
                    else sb.Append("   ");
                }
                sb.Append(' ').Append(asc).Append("\r\n");
            }
            return sb.ToString();
        }
    }

    public static class Clone
    {
        public static List<Frame> Capture(IPort port, Action<string> log, Func<bool> cancel,
            double idleTimeout = 3.0, double startTimeout = 120.0, byte[] request = null)
        {
            var parser = new FrameParser();
            var frames = new List<Frame>();
            var buf = new byte[512];
            int dataCount = 0;
            if (request != null)
            {
                port.DiscardInput();
                port.Write(request);
                log("Sent read request " + Hex.Of(request) + " - waiting for the radio...");
            }
            else log("Waiting for radio... (press [SQL] on the radio now)");
            DateTime t0 = DateTime.Now; DateTime? tLast = null;
            while (!cancel())
            {
                int n = port.Read(buf, 0, buf.Length);
                var now = DateTime.Now;
                if (n > 0)
                {
                    foreach (var f in parser.Feed(buf, n))
                    {
                        if (request != null && SameBytes(f.Raw, request)) continue; // our own echo
                        frames.Add(f);
                        tLast = now;
                        if (f.Cmd == 0xE4)
                        {
                            dataCount++;
                            if (dataCount % 20 == 0) log("  received " + dataCount + " data blocks...");
                        }
                        else log("  " + f);
                        if (f.Cmd == 0xE5) tLast = now.AddSeconds(-idleTimeout + 0.5);
                    }
                }
                if (tLast == null)
                {
                    if ((now - t0).TotalSeconds > startTimeout)
                        throw new TimeoutException("Nothing received from the radio.");
                }
                else if ((now - tLast.Value).TotalSeconds > idleTimeout) break;
            }
            if (cancel()) throw new OperationCanceledException("Cancelled.");
            if (parser.Junk > 0)
                log(string.Format("Note: {0} unframed bytes ignored (a lot = wrong baud rate or wiring).", parser.Junk));
            log(string.Format("Received {0} frames ({1} data blocks).", frames.Count, dataCount));
            return frames;
        }

        public static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static byte[] MakeFrame(byte to, byte from, byte cmd, byte[] payload)
        {
            var f = new byte[payload.Length + 6];
            f[0] = 0xFE; f[1] = 0xFE; f[2] = to; f[3] = from; f[4] = cmd;
            Array.Copy(payload, 0, f, 5, payload.Length);
            f[f.Length - 1] = 0xFD;
            return f;
        }

        // Icom clone "send memory to PC" request (E2 + model id).
        public static byte[] ReadRequest()
        {
            return MakeFrame(0xEE, 0xEF, 0xE2, CloneImage.ModelId);
        }

        // Read whatever frames arrive within timeoutMs.
        static List<Frame> Collect(IPort port, int timeoutMs)
        {
            var parser = new FrameParser();
            var outp = new List<Frame>();
            var buf = new byte[256];
            var until = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < until)
            {
                int n = port.Read(buf, 0, buf.Length);
                if (n > 0) outp.AddRange(parser.Feed(buf, n));
            }
            return outp;
        }

        // Cable echo test + Icom "model ID" request. Returns the model id or null.
        public static byte[] Identify(IPort port, Action<string> log, Func<bool> cancel)
        {
            log("Test 1: cable echo (TX -> diode -> data line -> RX)");
            var pat = new byte[] { 0x55, 0xAA, 0x00, 0xFF, 0x12, 0x34, 0x80, 0x7F };
            port.DiscardInput();
            port.Write(pat);
            var back = new byte[pat.Length];
            int got = ReadExactly(port, back, 1000);
            if (got == 0)
                log("  FAIL: nothing echoed. RXD isn't connected to the data line (ring), TXD/diode isn't connected, or the line is held low.");
            else if (got < pat.Length || !SameBytes(back, pat))
                log("  PROBLEM: echo garbled (" + Hex.Of(back) + "). TX may not pull the line low enough - try a Schottky diode or 1 kohm resistor.");
            else
                log("  OK: cable echoes correctly, so the adapter can both send and hear the data line.");

            log("Test 2: ask the radio for its model ID (Icom clone command E0)");
            var reqs = new[] {
                MakeFrame(0xEE, 0xEF, 0xE0, new byte[] { 0, 0, 0, 0 }),
                MakeFrame(0xEF, 0xEE, 0xE0, new byte[] { 0, 0, 0, 0 }),
                MakeFrame(0xEE, 0xEE, 0xE0, new byte[] { 0, 0, 0, 0 }) };
            foreach (var req in reqs)
            {
                if (cancel()) throw new OperationCanceledException("Cancelled.");
                port.DiscardInput();
                port.Write(req);
                log("  sent " + Hex.Of(req));
                foreach (var f in Collect(port, 1500))
                {
                    if (SameBytes(f.Raw, req)) continue; // echo
                    log("  received " + f + "  " + Hex.Of(f.Raw));
                    if (f.Cmd == 0xE1)
                    {
                        var model = f.Payload;
                        log("  Radio answered with model ID " + Hex.Of(model) +
                            (SameBytes(model, CloneImage.ModelId) ? " (IC-R3, matches its clone header)" : ""));
                        return model;
                    }
                }
            }
            log("  No answer to the ID request. The radio must be in CLonE mode (not pressing [SQL]).");
            log("  If it still doesn't answer, the IC-R3 probably doesn't support this command; Read/Write don't need it.");
            return null;
        }

        static int ReadExactly(IPort port, byte[] buf, int timeoutMs)
        {
            int got = 0;
            var until = DateTime.Now.AddMilliseconds(timeoutMs);
            while (got < buf.Length && DateTime.Now < until)
                got += port.Read(buf, got, buf.Length - got);
            return got;
        }

        static int ReadExactly(IPort port, int count, int timeoutMs)
        {
            var buf = new byte[count]; int got = 0;
            var until = DateTime.Now.AddMilliseconds(timeoutMs);
            while (got < count && DateTime.Now < until)
            {
                int n = port.Read(buf, got, count - got);
                got += n;
            }
            return got;
        }

        public static void Upload(IPort port, CloneImage img, Action<string> log, Func<bool> cancel,
            int frameGapMs = 20)
        {
            var frames = img.BuildFrames();
            port.DiscardInput();
            for (int i = 0; i < frames.Count; i++)
            {
                if (cancel()) throw new OperationCanceledException("Cancelled.");
                port.Write(frames[i]);
                // One-wire cable: we hear our own transmission. Consume the echo.
                int echo = ReadExactly(port, frames[i].Length, 1500);
                if (i == 0 && echo == 0) log("WARNING: no echo heard - check the cable's RX wiring.");
                if (frameGapMs > 0) Thread.Sleep(frameGapMs);
                if ((i + 1) % 20 == 0) log(string.Format("  sent {0}/{1} frames...", i + 1, frames.Count));
            }
            log(string.Format("Sent {0} frames. Waiting for the radio's confirmation...", frames.Count));
            bool confirmed = false;
            foreach (var f in Collect(port, frameGapMs > 0 ? 2000 : 50))
            {
                if (f.Cmd == 0xE6)
                {
                    confirmed = true;
                    var p = f.Payload;
                    if (p.Length > 0 && p[0] == 0x00) log("  Radio reports: write OK.");
                    else log("  Radio reports: write FAILED (code " + Hex.Of(p) + ").");
                }
                else log("  radio sent: " + f);
            }
            if (!confirmed)
                log("  No confirmation frame (this may be normal for the IC-R3) - check the radio.");
        }
    }
}
