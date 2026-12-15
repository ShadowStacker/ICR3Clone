using System;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("IC-R3 Clone")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

namespace ICR3Clone
{
    class SerialIPort : IPort, IDisposable
    {
        readonly SerialPort sp;
        public SerialIPort(string name, int baud)
        {
            sp = new SerialPort(name, baud, Parity.None, 8, StopBits.One);
            sp.ReadTimeout = 300;
            sp.WriteTimeout = 5000;
            sp.Open();
        }
        public int Read(byte[] buf, int off, int count)
        {
            try { return sp.Read(buf, off, count); }
            catch (TimeoutException) { return 0; }
        }
        public void Write(byte[] data) { sp.Write(data, 0, data.Length); }
        public void DiscardInput() { sp.DiscardInBuffer(); }
        public void SetBreak(bool on) { sp.BreakState = on; }   // holds TXD low while on
        public void Dispose() { sp.BreakState = false; sp.Close(); }
    }

    public class MainForm : Form
    {
        ComboBox portBox, baudBox;
        TextBox logBox, hexBox, commentBox;
        DataGridView grid;
        TabControl tabs;
        TabPage hexTab;
        Label status;
        CloneImage img;
        bool loadingGrid, hexStale, modified;
        volatile bool busy, cancel;

        const int ColCh = 0, ColFreq = 1, ColMode = 2, ColStep = 3, ColOffset = 4, ColTone = 5, ColName = 6, ColRaw = 7;

        public MainForm()
        {
            Text = "IC-R3 Clone";
            Width = 1060; Height = 700;
            Font = new Font("Segoe UI", 9f);

            // ---- menu ----
            var menu = new MenuStrip();
            var file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add("&Open (.r3img / .tr3 / .bin)...", null, (s, e) => DoOpen());
            file.DropDownItems.Add("&Save as .r3img...", null, (s, e) => DoSave());
            file.DropDownItems.Add("&Export raw image (.tr3 / .bin)...", null, (s, e) => DoExport());
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("&Compare with file...", null, (s, e) => DoCompare());
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("E&xit", null, (s, e) => Close());
            var radio = new ToolStripMenuItem("&Radio");
            radio.DropDownItems.Add("&Read from radio (press [SQL] on radio)", null, (s, e) => DoRead(false));
            radio.DropDownItems.Add("Read - &PC requests it (experimental)", null, (s, e) => DoRead(true));
            radio.DropDownItems.Add("&Write to radio", null, (s, e) => DoWrite());
            radio.DropDownItems.Add(new ToolStripSeparator());
            radio.DropDownItems.Add("&Test cable && identify radio", null, (s, e) => DoTest());
            radio.DropDownItems.Add("&Hold data line LOW for 20 s (meter test)", null, (s, e) => DoHoldLow());
            radio.DropDownItems.Add("&Cancel", null, (s, e) => DoCancel());
            menu.Items.Add(file); menu.Items.Add(radio);
            MainMenuStrip = menu;

            // ---- port row + main buttons ----
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(4) };
            top.Controls.Add(new Label { Text = "Port:", AutoSize = true, Margin = new Padding(3, 8, 0, 0) });
            portBox = new ComboBox { Width = 90 };
            top.Controls.Add(portBox);
            top.Controls.Add(Btn("Refresh", (s, e) => RefreshPorts()));
            top.Controls.Add(new Label { Text = "Baud:", AutoSize = true, Margin = new Padding(12, 8, 0, 0) });
            baudBox = new ComboBox { Width = 70, DropDownStyle = ComboBoxStyle.DropDownList };
            baudBox.Items.AddRange(new object[] { "9600", "4800", "19200", "38400" });
            baudBox.SelectedIndex = 0;
            top.Controls.Add(baudBox);
            top.Controls.Add(new Label { Width = 16 });
            top.Controls.Add(Btn("Read", (s, e) => DoRead(false)));
            top.Controls.Add(Btn("Write", (s, e) => DoWrite()));
            top.Controls.Add(Btn("Test", (s, e) => DoTest()));
            top.Controls.Add(Btn("Cancel", (s, e) => DoCancel()));
            top.Controls.Add(new Label { Width = 16 });
            top.Controls.Add(Btn("Open", (s, e) => DoOpen()));
            top.Controls.Add(Btn("Save", (s, e) => DoSave()));

            // ---- tabs ----
            tabs = new TabControl { Dock = DockStyle.Fill };
            logBox = MonoBox(); hexBox = MonoBox();
            var tLog = new TabPage("Log"); tLog.Controls.Add(logBox);
            var tCh = new TabPage("Channels");
            BuildChannelTab(tCh);
            hexTab = new TabPage("Memory (hex)"); hexTab.Controls.Add(hexBox);
            tabs.TabPages.Add(tLog); tabs.TabPages.Add(tCh); tabs.TabPages.Add(hexTab);
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedTab == hexTab && hexStale) RefreshHex(); };

            status = new Label { Dock = DockStyle.Bottom, Height = 22, BorderStyle = BorderStyle.Fixed3D,
                                 Text = "No image loaded.", TextAlign = ContentAlignment.MiddleLeft };

            Controls.Add(tabs); Controls.Add(top); Controls.Add(menu); Controls.Add(status);

            FormClosing += (s, e) =>
            {
                if (modified && MessageBox.Show(this, "You have unsaved changes. Quit anyway?", "IC-R3 Clone",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
            };

            RefreshPorts();
            Log("1) Cable in the radio's [SP] jack: sleeve = GND, ring = data (RXD direct, TXD via 1 kohm resistor).");
            Log("2) Radio off. Hold [MODE] + [UP] and press [POWER] for 2 s -> 'CLonE'.");
            Log("3) READ: click Read, then press [SQL] on the radio.");
            Log("   WRITE: click Write (radio just sits in CLonE mode).");
            Log("   TEST: Radio > Test cable & identify radio (radio in CLonE mode).");
            Log("Always read and save a backup before writing anything!");
            Log("");
        }

        // ================= channel editor =================

        void BuildChannelTab(TabPage page)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(4) };
            bar.Controls.Add(new Label { Text = "Comment:", AutoSize = true, Margin = new Padding(3, 7, 0, 0) });
            commentBox = new TextBox { Width = 150, MaxLength = 16 };
            commentBox.Leave += (s, e) =>
            {
                if (img == null) return;
                if (commentBox.Text != R3Mem.Comment(img.Mem)) { R3Mem.SetComment(img.Mem, commentBox.Text); Changed(); }
            };
            bar.Controls.Add(commentBox);
            bar.Controls.Add(new Label
            {
                AutoSize = true, Margin = new Padding(16, 7, 0, 0), ForeColor = Color.DimGray,
                Text = "Type a frequency to create a channel; clear it to delete. Duplex direction, tone squelch and skip are not decoded yet (kept as-is)."
            });

            grid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect, EditMode = DataGridViewEditMode.EditOnEnter
            };
            grid.Columns.Add(TextCol("Ch", 50, true));
            grid.Columns.Add(TextCol("Frequency (MHz)", 120, false));
            grid.Columns.Add(ComboCol("Mode", 70, Items(R3Mem.Modes.Length, 4, R3Mem.ModeLabel)));
            grid.Columns.Add(ComboCol("Step (kHz)", 80, Items(R3Mem.Steps.Length, 16, R3Mem.StepLabel)));
            grid.Columns.Add(TextCol("Offset (MHz)", 90, false));
            grid.Columns.Add(ComboCol("Tone Hz (unverified)", 120, Items(R3Mem.Tones.Length, 64, R3Mem.ToneLabel)));
            var nameCol = TextCol("Name", 80, false);
            nameCol.MaxInputLength = 6;
            grid.Columns.Add(nameCol);
            var raw = TextCol("Raw bytes", 370, true);
            raw.DefaultCellStyle.Font = new Font("Consolas", 8.5f);
            raw.DefaultCellStyle.ForeColor = Color.DimGray;
            grid.Columns.Add(raw);
            grid.Columns[ColCh].DefaultCellStyle.BackColor = SystemColors.Control;

            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.CurrentCell is DataGridViewComboBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += OnCellChanged;
            grid.DataError += (s, e) => { e.ThrowException = false; };

            page.Controls.Add(grid);
            page.Controls.Add(bar);
        }

        static string[] Items(int known, int total, Func<int, string> label)
        {
            var a = new string[total + 1];
            a[0] = "";
            for (int i = 0; i < total; i++) a[i + 1] = label(i);
            return a;
        }

        static DataGridViewTextBoxColumn TextCol(string name, int width, bool ro)
        {
            return new DataGridViewTextBoxColumn { HeaderText = name, Width = width, ReadOnly = ro,
                SortMode = DataGridViewColumnSortMode.NotSortable };
        }

        static DataGridViewComboBoxColumn ComboCol(string name, int width, string[] items)
        {
            var c = new DataGridViewComboBoxColumn { HeaderText = name, Width = width, FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox };
            c.Items.AddRange(items);
            return c;
        }

        void FillGrid()
        {
            loadingGrid = true;
            grid.Rows.Clear();
            if (img != null && img.Mem.Length >= R3Mem.EdgeBase + R3Mem.Edges * 16)
            {
                grid.Rows.Add(R3Mem.Rows);
                for (int r = 0; r < R3Mem.Rows; r++) FillRow(r);
                commentBox.Text = R3Mem.Comment(img.Mem);
            }
            else commentBox.Text = "";
            loadingGrid = false;
        }

        void FillRow(int r)
        {
            bool was = loadingGrid;
            loadingGrid = true;
            var m = img.Mem; int o = R3Mem.Offset(r);
            var row = grid.Rows[r];
            row.Cells[ColCh].Value = R3Mem.Label(r);
            row.Cells[ColRaw].Value = BitConverter.ToString(m, o, 16).Replace("-", " ");
            if (R3Mem.IsEmpty(m, o))
            {
                for (int c = ColFreq; c <= ColName; c++) row.Cells[c].Value = "";
                row.DefaultCellStyle.ForeColor = Color.Gray;
            }
            else
            {
                row.Cells[ColFreq].Value = R3Mem.FormatMHz(R3Mem.GetFreqHz(m, o));
                row.Cells[ColMode].Value = R3Mem.ModeLabel(R3Mem.GetMode(m, o));
                row.Cells[ColStep].Value = R3Mem.StepLabel(R3Mem.GetStep(m, o));
                long off = R3Mem.GetOffsetHz(m, o);
                row.Cells[ColOffset].Value = off < 0 ? "?" : (off / 1e6).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
                row.Cells[ColTone].Value = R3Mem.ToneLabel(R3Mem.GetTone(m, o));
                row.Cells[ColName].Value = R3Mem.GetName(m, o);
                row.DefaultCellStyle.ForeColor = Color.Black;
            }
            if (r >= R3Mem.Channels) row.DefaultCellStyle.BackColor = Color.FromArgb(245, 245, 255);
            loadingGrid = was;
        }

        static int IndexOfLabel(string text, int count, Func<int, string> label)
        {
            for (int i = 0; i < count; i++) if (label(i) == text) return i;
            throw new ArgumentException("Unknown value " + text);
        }

        void OnCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (loadingGrid || img == null || e.RowIndex < 0) return;
            int r = e.RowIndex, c = e.ColumnIndex;
            var m = img.Mem; int o = R3Mem.Offset(r);
            string text = Convert.ToString(grid.Rows[r].Cells[c].Value) ?? "";
            var backup = new byte[16]; Array.Copy(m, o, backup, 0, 16);
            try
            {
                if (c == ColFreq)
                {
                    if (text.Trim() == "")
                    {
                        if (!R3Mem.IsEmpty(m, o)) R3Mem.Clear(m, o);
                    }
                    else
                    {
                        long hz = R3Mem.ParseMHz(text);
                        if (R3Mem.IsEmpty(m, o)) R3Mem.Init(m, o);
                        R3Mem.SetFreqHz(m, o, hz);
                        if (R3Mem.InUsGap(hz))
                            BeginInvoke(new Action(() => MessageBox.Show(this, R3Mem.Label(r) + ": " + R3Mem.FormatMHz(hz) +
                                " MHz is inside 816 - 902 MHz, which the U.S. version of the IC-R3 cannot receive.\n\n" +
                                "Writing this channel to a U.S. radio makes it reset its whole memory (\"CLEAR\" at power-on). " +
                                "Only keep it if your radio is a non-U.S. version.", "IC-R3 Clone",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)));
                    }
                }
                else if (R3Mem.IsEmpty(m, o))
                {
                    if (text != "") throw new ArgumentException("Enter a frequency first to create the channel.");
                }
                else if (c == ColMode) R3Mem.SetMode(m, o, IndexOfLabel(text, 4, R3Mem.ModeLabel));
                else if (c == ColStep)
                {
                    R3Mem.SetStep(m, o, IndexOfLabel(text, 16, R3Mem.StepLabel));
                    R3Mem.SetFreqHz(m, o, R3Mem.GetFreqHz(m, o)); // re-evaluate 6.25 kHz flag
                }
                else if (c == ColOffset) R3Mem.SetOffsetHz(m, o, R3Mem.ParseMHz(text == "" ? "0" : text));
                else if (c == ColTone) R3Mem.SetTone(m, o, IndexOfLabel(text, 64, R3Mem.ToneLabel));
                else if (c == ColName) R3Mem.SetName(m, o, text);
            }
            catch (Exception ex)
            {
                Array.Copy(backup, 0, m, o, 16);
                BeginInvoke(new Action(() => MessageBox.Show(this, R3Mem.Label(r) + ": " + ex.Message, "IC-R3 Clone",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning)));
            }
            BeginInvoke(new Action(() => FillRow(r)));
            bool changed = false;
            for (int i = 0; i < 16; i++) if (backup[i] != m[o + i]) changed = true;
            if (changed) Changed();
        }

        void Changed()
        {
            modified = true; hexStale = true;
            UpdateStatus();
        }

        // ================= general helpers =================

        Button Btn(string text, EventHandler h)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += h;
            return b;
        }

        TextBox MonoBox()
        {
            return new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                                 WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f),
                                 BackColor = Color.White };
        }

        void Log(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), s); return; }
            logBox.AppendText(s + "\r\n");
        }

        void RefreshPorts()
        {
            portBox.Items.Clear();
            var names = SerialPort.GetPortNames();
            Array.Sort(names);
            portBox.Items.AddRange(names);
            if (names.Length > 0 && string.IsNullOrEmpty(portBox.Text)) portBox.SelectedIndex = 0;
        }

        void SetImage(CloneImage i, bool fromDisk)
        {
            if (InvokeRequired) { BeginInvoke(new Action<CloneImage, bool>(SetImage), i, fromDisk); return; }
            img = i;
            modified = !fromDisk;
            FillGrid();
            RefreshHex();
            UpdateStatus();
        }

        void RefreshHex()
        {
            if (img == null) return;
            hexBox.Text = CloneImage.HexDump(img.Mem);
            hexStale = false;
        }

        void UpdateStatus()
        {
            if (img == null) { status.Text = "No image loaded."; return; }
            int used = 0;
            for (int r = 0; r < R3Mem.Channels; r++)
                if (img.Mem.Length > R3Mem.Offset(r) && !R3Mem.IsEmpty(img.Mem, R3Mem.Offset(r))) used++;
            status.Text = string.Format("Image: {0} bytes, {1} of 400 channels used{2}",
                img.Mem.Length, used, modified ? "  -  unsaved changes" : "");
        }

        void CommitEdits()
        {
            if (grid.IsCurrentCellInEditMode) grid.EndEdit();
            if (img != null && commentBox.Text != R3Mem.Comment(img.Mem)) { R3Mem.SetComment(img.Mem, commentBox.Text); Changed(); }
        }

        SerialIPort OpenPort()
        {
            var name = portBox.Text.Trim();
            if (name == "") throw new Exception("Choose a COM port first.");
            return new SerialIPort(name, int.Parse(baudBox.Text));
        }

        void RunBg(Action job)
        {
            if (busy) { MessageBox.Show("Busy - wait or press Cancel."); return; }
            busy = true; cancel = false;
            tabs.SelectedIndex = 0;
            var th = new Thread(() =>
            {
                try { job(); }
                catch (Exception ex)
                {
                    Log("ERROR: " + ex.Message);
                    BeginInvoke(new Action(() => MessageBox.Show(this, ex.Message, "IC-R3 Clone",
                        MessageBoxButtons.OK, MessageBoxIcon.Error)));
                }
                finally { busy = false; }
            });
            th.IsBackground = true;
            th.Start();
        }

        // ================= actions =================

        void DoCancel() { cancel = true; Log("Cancelling..."); }

        void DoRead(bool pcRequest)
        {
            if (modified && MessageBox.Show(this, "Reading replaces the image you are editing (unsaved changes). Continue?",
                "IC-R3 Clone", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            RunBg(() =>
            {
                CloneImage i;
                using (var port = OpenPort())
                {
                    var frames = pcRequest
                        ? Clone.Capture(port, Log, () => cancel, 3.0, 6.0, Clone.ReadRequest())
                        : Clone.Capture(port, Log, () => cancel);
                    i = CloneImage.FromFrames(frames, Log);
                }
                SetImage(i, false);
                Log("Read complete. Use Save to keep a backup.");
            });
        }

        void DoWrite()
        {
            CommitEdits();
            if (img == null) { MessageBox.Show("Read or open an image first."); return; }
            var gap = R3Mem.UsGapRows(img.Mem);
            if (gap.Count > 0)
            {
                var names = string.Join(", ", gap.ConvertAll(R3Mem.Label).ToArray());
                if (MessageBox.Show(this, "These channels are inside 816 - 902 MHz: " + names + "\n\n" +
                    "The U.S. version of the IC-R3 cannot receive those frequencies, and it resets its whole memory " +
                    "(\"CLEAR\" at power-on) if they are written to it.\n\nWrite anyway? Choose Yes only for a non-U.S. radio.",
                    "IC-R3 Clone", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            if (MessageBox.Show(this, "Write this image to the radio?\n\nThe radio must show 'CLonE'. " +
                "This overwrites all its memories and settings.", "IC-R3 Clone",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var i = img;
            RunBg(() =>
            {
                using (var port = OpenPort()) Clone.Upload(port, i, Log, () => cancel);
                Log("Write complete. Hold [POWER] 2 s to turn the radio off, then on again, and check your channels.");
                BeginInvoke(new Action(() => MessageBox.Show(this, "Write finished - see the log.", "IC-R3 Clone")));
            });
        }

        void DoTest()
        {
            RunBg(() =>
            {
                Log("--- Cable & radio test (radio should be in CLonE mode) ---");
                using (var port = OpenPort()) Clone.Identify(port, Log, () => cancel);
                Log("--- Test finished ---");
            });
        }

        void DoHoldLow()
        {
            RunBg(() =>
            {
                using (var port = OpenPort())
                {
                    Log("--- Meter test: measure DC volts between the plug's RING and SLEEVE ---");
                    Log("Now: TXD released (line idle). Note the voltage...");
                    for (int i = 5; i > 0 && !cancel; i--) { Log("  idle reading, " + i + " s left"); Thread.Sleep(1000); }
                    port.SetBreak(true);
                    Log("Now: TXD held LOW. The line should drop well below 0.5 V.");
                    for (int i = 20; i > 0 && !cancel; i--) { if (i % 5 == 0) Log("  holding low, " + i + " s left"); Thread.Sleep(1000); }
                    port.SetBreak(false);
                    Log("Released. Results:");
                    Log("  idle about 3 V and low below about 0.3 V -> good.");
                    Log("  low about 0.5 - 0.8 V -> the diode drop is too much for the radio: use a 1 kohm resistor or a Schottky diode.");
                    Log("  low hardly drops -> TXD / diode not connected to the ring, or the diode is reversed.");
                }
            });
        }

        const string Filter = "All IC-R3 images (*.r3img;*.tr3;*.bin)|*.r3img;*.tr3;*.bin|" +
                              "IC-R3 Clone image (*.r3img)|*.r3img|Raw image (*.tr3;*.bin)|*.tr3;*.bin|All files (*.*)|*.*";

        void DoOpen()
        {
            if (modified && MessageBox.Show(this, "Discard unsaved changes?", "IC-R3 Clone",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            using (var d = new OpenFileDialog { Filter = Filter })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { SetImage(CloneImage.LoadAny(d.FileName, Log), true); Log("Opened " + d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            }
        }

        void DoSave()
        {
            CommitEdits();
            if (img == null) return;
            using (var d = new SaveFileDialog { Filter = "IC-R3 Clone image (*.r3img)|*.r3img", DefaultExt = "r3img" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                img.Save(d.FileName); modified = false; UpdateStatus();
                Log("Saved " + d.FileName);
            }
        }

        void DoExport()
        {
            CommitEdits();
            if (img == null) return;
            using (var d = new SaveFileDialog { Filter = "Raw image (*.tr3)|*.tr3|Raw image (*.bin)|*.bin", DefaultExt = "tr3" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(d.FileName, img.Mem);
                if (img.Mem.Length != CloneImage.ImageSize)
                    Log("WARNING: image is " + img.Mem.Length + " bytes, not the usual " + CloneImage.ImageSize + ".");
                Log("Exported raw image to " + d.FileName);
            }
        }

        void DoCompare()
        {
            CommitEdits();
            if (img == null) return;
            using (var d = new OpenFileDialog { Filter = Filter })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                CloneImage other;
                try { other = CloneImage.LoadAny(d.FileName, Log); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message); return; }
                int n = Math.Max(other.Mem.Length, img.Mem.Length), count = 0;
                var sb = new System.Text.StringBuilder();
                for (int a = 0; a < n; a++)
                {
                    int x = a < other.Mem.Length ? other.Mem[a] : -1;
                    int y = a < img.Mem.Length ? img.Mem[a] : -1;
                    if (x == y) continue;
                    if (++count <= 500)
                    {
                        string where = a < R3Mem.EdgeBase ? " (ch " + R3Mem.Label(a / 16) + " byte " + (a % 16) + ")"
                                     : a < R3Mem.EdgeBase + 800 ? " (edge " + R3Mem.Label(400 + (a - R3Mem.EdgeBase) / 16) + ")" : "";
                        sb.AppendFormat("  {0:X4}: {1} -> {2}{3}\r\n", a,
                            x < 0 ? "--" : x.ToString("X2"), y < 0 ? "--" : y.ToString("X2"), where);
                    }
                }
                tabs.SelectedIndex = 0;
                Log(string.Format("Compare: {0} byte(s) differ (file -> current):", count));
                if (count > 0) Log(sb.ToString().TrimEnd());
                if (count > 500) Log(string.Format("  ... ({0} more)", count - 500));
            }
        }

        public void OpenPath(string path)
        {
            try { SetImage(CloneImage.LoadAny(path, Log), true); Log("Opened " + path); tabs.SelectedIndex = 1; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var f = new MainForm();
            if (args.Length > 0) f.Shown += (s, e) => f.OpenPath(args[0]); // drag a file onto the .exe
            Application.Run(f);
        }
    }
}
