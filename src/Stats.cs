// Usage statistics (clicks per button, scroll, on-screen pointer travel) and the Stats tab.
// Counting happens inside the mouse hook, so it only does simple arithmetic there.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ApexHub
{
    class UsageStats
    {
        public const int Parts = 7;   // Button enum order (0-5) and the left button (6)
        static readonly string[] Keys = { "Right", "Middle", "Back", "Forward", "TiltLeft", "TiltRight", "Left" };

        public long[] TodayClicks = new long[Parts], TotalClicks = new long[Parts];
        public long TodayScroll, TotalScroll;
        public double TodayCm, TotalCm;
        public DateTime Day = DateTime.Today, Since = DateTime.Today;
        public bool Dirty;

        // Audio: seconds with sound playing, seconds of that at high volume, and seconds per app.
        public long TodayListen, TotalListen, TodayLoud, TotalLoud;
        // Microphone: seconds an app was using it, seconds you were talking, seconds it was muted while in use.
        public long TodayMicOpen, TotalMicOpen, TodayTalk, TotalTalk, TodayMicMuted, TotalMicMuted;
        public Dictionary<string, long> TodayApps = new Dictionary<string, long>(), TotalApps = new Dictionary<string, long>();

        public void Listen(bool loud)
        {
            TodayListen++; TotalListen++;
            if (loud) { TodayLoud++; TotalLoud++; }
            Dirty = true;
        }

        public void MicSecond(bool talking, bool muted)
        {
            TodayMicOpen++; TotalMicOpen++;
            if (muted) { TodayMicMuted++; TotalMicMuted++; }
            else if (talking) { TodayTalk++; TotalTalk++; }
            Dirty = true;
        }

        public void AppSecond(string name)
        {
            name = name.Replace('=', '-').Trim();
            if (name.Length == 0) return;
            long n;
            TodayApps.TryGetValue(name, out n); TodayApps[name] = n + 1;
            TotalApps.TryGetValue(name, out n); TotalApps[name] = n + 1;
            Dirty = true;
        }

        public void Click(int part) { TodayClicks[part]++; TotalClicks[part]++; Dirty = true; }
        public void Scroll(long notches) { TodayScroll += notches; TotalScroll += notches; Dirty = true; }
        public void Travel(double cm) { if (cm <= 0) return; TodayCm += cm; TotalCm += cm; Dirty = true; }

        // Starts a fresh "today" after midnight.
        public void RollOver()
        {
            if (DateTime.Today == Day) return;
            Array.Clear(TodayClicks, 0, Parts);
            TodayScroll = 0;
            TodayCm = 0;
            TodayListen = TodayLoud = 0;
            TodayMicOpen = TodayTalk = TodayMicMuted = 0;
            TodayApps.Clear();
            Day = DateTime.Today;
            Dirty = true;
        }

        public void Reset()
        {
            Array.Clear(TodayClicks, 0, Parts);
            Array.Clear(TotalClicks, 0, Parts);
            TodayScroll = TotalScroll = 0;
            TodayCm = TotalCm = 0;
            TodayListen = TotalListen = TodayLoud = TotalLoud = 0;
            TodayMicOpen = TotalMicOpen = TodayTalk = TotalTalk = TodayMicMuted = TotalMicMuted = 0;
            TodayApps.Clear();
            TotalApps.Clear();
            Day = Since = DateTime.Today;
            Dirty = true;
        }

        public void Load(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq), value = line.Substring(eq + 1);
                long n;
                double d;
                DateTime t;
                if (key == "Since" && DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) Since = t;
                else if (key == "Day" && DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) Day = t;
                else if (key == "TodayScroll" && long.TryParse(value, out n)) TodayScroll = n;
                else if (key == "TotalScroll" && long.TryParse(value, out n)) TotalScroll = n;
                else if (key == "TodayCm" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) TodayCm = d;
                else if (key == "TotalCm" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) TotalCm = d;
                else if (key == "TodayListen" && long.TryParse(value, out n)) TodayListen = n;
                else if (key == "TotalListen" && long.TryParse(value, out n)) TotalListen = n;
                else if (key == "TodayLoud" && long.TryParse(value, out n)) TodayLoud = n;
                else if (key == "TotalLoud" && long.TryParse(value, out n)) TotalLoud = n;
                else if (key == "TodayMicOpen" && long.TryParse(value, out n)) TodayMicOpen = n;
                else if (key == "TotalMicOpen" && long.TryParse(value, out n)) TotalMicOpen = n;
                else if (key == "TodayTalk" && long.TryParse(value, out n)) TodayTalk = n;
                else if (key == "TotalTalk" && long.TryParse(value, out n)) TotalTalk = n;
                else if (key == "TodayMicMuted" && long.TryParse(value, out n)) TodayMicMuted = n;
                else if (key == "TotalMicMuted" && long.TryParse(value, out n)) TotalMicMuted = n;
                else if (key.StartsWith("TodayApp:") && long.TryParse(value, out n)) TodayApps[key.Substring(9)] = n;
                else if (key.StartsWith("TotalApp:") && long.TryParse(value, out n)) TotalApps[key.Substring(9)] = n;
                else
                    for (int i = 0; i < Parts; i++)
                    {
                        if (key == "Today" + Keys[i] && long.TryParse(value, out n)) TodayClicks[i] = n;
                        if (key == "Total" + Keys[i] && long.TryParse(value, out n)) TotalClicks[i] = n;
                    }
            }
            RollOver();
            Dirty = false;
        }

        public void Save(string path)
        {
            List<string> lines = new List<string>();
            lines.Add("Since=" + Since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            lines.Add("Day=" + Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            for (int i = 0; i < Parts; i++)
            {
                lines.Add("Today" + Keys[i] + "=" + TodayClicks[i]);
                lines.Add("Total" + Keys[i] + "=" + TotalClicks[i]);
            }
            lines.Add("TodayScroll=" + TodayScroll);
            lines.Add("TotalScroll=" + TotalScroll);
            lines.Add("TodayCm=" + TodayCm.ToString("0.##", CultureInfo.InvariantCulture));
            lines.Add("TotalCm=" + TotalCm.ToString("0.##", CultureInfo.InvariantCulture));
            lines.Add("TodayListen=" + TodayListen);
            lines.Add("TotalListen=" + TotalListen);
            lines.Add("TodayLoud=" + TodayLoud);
            lines.Add("TotalLoud=" + TotalLoud);
            lines.Add("TodayMicOpen=" + TodayMicOpen);
            lines.Add("TotalMicOpen=" + TotalMicOpen);
            lines.Add("TodayTalk=" + TodayTalk);
            lines.Add("TotalTalk=" + TotalTalk);
            lines.Add("TodayMicMuted=" + TodayMicMuted);
            lines.Add("TotalMicMuted=" + TotalMicMuted);
            foreach (KeyValuePair<string, long> a in TodayApps) lines.Add("TodayApp:" + a.Key + "=" + a.Value);
            foreach (KeyValuePair<string, long> a in TotalApps) lines.Add("TotalApp:" + a.Key + "=" + a.Value);
            try
            {
                File.WriteAllLines(path, lines.ToArray());
                Dirty = false;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public partial class MainForm
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")]
        static extern int GetDeviceCaps(IntPtr dc, int index);

        const int HitStatsReset = 90;
        // Mouse stats on the left, audio stats in their own column on the right (like the tab bar).
        static readonly RectangleF ClicksCard = new RectangleF(36, 108, 400, 432);
        static readonly RectangleF ScrollCard = new RectangleF(450, 108, 220, 210);
        static readonly RectangleF TravelCard = new RectangleF(450, 330, 220, 210);
        static readonly RectangleF AudioStatsCard = new RectangleF(700, 108, 224, 280);
        static readonly RectangleF MicStatsCard = new RectangleF(700, 400, 224, 140);
        const float TalkLevel = 0.04f;   // mic level that counts as speaking rather than background noise
        static readonly RectangleF StatsResetRect = new RectangleF(ClicksCard.Right - 96, ClicksCard.Bottom - 36, 78, 24);
        const float HighVolume = 0.8f;
        static readonly int[] StatsOrder = { 6, 0, 1, 2, 3, 4, 5 };
        static readonly string[] StatsNames = { "RIGHT", "MIDDLE", "SIDE · BACK", "SIDE · FORWARD", "TILT LEFT", "TILT RIGHT", "LEFT" };

        readonly UsageStats stats = new UsageStats();
        readonly string statsPath = Path.Combine(Application.StartupPath, "apex-hub-stats.ini");
        double pendingPixels, cmPerPixel = 2.54 / 96;
        int lastX = int.MinValue, lastY, wheelRemainder, statsSaveTicks;

        void InitStats()
        {
            string old = Path.Combine(Application.StartupPath, "apex-mouse-stats.ini");   // earlier name
            try { if (!File.Exists(statsPath) && File.Exists(old)) File.Move(old, statsPath); }
            catch (IOException) { }
            stats.Load(statsPath);
            // physical size of the main screen, to turn pointer pixels into centimetres
            IntPtr dc = GetDC(IntPtr.Zero);
            int mm = GetDeviceCaps(dc, 4), px = GetDeviceCaps(dc, 8);   // HORZSIZE, HORZRES
            ReleaseDC(IntPtr.Zero, dc);
            if (mm > 0 && px > 0) cmPerPixel = mm / 10.0 / px;
        }

        // From the mouse hook: physical button presses and wheel turns (not the app's own simulated input).
        void StatsInput(int message, uint mouseData)
        {
            short high = unchecked((short)(mouseData >> 16));
            switch (message)
            {
                case 0x201: stats.Click(MouseArt.LeftPart); break;
                case 0x204: stats.Click((int)Button.Right); break;
                case 0x207: stats.Click((int)Button.Middle); break;
                case 0x20B: stats.Click(high == 1 ? (int)Button.Back : (int)Button.Forward); break;
                case 0x20E: if (high != 0) stats.Click(high < 0 ? (int)Button.TiltLeft : (int)Button.TiltRight); break;
                case 0x20A:
                    wheelRemainder += Math.Abs((int)high);
                    if (wheelRemainder >= 120) { stats.Scroll(wheelRemainder / 120); wheelRemainder %= 120; }
                    break;
            }
        }

        // From the mouse hook: pointer movement. Only adds up pixels; converted once a second.
        void StatsMove(int x, int y)
        {
            if (lastX != int.MinValue)
            {
                double dx = x - lastX, dy = y - lastY, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 2000) pendingPixels += d;   // ignore jumps between screens
            }
            lastX = x;
            lastY = y;
        }

        // Once a second.
        void StatsTick()
        {
            stats.Travel(pendingPixels * cmPerPixel);
            pendingPixels = 0;
            stats.RollOver();
            AudioSample();
            if (++statsSaveTicks >= 60 && stats.Dirty) { statsSaveTicks = 0; stats.Save(statsPath); }
            if (tab == TabStats && Visible) Invalidate();
        }

        void SaveStats()
        {
            stats.Travel(pendingPixels * cmPerPixel);
            pendingPixels = 0;
            stats.Save(statsPath);
        }

        int HitStats(PointF q) { return StatsResetRect.Contains(q) ? HitStatsReset : -1; }

        void StatsDown(int hit)
        {
            if (hit != HitStatsReset) return;
            if (MessageBox.Show(this, "Reset all usage statistics to zero?", AppName, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            stats.Reset();
            stats.Save(statsPath);
            Invalidate();
        }

        static string Distance(double cm)
        {
            if (cm < 100) return Math.Round(cm) + " cm";
            if (cm < 100000) return (cm / 100).ToString(cm < 1000 ? "0.0" : "0") + " m";
            return (cm / 100000).ToString("0.00") + " km";
        }

        // Once a second: is sound playing, how loud, and from which apps; and is the mic in use.
        void AudioSample()
        {
            if (audio == null || !audio.Available) return;
            if (audio.Changed && tab != TabAudio) audio.Refresh();
            MicSample();
            string id = audio.DefaultId(false);
            if (id == null || audio.GetMute(id) || audio.Peak(id) < 0.01f) return;
            stats.Listen(audio.GetVolume(id) >= HighVolume);
            foreach (AppAudio a in audio.Sessions())
                if (a.Key != "system" && !a.Mute && a.Peak >= 0.01f) stats.AppSecond(a.Name);
        }

        void MicSample()
        {
            string mic = audio.DefaultId(true);
            if (mic == null || !audio.CaptureActive(mic)) return;
            bool muted = audio.GetMute(mic);
            stats.MicSecond(!muted && audio.Peak(mic) >= TalkLevel, muted);
        }

        static string Duration(long seconds)
        {
            if (seconds < 60) return seconds + " s";
            if (seconds < 3600) return (seconds / 60) + " min";
            return (seconds / 3600) + "h " + (seconds % 3600 / 60) + "m";
        }

        void DrawStatsTab(Graphics g)
        {
            // ---- mouse: clicks per button ----
            RectangleF r = ClicksCard;
            Panel(g, r, "CLICKS");
            DrawText(g, Theme.Spaced("TODAY"), Theme.Small, Theme.Dim, new RectangleF(r.Right - 176, r.Y + 15, 70, 16), StringAlignment.Far);
            DrawText(g, Theme.Spaced("ALL TIME"), Theme.Small, Theme.Dim, new RectangleF(r.Right - 96, r.Y + 15, 78, 16), StringAlignment.Far);
            long max = 1, today = 0;
            foreach (long n in stats.TodayClicks) { max = Math.Max(max, n); today += n; }
            for (int i = 0; i < StatsOrder.Length; i++)
            {
                int part = StatsOrder[i];
                float y = r.Y + 48 + i * 46;
                DrawText(g, Theme.Spaced(StatsNames[part]), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, y, 130, 16), StringAlignment.Near);
                RectangleF bar = new RectangleF(r.X + 20, y + 22, r.Width - 220, 5);
                using (GraphicsPath p = Theme.Round(bar, 2.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 34, 52))) g.FillPath(b, p);
                float w = bar.Width * stats.TodayClicks[part] / max;
                if (w >= 1)
                    using (GraphicsPath p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(5, w), bar.Height), 2.5f))
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Theme.Violet, Theme.Cyan, 0f))
                        g.FillPath(b, p);
                DrawText(g, stats.TodayClicks[part].ToString("N0"), Theme.Row, Theme.Text, new RectangleF(r.Right - 176, y + 6, 70, 24), StringAlignment.Far);
                DrawText(g, stats.TotalClicks[part].ToString("N0"), Theme.Row, Theme.Dim, new RectangleF(r.Right - 96, y + 6, 78, 24), StringAlignment.Far);
            }
            DrawText(g, Theme.Spaced("TODAY: " + today.ToString("N0") + " CLICKS"), Theme.Small, Theme.Idle, new RectangleF(r.X + 20, r.Bottom - 52, r.Width - 40, 16), StringAlignment.Near);
            DrawText(g, Theme.Spaced("SINCE " + stats.Since.ToString("d MMM yyyy", CultureInfo.CurrentCulture).ToUpperInvariant()), Theme.Small, Theme.Idle,
                new RectangleF(r.X + 20, r.Bottom - 32, 200, 16), StringAlignment.Near);
            Chip(g, StatsResetRect, "RESET", false, hover == HitStatsReset);

            // ---- mouse: scroll and travel ----
            r = ScrollCard;
            Panel(g, r, "SCROLL WHEEL");
            BigStacked(g, stats.TodayScroll.ToString("N0"), "NOTCHES TODAY", r, 46);
            DrawText(g, Theme.Spaced("ALL TIME  " + stats.TotalScroll.ToString("N0")), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, r.Bottom - 30, r.Width - 40, 16), StringAlignment.Near);

            r = TravelCard;
            Panel(g, r, "POINTER TRAVEL");
            BigStacked(g, Distance(stats.TodayCm), "TODAY, ON SCREEN", r, 46);
            DrawText(g, Theme.Spaced("ALL TIME  " + Distance(stats.TotalCm).ToUpperInvariant()), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, r.Bottom - 30, r.Width - 40, 16), StringAlignment.Near);

            // ---- audio ----
            r = AudioStatsCard;
            Panel(g, r, "LISTENING");
            BigStacked(g, Duration(stats.TodayListen), "LISTENED TODAY", r, 42);
            DrawText(g, Theme.Spaced("ALL TIME  " + Duration(stats.TotalListen).ToUpperInvariant()), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, r.Y + 114, r.Width - 40, 16), StringAlignment.Near);

            float y2 = r.Y + 140;
            using (Pen line = new Pen(Theme.A(Theme.Cyan, 22), 1f)) g.DrawLine(line, r.X + 20, y2, r.Right - 20, y2);
            DrawText(g, Theme.Spaced("OVER 80% VOLUME"), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, y2 + 12, r.Width - 110, 16), StringAlignment.Near);
            DrawText(g, Duration(stats.TodayLoud), Theme.Row, stats.TodayLoud >= 3600 ? Theme.Amber : Theme.Text, new RectangleF(r.Right - 100, y2 + 9, 80, 22), StringAlignment.Far);

            float y3 = y2 + 40;
            using (Pen line = new Pen(Theme.A(Theme.Cyan, 22), 1f)) g.DrawLine(line, r.X + 20, y3, r.Right - 20, y3);
            DrawText(g, Theme.Spaced("TOP APPS TODAY"), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, y3 + 10, r.Width - 40, 16), StringAlignment.Near);
            List<KeyValuePair<string, long>> top = new List<KeyValuePair<string, long>>(stats.TodayApps);
            top.Sort(delegate(KeyValuePair<string, long> a, KeyValuePair<string, long> b) { return b.Value.CompareTo(a.Value); });
            if (top.Count == 0)
                Para(g, "Nothing played yet today.", new RectangleF(r.X + 20, y3 + 32, r.Width - 40, 40), Theme.Idle);
            long most = top.Count > 0 ? Math.Max(1, top[0].Value) : 1;
            for (int i = 0; i < Math.Min(2, top.Count); i++)
            {
                float y = y3 + 32 + i * 34;
                DrawText(g, top[i].Key, Theme.Row, Theme.Text, new RectangleF(r.X + 20, y, r.Width - 100, 20), StringAlignment.Near);
                DrawText(g, Duration(top[i].Value), Theme.Small, Theme.Dim, new RectangleF(r.Right - 86, y + 2, 66, 18), StringAlignment.Far);
                RectangleF bar = new RectangleF(r.X + 20, y + 22, (r.Width - 40) * top[i].Value / most, 4);
                using (GraphicsPath p = Theme.Round(new RectangleF(bar.X, bar.Y, Math.Max(4, bar.Width), bar.Height), 2))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X + 19, bar.Y, r.Width - 38, bar.Height), Theme.Violet, Theme.Cyan, 0f))
                    g.FillPath(b, p);
            }

            // ---- microphone ----
            r = MicStatsCard;
            Panel(g, r, "MICROPHONE");
            DrawText(g, Theme.Spaced("TODAY"), Theme.Small, Theme.Dim, new RectangleF(r.Right - 140, r.Y + 15, 64, 16), StringAlignment.Far);
            DrawText(g, Theme.Spaced("ALL"), Theme.Small, Theme.Dim, new RectangleF(r.Right - 76, r.Y + 15, 56, 16), StringAlignment.Far);
            string[] labels = { "TALKING", "IN USE", "MUTED" };
            long[] micToday = { stats.TodayTalk, stats.TodayMicOpen, stats.TodayMicMuted };
            long[] micTotal = { stats.TotalTalk, stats.TotalMicOpen, stats.TotalMicMuted };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = r.Y + 44 + i * 30;
                if (i > 0) using (Pen line = new Pen(Theme.A(Theme.Cyan, 16), 1f)) g.DrawLine(line, r.X + 20, y - 4, r.Right - 20, y - 4);
                DrawText(g, Theme.Spaced(labels[i]), Theme.Small, Theme.Dim, new RectangleF(r.X + 20, y + 3, 80, 16), StringAlignment.Near);
                DrawText(g, Duration(micToday[i]), Theme.Row, i == 0 ? Theme.Cyan : Theme.Text, new RectangleF(r.Right - 140, y, 64, 22), StringAlignment.Far);
                DrawText(g, Duration(micTotal[i]), Theme.Small, Theme.Dim, new RectangleF(r.Right - 76, y + 3, 56, 18), StringAlignment.Far);
            }
        }

        // A big number with its caption underneath, for the narrower cards.
        static void BigStacked(Graphics g, string value, string caption, RectangleF card, float top)
        {
            using (SolidBrush b = new SolidBrush(Theme.Text))
                g.DrawString(value, Theme.Big, b, card.X + 18, card.Y + top, StringFormat.GenericTypographic);
            DrawText(g, Theme.Spaced(caption), Theme.Small, Theme.Dim, new RectangleF(card.X + 20, card.Y + top + 52, card.Width - 40, 16), StringAlignment.Near);
        }

        static void BigNumber(Graphics g, string value, string caption, RectangleF card)
        {
            using (SolidBrush b = new SolidBrush(Theme.Text))
                g.DrawString(value, Theme.Big, b, card.X + 18, card.Y + 40, StringFormat.GenericTypographic);
            float w = g.MeasureString(value, Theme.Big, PointF.Empty, StringFormat.GenericTypographic).Width;
            DrawText(g, Theme.Spaced(caption), Theme.Small, Theme.Dim, new RectangleF(card.X + 26 + w, card.Y + 70, card.Width - 46 - w, 16), StringAlignment.Near);
        }
    }
}
