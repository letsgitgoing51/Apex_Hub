// The tab bar, the Sensitivity tab (pointer-speed stages) and the Device tab
// (mouse details, polling-rate test and DPI test).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ApexHub
{
    public partial class MainForm
    {
        // ---------- tab bar ----------

        static readonly string[] TabNames = { "BUTTONS", "SPEED", "DEVICE", "STATS", "AUDIO" };   // mouse tabs, then audio
        const int TabButtons = 0, TabSpeed = 1, TabDevice = 2, TabStats = 3, TabAudio = 4;
        const int HitTab0 = 20, HitStage0 = 30, HitSlider0 = 35, HitPrecision = 38;
        const int HitPollReset = 40, HitChip0 = 41, HitPad = 45;
        int tab;

        // The audio tab sits apart from the four mouse tabs, after a divider.
        // Mouse tabs, then STATS (shared), then AUDIO; gaps leave room for the two dividers.
        static RectangleF TabRect(int i) { return new RectangleF(340 + i * 80 + (i >= TabStats ? 18 : 0) + (i >= TabAudio ? 18 : 0), 30, 76, 36); }

        void InitTabs()
        {
            osd = new Osd(scale);
            deviceTimer.Interval = 100;
            deviceTimer.Tick += OnDeviceTick;
            rawBuffer = Marshal.AllocHGlobal(128);
        }

        void SetTab(int t)
        {
            if (t == tab) return;
            tab = t;
            capturing = -1;
            if (picker != null) picker.Close();
            if (tab == TabSpeed) RefreshPointerState();
            if (tab == TabDevice) StartDeviceTab(); else StopDeviceTab();
            if (tab == TabAudio) StartAudioTab(); else StopAudioTab();
            Invalidate();
        }

        void DrawTabs(Graphics g)
        {
            // Logo-cyan dividers: mouse tabs | STATS (mouse and audio) | AUDIO
            foreach (int right in new[] { TabStats, TabAudio })
            {
                float x = (TabRect(right - 1).Right + TabRect(right).X) / 2;
                using (GraphicsPath line = new GraphicsPath())
                {
                    line.AddLine(x, 36, x, 60);
                    Theme.Glow(g, line, Theme.Cyan, 0.5f);
                    using (Pen pen = new Pen(Theme.Cyan, 1.5f)) g.DrawPath(pen, line);
                }
            }
            for (int i = 0; i < TabNames.Length; i++)
            {
                RectangleF r = TabRect(i);
                bool active = i == tab, hot = hover == HitTab0 + i;
                if (active || hot)
                    using (GraphicsPath p = Theme.Round(r, 8))
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, active ? 20 : 10)))
                        g.FillPath(b, p);
                DrawText(g, Theme.Spaced(TabNames[i]), Theme.Label, active ? Theme.Cyan : (hot ? Theme.Text : Theme.Dim),
                    new RectangleF(r.X, r.Y + 2.5f, r.Width, r.Height), StringAlignment.Center);
                if (!active) continue;
                RectangleF bar = new RectangleF(r.X + 14, r.Bottom - 3, r.Width - 28, 2.5f);
                using (GraphicsPath p = Theme.Round(bar, 1.2f))
                {
                    Theme.Glow(g, p, Theme.Cyan, 0.8f);
                    using (SolidBrush b = new SolidBrush(Theme.Cyan)) g.FillPath(b, p);
                }
            }
        }

        // ---------- drawing helpers ----------

        static void DrawText(Graphics g, string s, Font font, Color color, RectangleF r, StringAlignment align)
        {
            using (StringFormat f = Theme.Format(align))
            using (SolidBrush b = new SolidBrush(color))
                g.DrawString(s, font, b, r, f);
        }

        // Wrapped paragraph text.
        static void Para(Graphics g, string s, RectangleF r, Color color)
        {
            using (StringFormat f = new StringFormat())
            using (SolidBrush b = new SolidBrush(color))
            {
                f.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(s, Theme.Note, b, r, f);
            }
        }

        static void Panel(Graphics g, RectangleF r, string title)
        {
            using (GraphicsPath p = Theme.Round(r, 10))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(235, 16, 25, 42), Color.FromArgb(235, 10, 16, 28), 90f))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.A(Theme.Cyan, 70), 1.2f)) g.DrawPath(pen, p);
            }
            using (SolidBrush bar = new SolidBrush(Theme.Cyan))
                g.FillRectangle(bar, r.X + 1, r.Y + 14, 3, 18);
            DrawText(g, Theme.Spaced(title), Theme.Label, Theme.A(Theme.Cyan, 210), new RectangleF(r.X + 18, r.Y + 14, r.Width - 36, 18), StringAlignment.Near);
        }

        static void Chip(Graphics g, RectangleF r, string label, bool selected, bool hot)
        {
            using (GraphicsPath p = Theme.Round(r, r.Height / 2))
            {
                if (selected || hot)
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, selected ? 36 : 14))) g.FillPath(b, p);
                using (Pen pen = new Pen(selected ? Theme.Cyan : Theme.A(hot ? Theme.Cyan : Theme.Idle, hot ? 160 : 200), 1.1f))
                    g.DrawPath(pen, p);
            }
            DrawText(g, Theme.Spaced(label), Theme.Small, selected ? Theme.Cyan : (hot ? Theme.Text : Theme.Dim),
                new RectangleF(r.X, r.Y + 1.5f, r.Width, r.Height), StringAlignment.Center);
        }

        // ---------- Sensitivity tab ----------

        // The three speed stages, the active stage and precision belong to the current profile.
        int[] stages { get { return profile.Speeds; } }
        int activeStage { get { return profile.Stage; } set { profile.Stage = value; } }
        bool precisionOn { get { return profile.Precision; } set { profile.Precision = value; } }
        int sliderDrag = -1;
        Osd osd;

        static RectangleF StageCard(int i) { return new RectangleF(36 + i * 300, 160, 280, 196); }

        static RectangleF SliderTrack(int i)
        {
            RectangleF c = StageCard(i);
            return new RectangleF(c.X + 22, c.Y + 146, c.Width - 44, 6);
        }

        static RectangleF SliderHit(int i)
        {
            RectangleF t = SliderTrack(i);
            return new RectangleF(t.X - 12, t.Y - 16, t.Width + 24, 38);
        }

        static readonly RectangleF PrecisionRect = new RectangleF(36, 378, 330, 32);
        static readonly RectangleF DpiInfoRect = new RectangleF(488, 376, 436, 164);

        // Called once at start-up, after the settings file is read.
        void InitStages()
        {
            int current = PointerSettings.Speed;
            if (!profile.SpeedsSet)
            {
                stages[0] = PointerSettings.Clamp(current - 3);
                stages[1] = current;
                stages[2] = PointerSettings.Clamp(current + 4);
                activeStage = 1;
            }
            else stages[activeStage] = current;   // Windows' setting wins if it was changed elsewhere
            precisionOn = PointerSettings.Precision;
            profile.SpeedsSet = true;
        }

        void RefreshPointerState()
        {
            precisionOn = PointerSettings.Precision;
            int current = PointerSettings.Speed;
            if (stages[activeStage] != current)
            {
                stages[activeStage] = current;
                Save();
            }
        }

        void ActivateStage(int i)
        {
            activeStage = i;
            PointerSettings.SetSpeed(stages[i], true);
            Save();
            Invalidate();
        }

        // Bound to the "Next sensitivity stage" button action.
        void NextStage()
        {
            ActivateStage((activeStage + 1) % stages.Length);
            osd.Flash("SENSITIVITY  ·  STAGE " + (activeStage + 1),
                stages[activeStage] + " / 20   " + PointerSettings.Multiplier(stages[activeStage]));
        }

        void SetStageValue(int i, int value, bool final)
        {
            value = PointerSettings.Clamp(value);
            if (value != stages[i] || final)
            {
                stages[i] = value;
                if (i == activeStage) PointerSettings.SetSpeed(value, final);
                Invalidate();
            }
            if (final) Save();
        }

        int SliderValueAt(int i, float x)
        {
            RectangleF t = SliderTrack(i);
            return PointerSettings.Clamp(1 + (int)Math.Round((x - t.X) / t.Width * 19));
        }

        int HitSensitivity(PointF q)
        {
            for (int i = 0; i < stages.Length; i++) if (SliderHit(i).Contains(q)) return HitSlider0 + i;
            for (int i = 0; i < stages.Length; i++) if (StageCard(i).Contains(q)) return HitStage0 + i;
            if (PrecisionRect.Contains(q)) return HitPrecision;
            return -1;
        }

        void SensitivityDown(int hit, PointF q)
        {
            if (hit >= HitSlider0 && hit < HitSlider0 + stages.Length)
            {
                sliderDrag = hit - HitSlider0;
                SetStageValue(sliderDrag, SliderValueAt(sliderDrag, q.X), false);
            }
            else if (hit >= HitStage0 && hit < HitStage0 + stages.Length) ActivateStage(hit - HitStage0);
            else if (hit == HitPrecision)
            {
                precisionOn = !precisionOn;
                PointerSettings.Precision = precisionOn;
                Invalidate();
            }
        }

        void SensitivityDrag(PointF q)
        {
            SetStageValue(sliderDrag, SliderValueAt(sliderDrag, q.X), false);
        }

        void EndSliderDrag()
        {
            SetStageValue(sliderDrag, stages[sliderDrag], true);
            sliderDrag = -1;
        }

        void SensitivityWheel(int hit, int delta)
        {
            int i = hit >= HitSlider0 && hit < HitSlider0 + 3 ? hit - HitSlider0
                  : hit >= HitStage0 && hit < HitStage0 + 3 ? hit - HitStage0 : -1;
            if (i >= 0) SetStageValue(i, stages[i] + Math.Sign(delta), true);
        }

        void DrawSensitivityTab(Graphics g)
        {
            DrawText(g, Theme.Spaced("POINTER SENSITIVITY  ·  " + profile.Name.ToUpperInvariant() + " PROFILE"), Theme.Label, Theme.A(Theme.Cyan, 210), new RectangleF(36, 110, 600, 18), StringAlignment.Near);
            DrawText(g, Theme.Spaced("THREE SPEED STAGES, LIKE THE DPI BUTTON ON A GAMING MOUSE  ·  CLICK ONE TO USE IT"),
                Theme.Small, Theme.Dim, new RectangleF(36, 130, 880, 16), StringAlignment.Near);
            for (int i = 0; i < stages.Length; i++) DrawStage(g, i);

            DrawToggle(g, PrecisionRect, precisionOn, hover == HitPrecision, "ENHANCE POINTER PRECISION");
            Para(g, "Mouse acceleration: faster movements send the pointer further. Most gamers turn it off for consistent aim.",
                new RectangleF(36, 414, 420, 40), Theme.Dim);

            DrawText(g, Theme.Spaced("SWITCH STAGES WITH A BUTTON"), Theme.Label, Theme.A(Theme.Cyan, 210), new RectangleF(36, 470, 420, 18), StringAlignment.Near);
            List<string> bound = new List<string>();
            foreach (KeyValuePair<Button, ActionDef> p in engine.Map)
                if (p.Value.Kind == Kind.NextStage) bound.Add(PartNames[(int)p.Key]);
            if (bound.Count > 0)
                DrawText(g, Theme.Spaced("ASSIGNED TO  " + string.Join("  ·  ", bound.ToArray())), Theme.Small, Theme.Cyan,
                    new RectangleF(36, 492, 440, 16), StringAlignment.Near);
            else
                Para(g, "Not set up yet. On the Buttons tab, choose “Next sensitivity stage” for any button.",
                    new RectangleF(36, 490, 420, 40), Theme.Dim);

            Panel(g, DpiInfoRect, "ABOUT YOUR MOUSE'S DPI BUTTON");
            Para(g, "A DPI button changes speed inside the mouse itself, and Windows never sees it being pressed. "
                  + "That's why no app can read or change those stages without the maker's own software.\n\n"
                  + "Use these speed stages instead. To measure your mouse's real DPI at each stage, use the test on the Device tab.",
                new RectangleF(DpiInfoRect.X + 18, DpiInfoRect.Y + 42, DpiInfoRect.Width - 36, DpiInfoRect.Height - 52), Theme.Text);
        }

        void DrawStage(Graphics g, int i)
        {
            RectangleF r = StageCard(i);
            bool active = i == activeStage;
            bool hot = hover == HitStage0 + i || hover == HitSlider0 + i || sliderDrag == i;
            using (GraphicsPath p = Theme.Round(r, 10))
            {
                if (active) Theme.Glow(g, p, Theme.Cyan, 0.6f);
                using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(245, 17, 27, 46), Color.FromArgb(245, 10, 17, 30), 90f))
                    g.FillPath(b, p);
                if (active || hot)
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, active ? 16 : 8))) g.FillPath(b, p);
                using (Pen pen = new Pen(active ? Theme.Cyan : Theme.A(hot ? Theme.Cyan : Theme.Idle, hot ? 170 : 190), 1.2f))
                    g.DrawPath(pen, p);
            }

            DrawText(g, Theme.Spaced("STAGE " + (i + 1)), Theme.Label, active ? Theme.Cyan : Theme.Dim,
                new RectangleF(r.X + 22, r.Y + 16, 150, 18), StringAlignment.Near);
            if (active)
            {
                RectangleF badge = new RectangleF(r.Right - 92, r.Y + 13, 72, 22);
                using (GraphicsPath p = Theme.Round(badge, 11))
                {
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, 36))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Theme.Cyan, 1f)) g.DrawPath(pen, p);
                }
                DrawText(g, Theme.Spaced("ACTIVE"), Theme.Small, Theme.Cyan, new RectangleF(badge.X, badge.Y + 1.5f, badge.Width, badge.Height), StringAlignment.Center);
            }

            string value = stages[i].ToString();
            Color valueColor = active ? Theme.Text : Theme.A(Theme.Text, 170);
            using (SolidBrush b = new SolidBrush(valueColor))
                g.DrawString(value, Theme.Big, b, r.X + 18, r.Y + 40, StringFormat.GenericTypographic);
            float w = g.MeasureString(value, Theme.Big, PointF.Empty, StringFormat.GenericTypographic).Width;
            DrawText(g, "/ 20", Theme.Label, Theme.Dim, new RectangleF(r.X + 24 + w, r.Y + 70, 60, 18), StringAlignment.Near);

            string detail = PointerSettings.Multiplier(stages[i]) + (stages[i] == 10 ? "  ·  WINDOWS DEFAULT" : "  POINTER SPEED");
            DrawText(g, Theme.Spaced(detail), Theme.Small, Theme.Dim, new RectangleF(r.X + 22, r.Y + 106, r.Width - 44, 16), StringAlignment.Near);

            DrawSlider(g, SliderTrack(i), stages[i], active, hot);
            DrawText(g, Theme.Spaced("SLOWER"), Theme.Small, Theme.Idle, new RectangleF(r.X + 22, r.Y + 166, 100, 14), StringAlignment.Near);
            DrawText(g, Theme.Spaced("FASTER"), Theme.Small, Theme.Idle, new RectangleF(r.Right - 122, r.Y + 166, 100, 14), StringAlignment.Far);
        }

        static void DrawSlider(Graphics g, RectangleF t, int value, bool active, bool hot)
        {
            float knob = t.X + (value - 1) / 19f * t.Width, cy = t.Y + t.Height / 2;
            using (GraphicsPath p = Theme.Round(t, t.Height / 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 42, 62)))
                g.FillPath(b, p);
            RectangleF filled = new RectangleF(t.X, t.Y, Math.Max(t.Height, knob - t.X), t.Height);
            using (GraphicsPath p = Theme.Round(filled, t.Height / 2))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(t.X - 1, t.Y, t.Width + 2, t.Height),
                active ? Theme.Violet : Theme.Idle, active ? Theme.Cyan : Theme.Dim, 0f))
                g.FillPath(b, p);

            // a tick for every step, a taller one at the Windows default (10)
            for (int s = 1; s <= 20; s++)
            {
                float x = t.X + (s - 1) / 19f * t.Width;
                using (Pen tick = new Pen(s == 10 ? Theme.A(Theme.Cyan, 140) : Theme.A(Theme.Dim, 60), 1f))
                    g.DrawLine(tick, x, t.Bottom + 6, x, t.Bottom + (s == 10 ? 12 : 9));
            }

            using (GraphicsPath k = new GraphicsPath())
            {
                k.AddEllipse(knob - 9, cy - 9, 18, 18);
                if (active || hot) Theme.Glow(g, k, Theme.Cyan, hot ? 0.9f : 0.5f);
                using (SolidBrush b = new SolidBrush(Theme.Bg0)) g.FillPath(b, k);
                using (Pen pen = new Pen(active || hot ? Theme.Cyan : Theme.Dim, 2f)) g.DrawPath(pen, k);
            }
            using (SolidBrush dot = new SolidBrush(active || hot ? Theme.Cyan : Theme.Dim))
                g.FillEllipse(dot, knob - 3, cy - 3, 6, 6);
        }

        // ---------- Device tab ----------

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

        [DllImport("user32.dll")]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);

        static readonly int RawHeaderSize = IntPtr.Size == 8 ? 24 : 16;
        static readonly RectangleF SpecsRect = new RectangleF(36, 108, 424, 432);
        static readonly RectangleF PollRect = new RectangleF(480, 108, 444, 200);
        static readonly RectangleF DpiRect = new RectangleF(480, 324, 444, 216);
        static readonly RectangleF PollResetRect = new RectangleF(PollRect.Right - 88, PollRect.Y + 12, 70, 24);
        static readonly RectangleF PadRect = new RectangleF(DpiRect.X + 20, DpiRect.Y + 134, 222, 70);
        static readonly string[] Distances = { "10 CM", "4 IN", "BANK CARD", "A4 PAGE" };
        static readonly float[] ChipWidths = { 70, 62, 104, 86 };
        static readonly float[] DistanceInches = { 10 / 2.54f, 4f, 8.56f / 2.54f, 21 / 2.54f };   // a bank card is 8.56 cm long, A4 is 21 cm wide
        static readonly int[] StandardRates = { 125, 250, 500, 1000, 2000, 4000, 8000 };

        static RectangleF ChipRect(int i)
        {
            float x = DpiRect.X + 20;
            for (int j = 0; j < i; j++) x += ChipWidths[j] + 8;
            return new RectangleF(x, DpiRect.Y + 62, ChipWidths[i], 26);
        }

        readonly Dictionary<IntPtr, MouseDevice> deviceCache = new Dictionary<IntPtr, MouseDevice>();
        readonly System.Windows.Forms.Timer deviceTimer = new System.Windows.Forms.Timer();
        readonly Stopwatch pollClock = Stopwatch.StartNew();
        readonly Queue<long> pollTimes = new Queue<long>();
        readonly float[] pollHistory = new float[60];
        List<MouseDevice> mice = new List<MouseDevice>();
        IntPtr currentDevice, rawBuffer;
        bool rawRegistered, dpiDragging;
        float pollNow, pollPeak, dpiResult;
        long dpiX, dpiY;
        int dpiDistance = 2;   // bank card: something almost everyone has
        string dpiDetail;

        void StartDeviceTab()
        {
            mice = MouseDevices.List();
            foreach (MouseDevice m in mice) deviceCache[m.Handle] = m;
            SetRawInput(true);
            deviceTimer.Start();
        }

        void StopDeviceTab()
        {
            SetRawInput(false);
            deviceTimer.Stop();
            dpiDragging = false;
            pollTimes.Clear();
        }

        // Raw input gives the mouse's own movement counts, untouched by pointer speed or acceleration.
        void SetRawInput(bool on)
        {
            if (on == rawRegistered || !IsHandleCreated) return;
            RAWINPUTDEVICE d = new RAWINPUTDEVICE();
            d.UsagePage = 1;
            d.Usage = 2;   // generic desktop mouse
            d.Flags = on ? 0x100u : 0x1u;   // receive in the background / remove
            d.Target = on ? Handle : IntPtr.Zero;
            if (RegisterRawInputDevices(new[] { d }, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)))) rawRegistered = on;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF && rawRegistered) OnRawInput(m.LParam);   // WM_INPUT
            base.WndProc(ref m);
        }

        void OnRawInput(IntPtr input)
        {
            uint size = 128;
            if (GetRawInputData(input, 0x10000003, rawBuffer, ref size, (uint)RawHeaderSize) == uint.MaxValue) return;
            if (Marshal.ReadInt32(rawBuffer, 0) != 0) return;   // not a mouse
            IntPtr device = Marshal.ReadIntPtr(rawBuffer, 8);
            int flags = Marshal.ReadInt16(rawBuffer, RawHeaderSize);
            int dx = Marshal.ReadInt32(rawBuffer, RawHeaderSize + 12), dy = Marshal.ReadInt32(rawBuffer, RawHeaderSize + 16);
            // skip simulated input (no device), absolute positions (tablets, remote desktop) and button-only reports
            if (device == IntPtr.Zero || (flags & 1) != 0 || (dx == 0 && dy == 0)) return;

            if (device != currentDevice)
            {
                currentDevice = device;
                pollTimes.Clear();
                pollPeak = 0;
                Array.Clear(pollHistory, 0, pollHistory.Length);
            }
            if (pollTimes.Count < 50000) pollTimes.Enqueue(pollClock.ElapsedTicks);
            if (dpiDragging)
            {
                dpiX += dx;
                dpiY += dy;
            }
        }

        void OnDeviceTick(object sender, EventArgs e)
        {
            long now = pollClock.ElapsedTicks, window = Stopwatch.Frequency / 4;
            while (pollTimes.Count > 0 && now - pollTimes.Peek() > window) pollTimes.Dequeue();
            pollNow = pollTimes.Count * 4f;
            if (pollNow > pollPeak) pollPeak = pollNow;
            Array.Copy(pollHistory, 1, pollHistory, 0, pollHistory.Length - 1);
            pollHistory[pollHistory.Length - 1] = pollNow;
            Invalidate();
        }

        static string Snap(float hz)
        {
            foreach (int s in StandardRates)
                if (Math.Abs(hz / s - 1) < 0.15f) return s.ToString();
            return ((int)Math.Round(hz)).ToString();
        }

        MouseDevice CurrentMouse()
        {
            if (currentDevice != IntPtr.Zero)
            {
                MouseDevice d;
                if (!deviceCache.TryGetValue(currentDevice, out d))
                {
                    d = MouseDevices.Describe(currentDevice);
                    deviceCache[currentDevice] = d;
                }
                return d;
            }
            foreach (MouseDevice m in mice) if (m.IsReal) return m;
            return mice.Count > 0 ? mice[0] : null;
        }

        int HitDevice(PointF q)
        {
            if (PollResetRect.Contains(q)) return HitPollReset;
            for (int i = 0; i < Distances.Length; i++) if (ChipRect(i).Contains(q)) return HitChip0 + i;
            if (PadRect.Contains(q)) return HitPad;
            return -1;
        }

        void DeviceDown(int hit)
        {
            if (hit == HitPollReset)
            {
                pollPeak = 0;
                pollTimes.Clear();
                Array.Clear(pollHistory, 0, pollHistory.Length);
            }
            else if (hit >= HitChip0 && hit < HitChip0 + Distances.Length) dpiDistance = hit - HitChip0;
            else if (hit == HitPad)
            {
                dpiDragging = true;
                dpiX = dpiY = 0;
            }
            Invalidate();
        }

        void FinishDpi()
        {
            dpiDragging = false;
            double counts = Math.Sqrt((double)dpiX * dpiX + (double)dpiY * dpiY);
            if (counts < 40)
            {
                dpiResult = 0;
                dpiDetail = "MOVE FURTHER, THEN TRY AGAIN";
            }
            else
            {
                dpiResult = (float)(counts / DistanceInches[dpiDistance]);
                dpiDetail = (long)counts + " COUNTS OVER " + Distances[dpiDistance];
            }
            Invalidate();
        }

        void DrawDeviceTab(Graphics g)
        {
            DrawSpecs(g);
            DrawPollCard(g);
            DrawDpiCard(g);
        }

        void DrawSpecs(Graphics g)
        {
            RectangleF r = SpecsRect;
            Panel(g, r, "MOUSE DETAILS");
            DrawText(g, Theme.Spaced("MOVE A MOUSE TO SELECT IT"), Theme.Small, Theme.Idle, new RectangleF(r.X + 18, r.Y + 15, r.Width - 36, 16), StringAlignment.Far);

            MouseDevice d = CurrentMouse();
            if (d == null)
            {
                Para(g, "No mouse found.", new RectangleF(r.X + 20, r.Y + 50, r.Width - 40, 40), Theme.Dim);
                return;
            }
            DrawText(g, d.Name, Theme.Heading, Theme.Text, new RectangleF(r.X + 20, r.Y + 44, r.Width - 40, 30), StringAlignment.Near);
            DrawText(g, Theme.Spaced((d.Maker.Length > 0 ? d.Maker : "Unknown maker").ToUpperInvariant()), Theme.Small, Theme.Cyan,
                new RectangleF(r.X + 20, r.Y + 76, r.Width - 40, 16), StringAlignment.Near);

            int speed = PointerSettings.Speed;
            string[,] rows = {
                { "CONNECTION", d.Connection },
                { "VENDOR · PRODUCT ID", d.VendorId >= 0 && d.ProductId >= 0 ? d.VendorId.ToString("X4") + " · " + d.ProductId.ToString("X4") : "—" },
                { "BUTTONS (REPORTED)", d.Buttons > 0 ? d.Buttons.ToString() : "—" },
                { "HORIZONTAL SCROLL", d.HorizontalWheel ? "Yes" : "No" },
                { "POLLING RATE", pollPeak > 0 ? "≈ " + Snap(pollPeak) + " Hz" : "Move the mouse to measure" },
                { "MEASURED DPI", dpiResult > 0 ? (Math.Round(dpiResult / 10) * 10) + " DPI" : "Use the DPI test" },
                { "WINDOWS POINTER SPEED", speed + " / 20  (" + PointerSettings.Multiplier(speed) + ")" },
                { "POINTER PRECISION", PointerSettings.Precision ? "On (acceleration)" : "Off" },
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float y = r.Y + 106 + i * 36;
                using (Pen line = new Pen(Theme.A(Theme.Cyan, 22), 1f))
                    g.DrawLine(line, r.X + 20, y + 32, r.Right - 20, y + 32);
                DrawText(g, Theme.Spaced(rows[i, 0]), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, y + 8, 200, 18), StringAlignment.Near);
                bool pending = (i == 4 && pollPeak <= 0) || (i == 5 && dpiResult <= 0);
                DrawText(g, rows[i, 1], Theme.Row, pending ? Theme.Idle : Theme.Text, new RectangleF(r.X + 190, y + 6, r.Width - 210, 22), StringAlignment.Far);
            }

            int real = 0;
            foreach (MouseDevice m in mice) if (m.IsReal) real++;
            string footer = "DETECTED: " + real + (real == 1 ? " MOUSE" : " MICE");
            if (d.Name.IndexOf("receiver", StringComparison.OrdinalIgnoreCase) >= 0)
                footer += "  ·  WIRELESS MICE SHOW AS THEIR RECEIVER";
            DrawText(g, Theme.Spaced(footer), Theme.Small, Theme.Idle,
                new RectangleF(r.X + 20, r.Bottom - 30, r.Width - 40, 16), StringAlignment.Near);
        }

        void DrawPollCard(Graphics g)
        {
            RectangleF r = PollRect;
            Panel(g, r, "POLLING RATE TEST");
            Chip(g, PollResetRect, "RESET", false, hover == HitPollReset);
            DrawText(g, Theme.Spaced("MOVE THE MOUSE QUICKLY IN CIRCLES"), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, r.Y + 38, 260, 16), StringAlignment.Near);

            string big = pollPeak > 0 ? Snap(pollPeak) : "—";
            using (SolidBrush b = new SolidBrush(pollPeak > 0 ? Theme.Text : Theme.Idle))
                g.DrawString(big, Theme.Big, b, r.X + 18, r.Y + 58, StringFormat.GenericTypographic);
            float w = g.MeasureString(big, Theme.Big, PointF.Empty, StringFormat.GenericTypographic).Width;
            DrawText(g, "HZ", Theme.Label, Theme.Dim, new RectangleF(r.X + 26 + w, r.Y + 88, 40, 18), StringAlignment.Near);
            DrawText(g, Theme.Spaced("NOW " + (int)pollNow + " HZ   ·   PEAK " + (int)pollPeak + " HZ"), Theme.Small, Theme.Dim,
                new RectangleF(r.X + 20, r.Y + 116, 240, 16), StringAlignment.Near);

            // live graph of the last six seconds
            RectangleF graph = new RectangleF(r.X + 250, r.Y + 52, r.Width - 270, 78);
            float top = Math.Max(1000f, pollPeak * 1.15f);
            using (Pen grid = new Pen(Theme.A(Theme.Cyan, 26), 1f))
                for (int i = 0; i <= 2; i++) g.DrawLine(grid, graph.X, graph.Y + graph.Height * i / 2, graph.Right, graph.Y + graph.Height * i / 2);
            PointF[] pts = new PointF[pollHistory.Length + 2];
            for (int i = 0; i < pollHistory.Length; i++)
                pts[i + 1] = new PointF(graph.X + graph.Width * i / (pollHistory.Length - 1), graph.Bottom - Math.Min(1f, pollHistory[i] / top) * graph.Height);
            pts[0] = new PointF(graph.X, graph.Bottom);
            pts[pts.Length - 1] = new PointF(graph.Right, graph.Bottom);
            using (LinearGradientBrush fill = new LinearGradientBrush(graph, Theme.A(Theme.Cyan, 70), Theme.A(Theme.Cyan, 0), 90f))
                g.FillPolygon(fill, pts);
            PointF[] curve = new PointF[pollHistory.Length];
            Array.Copy(pts, 1, curve, 0, curve.Length);
            using (Pen pen = new Pen(Theme.Cyan, 1.6f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, curve);

            Para(g, "How often the mouse reports to the PC. 1000 Hz is typical for gaming mice, 125 Hz for office mice.",
                new RectangleF(r.X + 20, r.Y + 146, r.Width - 40, 40), Theme.Dim);
        }

        void DrawDpiCard(Graphics g)
        {
            RectangleF r = DpiRect;
            Panel(g, r, "DPI TEST");
            DrawText(g, Theme.Spaced("1  PICK A DISTANCE"), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, r.Y + 42, 300, 16), StringAlignment.Near);
            for (int i = 0; i < Distances.Length; i++)
                Chip(g, ChipRect(i), Distances[i], i == dpiDistance, hover == HitChip0 + i);
            Para(g, "2  Hold the left button on the pad and slide the mouse exactly that far to the right, along a ruler, card or page edge. Then let go.",
                new RectangleF(r.X + 20, r.Y + 94, r.Width - 40, 34), Theme.Dim);

            using (GraphicsPath p = Theme.Round(PadRect, 8))
            {
                using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, dpiDragging ? 28 : (hover == HitPad ? 14 : 6)))) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.A(Theme.Cyan, dpiDragging ? 230 : 130), 1.3f) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            }
            if (dpiDragging)
            {
                DrawText(g, Theme.Spaced("MEASURING…"), Theme.Label, Theme.Cyan, new RectangleF(PadRect.X, PadRect.Y + 16, PadRect.Width, 18), StringAlignment.Center);
                DrawText(g, Theme.Spaced(Math.Abs(dpiX) + " COUNTS"), Theme.Small, Theme.Text, new RectangleF(PadRect.X, PadRect.Y + 42, PadRect.Width, 16), StringAlignment.Center);
            }
            else
            {
                DrawText(g, Theme.Spaced("HOLD LEFT BUTTON HERE"), Theme.Label, Theme.A(Theme.Cyan, 220), new RectangleF(PadRect.X, PadRect.Y + 16, PadRect.Width, 18), StringAlignment.Center);
                DrawText(g, Theme.Spaced("THEN MOVE RIGHT  →"), Theme.Small, Theme.Dim, new RectangleF(PadRect.X, PadRect.Y + 42, PadRect.Width, 16), StringAlignment.Center);
            }

            RectangleF res = new RectangleF(PadRect.Right + 22, PadRect.Y - 6, r.Right - PadRect.Right - 42, PadRect.Height + 12);
            DrawText(g, Theme.Spaced("RESULT"), Theme.Small, Theme.Dim, new RectangleF(res.X, res.Y, res.Width, 16), StringAlignment.Near);
            string value = dpiResult > 0 ? (Math.Round(dpiResult / 10) * 10).ToString() : "—";
            using (SolidBrush b = new SolidBrush(dpiResult > 0 ? Theme.Text : Theme.Idle))
                g.DrawString(value, Theme.Big, b, res.X - 2, res.Y + 14, StringFormat.GenericTypographic);
            if (dpiResult > 0)
            {
                float w = g.MeasureString(value, Theme.Big, PointF.Empty, StringFormat.GenericTypographic).Width;
                DrawText(g, "DPI", Theme.Label, Theme.Dim, new RectangleF(res.X + w + 4, res.Y + 44, 40, 18), StringAlignment.Near);
            }
            DrawText(g, Theme.Spaced(dpiDetail ?? "ONE DPI STAGE AT A TIME"), Theme.Small, Theme.Idle,
                new RectangleF(res.X, res.Y + 68, res.Width, 16), StringAlignment.Near);
        }
    }
}
