// The Audio tab (output and input devices, volume, meters, per-app mixer) and the
// microphone / output actions that mouse buttons can trigger.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ApexHub
{
    public partial class MainForm
    {
        const int HitOutBase = 50, HitInBase = 60;          // + row 0-3, +4 mute, +5 volume, +6 "use in profile"
        const int HitMixVolume0 = 70, HitMixMute0 = 80;     // + visible mixer row
        const int MixRows = 8;

        AudioSystem audio;
        readonly System.Windows.Forms.Timer audioTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        List<AudioDevice> outDevices = new List<AudioDevice>(), inDevices = new List<AudioDevice>();
        List<AppAudio> apps = new List<AppAudio>();
        string defaultOut, defaultIn;
        int audioDrag = -1, audioTicks, mixScroll;
        bool pttEngaged, trayShowsMuted;
        Icon trayNormal, trayMuted;

        static RectangleF DeviceCard(bool capture) { return new RectangleF(36, capture ? 328 : 108, 424, 212); }
        static readonly RectangleF MixCard = new RectangleF(480, 108, 444, 432);
        static int MaxRows(bool capture) { return capture ? 3 : 4; }
        static int HitBase(bool capture) { return capture ? HitInBase : HitOutBase; }

        static RectangleF DeviceRow(bool capture, int i)
        {
            RectangleF r = DeviceCard(capture);
            return new RectangleF(r.X + 12, r.Y + 44 + i * 26, r.Width - 24, 24);
        }

        static RectangleF UseChip(bool capture) { RectangleF r = DeviceCard(capture); return new RectangleF(r.Right - 178, r.Y + 11, 160, 24); }
        static RectangleF MuteChip(bool capture) { RectangleF r = DeviceCard(capture); return new RectangleF(r.X + 20, r.Y + 156, 72, 24); }
        static RectangleF LevelTrack(bool capture) { RectangleF r = DeviceCard(capture); return new RectangleF(r.X + 108, r.Y + 165, r.Width - 188, 6); }
        static RectangleF MixRow(int k) { return new RectangleF(MixCard.X + 12, MixCard.Y + 46 + k * 46, MixCard.Width - 24, 44); }
        static RectangleF MixTrack(int k) { RectangleF r = MixRow(k); return new RectangleF(MixCard.X + 196, r.Y + 19, MixCard.Width - 324, 6); }
        static RectangleF MixMute(int k) { RectangleF r = MixRow(k); return new RectangleF(MixCard.Right - 72, r.Y + 10, 56, 24); }
        static RectangleF Grab(RectangleF track) { return new RectangleF(track.X - 10, track.Y - 12, track.Width + 20, track.Height + 24); }

        // ---------- set-up and timers ----------

        void InitAudio(Icon appIcon)
        {
            audio = new AudioSystem();
            trayNormal = new Icon(appIcon, SystemInformation.SmallIconSize);
            trayMuted = MakeMutedIcon(trayNormal);
            audioTimer.Interval = 33;
            audioTimer.Tick += OnAudioTick;
            statusTimer.Interval = 1000;
            statusTimer.Tick += delegate { UpdateMicIcon(); StatsTick(); };
            statusTimer.Start();
            ApplyPttState();
        }

        static Icon MakeMutedIcon(Icon normal)
        {
            Bitmap b = normal.ToBitmap();
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float d = b.Width * 0.55f, x = b.Width - d, y = b.Height - d;
                using (SolidBrush ring = new SolidBrush(Theme.Bg0)) g.FillEllipse(ring, x - 1, y - 1, d + 1, d + 1);
                using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 70, 70))) g.FillEllipse(red, x + 1, y + 1, d - 3, d - 3);
            }
            return Icon.FromHandle(b.GetHicon());
        }

        void StartAudioTab()
        {
            RefreshAudioLists();
            audioTimer.Start();
        }

        void StopAudioTab()
        {
            audioTimer.Stop();
            audioDrag = -1;
        }

        void OnAudioTick(object sender, EventArgs e)
        {
            if (audio.Changed || ++audioTicks % 30 == 0) RefreshAudioLists();
            Invalidate();
        }

        void RefreshAudioLists()
        {
            if (audio.Changed) audio.Refresh();
            defaultOut = audio.DefaultId(false);
            defaultIn = audio.DefaultId(true);
            outDevices = DefaultFirst(audio.Devices(false), defaultOut);
            inDevices = DefaultFirst(audio.Devices(true), defaultIn);
            apps = audio.Sessions();
            mixScroll = Math.Max(0, Math.Min(mixScroll, apps.Count - MixRows));
        }

        static List<AudioDevice> DefaultFirst(List<AudioDevice> list, string id)
        {
            int i = list.FindIndex(delegate(AudioDevice d) { return d.Id == id; });
            if (i > 0) { AudioDevice d = list[i]; list.RemoveAt(i); list.Insert(0, d); }
            return list;
        }

        // ---------- microphone and output actions (also used by mouse buttons) ----------

        void ToggleMic()
        {
            if (!audio.Available) return;
            bool mute = !audio.MicMuted;
            audio.MicMuted = mute;
            osd.Flash("MICROPHONE", mute ? "Muted" : "Live");
            UpdateMicIcon();
            Invalidate();
        }

        void PushToTalk(bool held)
        {
            if (!audio.Available) return;
            audio.MicMuted = !held;
            UpdateMicIcon();
            Invalidate();
        }

        bool ProfileUses(Kind kind)
        {
            foreach (ActionDef a in engine.Map.Values) if (a.Kind == kind) return true;
            return false;
        }

        // With push-to-talk set on a button, the mic stays muted until the button is held.
        // Without it (other profile, remapping paused, app closing) the mic is given back.
        void ApplyPttState()
        {
            if (audio == null || !audio.Available) return;
            bool want = engine.Enabled && ProfileUses(Kind.PushToTalk);
            if (want) audio.MicMuted = true;
            else if (pttEngaged) audio.MicMuted = false;
            pttEngaged = want;
            UpdateMicIcon();
        }

        void ReleasePtt()
        {
            if (pttEngaged && audio.Available) audio.MicMuted = false;
            pttEngaged = false;
        }

        void NextOutput()
        {
            if (!audio.Available) return;
            List<AudioDevice> list = audio.Devices(false);
            if (list.Count < 2)
            {
                osd.Flash("AUDIO OUTPUT", list.Count == 1 ? list[0].Name + " (only one)" : "No outputs found");
                return;
            }
            string current = audio.DefaultId(false);
            int i = list.FindIndex(delegate(AudioDevice d) { return d.Id == current; });
            AudioDevice next = list[(i + 1) % list.Count];
            MakeDefault(next);
            osd.Flash("AUDIO OUTPUT", next.Name);
        }

        void MakeDefault(AudioDevice d)
        {
            audio.SetDefault(d.Id);
            // a profile that remembers its device follows the user's choice
            if (d.Capture && !string.IsNullOrEmpty(profile.InputId)) profile.InputId = d.Id;
            if (!d.Capture && !string.IsNullOrEmpty(profile.OutputId)) profile.OutputId = d.Id;
            Save();
            if (d.Capture) ApplyPttState();
            if (tab == TabAudio) RefreshAudioLists();
            Invalidate();
        }

        // Called when a profile becomes active.
        void ApplyProfileAudio(Profile p)
        {
            if (audio == null || !audio.Available) return;
            if (audio.Exists(p.OutputId) && audio.DefaultId(false) != p.OutputId) audio.SetDefault(p.OutputId);
            if (audio.Exists(p.InputId) && audio.DefaultId(true) != p.InputId) audio.SetDefault(p.InputId);
            ApplyPttState();
        }

        void UpdateMicIcon()
        {
            bool muted = audio != null && audio.Available && audio.MicMuted;
            if (muted == trayShowsMuted) return;
            trayShowsMuted = muted;
            tray.Icon = muted ? trayMuted : trayNormal;
        }

        // ---------- interaction ----------

        int HitAudio(PointF q)
        {
            foreach (bool capture in new[] { false, true })
            {
                int b = HitBase(capture);
                List<AudioDevice> list = capture ? inDevices : outDevices;
                for (int i = 0; i < Math.Min(list.Count, MaxRows(capture)); i++) if (DeviceRow(capture, i).Contains(q)) return b + i;
                if (MuteChip(capture).Contains(q)) return b + 4;
                if (Grab(LevelTrack(capture)).Contains(q)) return b + 5;
                if (UseChip(capture).Contains(q)) return b + 6;
            }
            for (int k = 0; k < MixRows && mixScroll + k < apps.Count; k++)
            {
                if (Grab(MixTrack(k)).Contains(q)) return HitMixVolume0 + k;
                if (MixMute(k).Contains(q)) return HitMixMute0 + k;
            }
            return -1;
        }

        void AudioDown(int hit, PointF q)
        {
            if (hit < 0 || !audio.Available) return;
            if (hit >= HitMixVolume0 && hit < HitMixVolume0 + MixRows) { audioDrag = hit; AudioDrag(q); return; }
            if (hit >= HitMixMute0 && hit < HitMixMute0 + MixRows)
            {
                AppAudio a = apps[mixScroll + hit - HitMixMute0];
                a.Mute = !a.Mute;
                Invalidate();
                return;
            }
            bool capture = hit >= HitInBase;
            int part = hit - HitBase(capture);
            string id = capture ? defaultIn : defaultOut;
            if (part < 4) MakeDefault((capture ? inDevices : outDevices)[part]);
            else if (part == 4)
            {
                audio.SetMute(id, !audio.GetMute(id));
                if (capture) UpdateMicIcon();
            }
            else if (part == 5) { audioDrag = hit; AudioDrag(q); }
            else if (part == 6)
            {
                bool remembered = !string.IsNullOrEmpty(capture ? profile.InputId : profile.OutputId);
                string value = remembered ? "" : (id ?? "");
                if (capture) profile.InputId = value; else profile.OutputId = value;
                Save();
            }
            Invalidate();
        }

        void AudioDrag(PointF q)
        {
            if (audioDrag >= HitMixVolume0 && audioDrag < HitMixVolume0 + MixRows)
            {
                int i = mixScroll + audioDrag - HitMixVolume0;
                if (i < apps.Count) apps[i].Volume = LevelAt(MixTrack(audioDrag - HitMixVolume0), q.X);
            }
            else if (audioDrag == HitOutBase + 5) audio.SetVolume(defaultOut, LevelAt(LevelTrack(false), q.X));
            else if (audioDrag == HitInBase + 5) audio.SetVolume(defaultIn, LevelAt(LevelTrack(true), q.X));
            Invalidate();
        }

        static float LevelAt(RectangleF t, float x) { return Math.Max(0f, Math.Min(1f, (x - t.X) / t.Width)); }

        void AudioWheel(int hit, int delta)
        {
            float step = Math.Sign(delta) * 0.02f;
            if (hit == HitOutBase + 5) audio.SetVolume(defaultOut, audio.GetVolume(defaultOut) + step);
            else if (hit == HitInBase + 5) audio.SetVolume(defaultIn, audio.GetVolume(defaultIn) + step);
            else if (hit >= HitMixVolume0 && hit < HitMixVolume0 + MixRows)
            {
                AppAudio a = apps[mixScroll + hit - HitMixVolume0];
                a.Volume = a.Volume + step;
            }
            else mixScroll = Math.Max(0, Math.Min(mixScroll - Math.Sign(delta), apps.Count - MixRows));
            Invalidate();
        }

        // ---------- drawing ----------

        void DrawAudioTab(Graphics g)
        {
            if (!audio.Available)
            {
                Para(g, "Windows audio isn't available right now.", new RectangleF(36, 120, 600, 40), Theme.Dim);
                return;
            }
            DrawDeviceCard(g, false);
            DrawDeviceCard(g, true);
            DrawMixer(g);
        }

        void DrawDeviceCard(Graphics g, bool capture)
        {
            RectangleF r = DeviceCard(capture);
            int b = HitBase(capture);
            Panel(g, r, capture ? "INPUT" : "OUTPUT");
            bool remembered = !string.IsNullOrEmpty(capture ? profile.InputId : profile.OutputId);
            Chip(g, UseChip(capture), "USE IN " + profile.Name.ToUpperInvariant(), remembered, hover == b + 6);

            List<AudioDevice> list = capture ? inDevices : outDevices;
            string def = capture ? defaultIn : defaultOut;
            if (list.Count == 0)
                Para(g, capture ? "No microphones found." : "No speakers or headphones found.", new RectangleF(r.X + 20, r.Y + 50, r.Width - 40, 40), Theme.Dim);
            for (int i = 0; i < Math.Min(list.Count, MaxRows(capture)); i++)
            {
                RectangleF row = DeviceRow(capture, i);
                bool isDefault = list[i].Id == def, hot = hover == b + i;
                if (hot)
                    using (GraphicsPath p = Theme.Round(row, 6))
                    using (SolidBrush fill = new SolidBrush(Theme.A(Theme.Cyan, 14))) g.FillPath(fill, p);
                float cx = row.X + 14, cy = row.Y + row.Height / 2;
                using (Pen ring = new Pen(isDefault ? Theme.Cyan : Theme.Idle, 1.5f)) g.DrawEllipse(ring, cx - 6, cy - 6, 12, 12);
                if (isDefault)
                    using (SolidBrush dot = new SolidBrush(Theme.Cyan)) g.FillEllipse(dot, cx - 3, cy - 3, 6, 6);
                DrawText(g, list[i].Name, Theme.Row, isDefault ? Theme.Text : (hot ? Theme.Text : Theme.Dim),
                    new RectangleF(row.X + 30, row.Y + 1, row.Width - 110, row.Height), StringAlignment.Near);
                if (isDefault)
                    DrawText(g, Theme.Spaced("DEFAULT"), Theme.Small, Theme.Cyan, new RectangleF(row.Right - 90, row.Y + 1.5f, 80, row.Height), StringAlignment.Far);
            }
            if (list.Count > MaxRows(capture))
                DrawText(g, Theme.Spaced("+" + (list.Count - MaxRows(capture)) + " MORE IN WINDOWS SOUND SETTINGS"), Theme.Small, Theme.Idle,
                    new RectangleF(r.X + 44, r.Y + 44 + MaxRows(capture) * 26, r.Width - 64, 14), StringAlignment.Near);
            else if (capture)
                DrawText(g, Theme.Spaced(MicButtonsText()), Theme.Small, Theme.Idle,
                    new RectangleF(r.X + 20, r.Y + 128, r.Width - 40, 14), StringAlignment.Near);

            if (def == null) return;
            bool mute = audio.GetMute(def);
            float level = audio.GetVolume(def);
            Chip(g, MuteChip(capture), mute ? "MUTED" : "MUTE", mute, hover == b + 4);
            DrawLevelSlider(g, LevelTrack(capture), level, hover == b + 5 || audioDrag == b + 5);
            DrawText(g, (int)Math.Round(level * 100) + "%", Theme.Row, mute ? Theme.Idle : Theme.Text,
                new RectangleF(r.Right - 74, r.Y + 156, 54, 24), StringAlignment.Far);
            DrawMeter(g, new RectangleF(r.X + 20, r.Y + 192, r.Width - 40, 5), mute ? 0 : audio.Peak(def));
        }

        string MicButtonsText()
        {
            List<string> parts = new List<string>();
            foreach (KeyValuePair<Button, ActionDef> m in engine.Map)
                if (m.Value.Kind == Kind.PushToTalk) parts.Add(PartNames[(int)m.Key] + " = PUSH TO TALK");
                else if (m.Value.Kind == Kind.MicMute) parts.Add(PartNames[(int)m.Key] + " = MIC MUTE");
            return parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) : "TIP: SET MIC MUTE OR PUSH TO TALK ON A BUTTON";
        }

        void DrawMixer(Graphics g)
        {
            RectangleF r = MixCard;
            Panel(g, r, "APP VOLUME MIXER");
            if (apps.Count == 0)
            {
                Para(g, "Nothing is using sound right now. Apps appear here as soon as they play audio.",
                    new RectangleF(r.X + 20, r.Y + 50, r.Width - 40, 40), Theme.Dim);
                return;
            }
            for (int k = 0; k < MixRows && mixScroll + k < apps.Count; k++)
            {
                AppAudio a = apps[mixScroll + k];
                RectangleF row = MixRow(k);
                if (k > 0)
                    using (Pen line = new Pen(Theme.A(Theme.Cyan, 18), 1f)) g.DrawLine(line, row.X + 8, row.Y, row.Right - 8, row.Y);
                RectangleF iconBox = new RectangleF(row.X + 8, row.Y + 10, 24, 24);
                if (a.Icon != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(a.Icon, iconBox);
                }
                else
                    using (Pen pen = new Pen(Theme.Dim, 1.6f)) g.DrawEllipse(pen, iconBox.X + 4, iconBox.Y + 4, 16, 16);
                bool mute = a.Mute;
                float level = a.Volume;
                DrawText(g, a.Name, Theme.Row, mute ? Theme.Idle : Theme.Text, new RectangleF(row.X + 40, row.Y + 5, 134, 20), StringAlignment.Near);
                DrawMeter(g, new RectangleF(row.X + 40, row.Y + 30, 130, 4), mute ? 0 : a.Peak);
                DrawLevelSlider(g, MixTrack(k), level, hover == HitMixVolume0 + k || audioDrag == HitMixVolume0 + k);
                DrawText(g, (int)Math.Round(level * 100) + "%", Theme.Small, mute ? Theme.Idle : Theme.Dim,
                    new RectangleF(MixMute(k).X - 50, row.Y + 12, 44, 20), StringAlignment.Far);
                Chip(g, MixMute(k), mute ? "MUTED" : "MUTE", mute, hover == HitMixMute0 + k);
            }
            if (apps.Count > MixRows)
                DrawText(g, Theme.Spaced("SCROLL FOR MORE  ·  " + apps.Count + " APPS"), Theme.Small, Theme.Idle,
                    new RectangleF(r.X + 20, r.Bottom - 22, r.Width - 40, 14), StringAlignment.Far);
        }

        static void DrawLevelSlider(Graphics g, RectangleF t, float value, bool hot)
        {
            float knob = t.X + value * t.Width, cy = t.Y + t.Height / 2;
            using (GraphicsPath p = Theme.Round(t, t.Height / 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 42, 62))) g.FillPath(b, p);
            if (knob - t.X > 1)
            {
                RectangleF filled = new RectangleF(t.X, t.Y, Math.Max(t.Height, knob - t.X), t.Height);
                using (GraphicsPath p = Theme.Round(filled, t.Height / 2))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(t.X - 1, t.Y, t.Width + 2, t.Height), Theme.Violet, Theme.Cyan, 0f))
                    g.FillPath(b, p);
            }
            using (GraphicsPath k = new GraphicsPath())
            {
                k.AddEllipse(knob - 8, cy - 8, 16, 16);
                if (hot) Theme.Glow(g, k, Theme.Cyan, 0.9f);
                using (SolidBrush b = new SolidBrush(Theme.Bg0)) g.FillPath(b, k);
                using (Pen pen = new Pen(hot ? Theme.Cyan : Theme.Dim, 2f)) g.DrawPath(pen, k);
            }
        }

        // Live level bar: cyan, turning amber then red near the top.
        static void DrawMeter(Graphics g, RectangleF r, float peak)
        {
            using (GraphicsPath p = Theme.Round(r, r.Height / 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 34, 52))) g.FillPath(b, p);
            float w = r.Width * (float)Math.Sqrt(Math.Max(0, Math.Min(1, peak)));
            if (w < 1) return;
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.Black, Color.Black, 0f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Colors = new[] { Theme.Cyan, Theme.Cyan, Theme.Amber, Color.FromArgb(255, 70, 70) };
                blend.Positions = new[] { 0f, 0.7f, 0.88f, 1f };
                b.InterpolationColors = blend;
                using (GraphicsPath p = Theme.Round(new RectangleF(r.X, r.Y, Math.Max(r.Height, w), r.Height), r.Height / 2))
                    g.FillPath(b, p);
            }
        }
    }
}
