// Self-contained tests for the protocol and memory codec.
// Uses synthetic images only; the channel records below are the byte
// patterns observed in real IC-R3 dumps while decoding the format.
//
// Build & run (Windows):  tests\run-tests.bat
// Build & run (Mono):     mcs -out:tests.exe src/R3Proto.cs src/R3Memory.cs tests/Tests.cs && mono tests.exe

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ICR3Clone;

class FakeRx : IPort
{
    readonly byte[] d; int pos; readonly Random r = new Random(1);
    public FakeRx(byte[] x) { d = x; }
    public int Read(byte[] b, int o, int c)
    {
        if (pos >= d.Length) return 0;
        int n = Math.Min(r.Next(1, c + 1), d.Length - pos);
        Array.Copy(d, pos, b, o, n); pos += n; return n;
    }
    public void Write(byte[] x) { }
    public void DiscardInput() { }
}

// One-wire radio simulator: echoes everything; answers E0 and E2; acks E5 with E6.
class FakeRadio : IPort
{
    public List<byte> Rx = new List<byte>();
    public bool AnswerId = true;
    public byte[] Mem;
    public int Read(byte[] b, int o, int c)
    {
        int n = Math.Min(c, Rx.Count); Rx.CopyTo(0, b, o, n); Rx.RemoveRange(0, n); return n;
    }
    public void DiscardInput() { Rx.Clear(); }
    public void Write(byte[] x)
    {
        Rx.AddRange(x);
        if (x.Length > 5 && x[4] == 0xE0 && x[2] == 0xEE && x[3] == 0xEF && AnswerId)
            Rx.AddRange(Clone.MakeFrame(0xEF, 0xEE, 0xE1, CloneImage.ModelId));
        if (x.Length > 5 && x[4] == 0xE2)
        {
            for (int a = 0; a < Mem.Length; a += 16)
            {
                var d = new byte[16]; Array.Copy(Mem, a, d, 0, 16);
                Rx.AddRange(Clone.MakeFrame(0xEE, 0xEE, 0xE4, CloneImage.EncodeData(a, d)));
            }
            Rx.AddRange(CloneImage.DefaultEnd);
        }
        if (x.Length > 5 && x[4] == 0xE5) Rx.AddRange(Clone.MakeFrame(0xEE, 0xEE, 0xE6, new byte[] { 0 }));
    }
}

static class Tests
{
    static int fails;
    static void Check(bool c, string m) { Console.WriteLine((c ? "  ok   " : "  FAIL ") + m); if (!c) fails++; }
    static byte[] H(string s) { return Hex.Parse(s.Replace(" ", "")); }
    static byte[] Rec(byte[] m, int o) { return m.Skip(o).Take(16).ToArray(); }

    // Synthetic 8064-byte image laid out like a real IC-R3 dump.
    static byte[] SampleImage()
    {
        var m = Enumerable.Repeat((byte)0xFF, CloneImage.ImageSize).ToArray();
        Action<int, string> put = (o, hex) => { var b = H(hex); Array.Copy(b, 0, m, o, b.Length); };
        put(0x0000, "44 65 91 25 00 05 00 00 08 03 FF FF FF FF FF FF"); // A00 465.9125 FM 12.5k
        put(0x0010, "01 54 89 00 00 00 60 00 48 04 FF FF FF FF FF FF"); // A01 154.89 WFM 15k
        for (int bank = 1; bank < 8; bank++)
        {
            put(bank * 0x320, "01 46 01 00 00 00 60 00 08 04 FF FF FF FF FF FF");      // x00 146.010
            put(bank * 0x320 + 16, "04 40 00 00 00 05 00 00 08 06 FF FF FF FF FF FF"); // x01 440.000
        }
        put(0x1900, "00 00 54 00 00 00 00 00 88 02 FF FF FF FF FF FF"); // edge 00A 0.54 AM
        put(0x1910, "24 50 00 00 00 20 00 00 08 06 FF FF FF FF FF FF"); // edge 00b 2450
        var tail = Encoding.ASCII.GetBytes("BOWLIE          IcomCloneFormat3");
        Array.Copy(tail, 0, m, 0x1F60, tail.Length);
        return m;
    }

    static int Main()
    {
        var raw = SampleImage();
        var img = CloneImage.FromRaw(raw);
        var m = img.Mem;

        Console.WriteLine("Decoding:");
        Check(R3Mem.GetFreqHz(m, 0) == 465912500 && R3Mem.Flag625(m, 0), "A00 = 465.9125 with 6.25 kHz flag");
        Check(R3Mem.GetOffsetHz(m, 0) == 5000000 && R3Mem.StepLabel(R3Mem.GetStep(m, 0)) == "12.5" && R3Mem.ModeLabel(R3Mem.GetMode(m, 0)) == "FM", "A00 offset 5 MHz, 12.5 kHz, FM");
        Check(R3Mem.ModeLabel(R3Mem.GetMode(m, 16)) == "WFM" && R3Mem.GetFreqHz(m, 16) == 154890000, "A01 154.89 WFM");
        Check(R3Mem.Label(400) == "00A" && R3Mem.GetFreqHz(m, R3Mem.Offset(401)) == 2450000000L, "scan edge 00b = 2450 MHz");
        Check(R3Mem.ModeLabel(R3Mem.GetMode(m, R3Mem.Offset(400))) == "AM", "scan edge 00A is AM");
        Check(R3Mem.Label(50) == "B00" && R3Mem.GetFreqHz(m, R3Mem.Offset(50)) == 146010000, "B00 = 146.010");
        Check(R3Mem.GetName(m, 0) == "", "FF name reads blank");
        Check(R3Mem.Comment(m) == "BOWLIE", "comment field");

        Console.WriteLine("Editing reproduces the radio's own bytes:");
        var e = (byte[])m.Clone();
        R3Mem.SetStep(e, 0, 0); R3Mem.SetFreqHz(e, 0, R3Mem.ParseMHz("146.52")); R3Mem.SetOffsetHz(e, 0, 600000);
        Check(Rec(e, 0).SequenceEqual(H("01 46 52 00 00 00 60 00 08 00 FF FF FF FF FF FF")), "A00 -> 146.520 / 5 kHz / 0.6 MHz matches radio");
        var n = new byte[16]; R3Mem.Init(n, 0); R3Mem.SetStep(n, 0, 8); R3Mem.SetMode(n, 0, 1);
        R3Mem.SetFreqHz(n, 0, 2400000000L); R3Mem.SetOffsetHz(n, 0, 5000000); R3Mem.SetName(n, 0, "2400"); R3Mem.SetStep(n, 0, 10);
        Check(n.SequenceEqual(H("24 00 00 00 00 05 00 00 48 0A 32 34 30 30 20 20")), "new 2400 MHz WFM channel named '2400' matches radio");
        var g = new byte[16]; R3Mem.Init(g, 0); R3Mem.SetStep(g, 0, 3);
        R3Mem.SetFreqHz(g, 0, 465912500); Check(R3Mem.Flag625(g, 0), "465.9125 sets 6.25 kHz flag");
        R3Mem.SetStep(g, 0, 6); R3Mem.SetFreqHz(g, 0, 440000000); Check(!R3Mem.Flag625(g, 0), "440.000 at 25 kHz: no flag");
        try { R3Mem.SetFreqHz(g, 0, 146521000); Check(false, "146.521 rejected"); } catch (ArgumentException) { Check(true, "146.521 rejected (not on 5 / 6.25 kHz grid)"); }
        try { R3Mem.SetName(g, 0, "TOOLONG"); Check(false, "7-char name rejected"); } catch (ArgumentException) { Check(true, "7-character name rejected"); }
        try { R3Mem.SetName(g, 0, "a@b"); Check(false, "'@' rejected"); } catch (ArgumentException) { Check(true, "'@' rejected"); }
        try { R3Mem.SetFreqHz(g, 0, 2500000000L); Check(false, "2500 MHz rejected"); } catch (ArgumentException) { Check(true, "frequency above 2450.095 MHz rejected"); }
        Check(R3Mem.InUsGap(821750000) && R3Mem.InUsGap(863750000) && !R3Mem.InUsGap(815750000) && !R3Mem.InUsGap(902000000), "U.S. 816-902 MHz gap detection");
        var gm = (byte[])m.Clone(); R3Mem.Init(gm, R3Mem.Offset(260)); R3Mem.SetFreqHz(gm, R3Mem.Offset(260), 851750000);
        Check(R3Mem.UsGapRows(gm).Count == 1 && R3Mem.UsGapRows(gm)[0] == 260 && R3Mem.UsGapRows(m).Count == 0, "image scan finds the gap channel");
        R3Mem.SetName(g, 0, ""); Check(Rec(g, 0).Skip(10).All(b => b == 0xFF), "empty name stored as FF");
        R3Mem.SetTone(g, 0, 12); R3Mem.SetMode(g, 0, 2); Check(R3Mem.GetTone(g, 0) == 12 && R3Mem.GetMode(g, 0) == 2, "mode and tone bits independent");
        Check(R3Mem.FormatMHz(437106250) == "437.10625" && R3Mem.FormatMHz(146520000) == "146.520", "frequency formatting");
        Check(R3Mem.ParseMHz("146,52") == 146520000, "comma decimal accepted");

        Console.WriteLine("Files:");
        var tmp = Path.Combine(Path.GetTempPath(), "icr3test");
        Directory.CreateDirectory(tmp);
        File.WriteAllBytes(Path.Combine(tmp, "a.tr3"), raw);
        Check(CloneImage.LoadAny(Path.Combine(tmp, "a.tr3"), s => { }).Mem.SequenceEqual(raw), ".tr3 import");
        img.Save(Path.Combine(tmp, "a.r3img"));
        var back = CloneImage.LoadAny(Path.Combine(tmp, "a.r3img"), s => { });
        Check(back.Mem.SequenceEqual(raw) && back.BuildFrames().SelectMany(x => x).SequenceEqual(img.BuildFrames().SelectMany(x => x)), ".r3img save/load round trip");
        Check(img.BuildFrames().Count == 506 && Hex.Of(img.BuildFrames()[0]) == "FEFEEEEEE323040001FD", "raw image builds 506 frames with the IC-R3 header");
        try { CloneImage.FromRaw(new byte[100]); Check(false, "wrong size rejected"); } catch (InvalidDataException) { Check(true, "wrong-size raw file rejected"); }

        Console.WriteLine("Serial (simulated radio):");
        var st = new List<byte>(); foreach (var f in img.BuildFrames()) st.AddRange(f);
        var cap = CloneImage.FromFrames(Clone.Capture(new FakeRx(st.ToArray()), s => { }, () => false, 0.3), s => { });
        Check(cap.Mem.SequenceEqual(raw) && cap.BuildFrames().SelectMany(x => x).SequenceEqual(st), "read ([SQL]) and replay are identical");
        var log = new List<string>(); var rad = new FakeRadio();
        var id = Clone.Identify(rad, log.Add, () => false);
        Check(id != null && id.SequenceEqual(CloneImage.ModelId) && log.Any(l => l.Contains("OK: cable echoes")), "test: echo OK and model ID received");
        rad = new FakeRadio { AnswerId = false }; log.Clear();
        Check(Clone.Identify(rad, log.Add, () => false) == null && log.Any(l => l.Contains("No answer")), "test: no-answer case reported");
        log.Clear(); Clone.Identify(new FakeRx(new byte[0]), log.Add, () => false);
        Check(log.Any(l => l.Contains("FAIL: nothing echoed")), "test: dead cable reported");
        rad = new FakeRadio { Mem = raw }; log.Clear();
        var got = CloneImage.FromFrames(Clone.Capture(rad, log.Add, () => false, 0.3, 2, Clone.ReadRequest()), log.Add);
        Check(got.Mem.SequenceEqual(raw) && Hex.Of(got.HeaderFrames[0]) == Hex.Of(CloneImage.DefaultHeader), "PC-requested read (echo filtered, default header)");
        rad = new FakeRadio(); log.Clear(); Clone.Upload(rad, img, log.Add, () => false, 0);
        Check(log.Any(l => l.Contains("write OK")), "write confirmation (E6) recognised");
        var bad = Clone.MakeFrame(0xEE, 0xEE, 0xE4, Encoding.ASCII.GetBytes("0000020102FF")); var msgs = new List<string>();
        CloneImage.FromFrames(new FrameParser().Feed(bad, bad.Length), msgs.Add);
        Check(msgs.Any(s => s.Contains("bad checksum")), "bad checksum warned");
        var junk = Clone.MakeFrame(0xEE, 0xEE, 0xE4, new byte[] { 1, 2, 3 });
        try { CloneImage.FromFrames(new FrameParser().Feed(junk, junk.Length), s => { }); Check(false, "garbage rejected"); }
        catch (InvalidDataException) { Check(true, "non-hex data frame rejected"); }

        Console.WriteLine(fails == 0 ? "ALL TESTS PASSED" : fails + " TEST(S) FAILED");
        return fails == 0 ? 0 : 1;
    }
}
