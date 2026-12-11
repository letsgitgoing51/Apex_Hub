// Window, tray icon, settings file and the global mouse hook.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ApexHub
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            // These names are kept from the Apex Mouse Mapper days, so an old copy and Apex Hub never run together.
            using (Mutex mutex = new Mutex(true, "ApexMouseMapper.SingleInstance", out first))
            using (EventWaitHandle showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "ApexMouseMapper.Show"))
            {
                if (!first)
                {
                    showSignal.Set();   // ask the copy that is already running to open its window
                    return;
                }
                // Never close silently: say what went wrong.
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { ShowError(e.ExceptionObject); };
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { ShowError(e.Exception); };

                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                MainForm form = new MainForm();
                try { form.StartHook(); }
                catch (Win32Exception ex)
                {
                    MessageBox.Show("Could not watch the mouse: " + ex.Message, MainForm.AppName);
                    return;
                }
                ThreadPool.RegisterWaitForSingleObject(showSignal,
                    delegate { form.BeginInvoke((MethodInvoker)form.ShowWindow); }, null, -1, false);
                if (Array.IndexOf(args, "--tray") < 0) form.ShowWindow();
                Application.Run();
                GC.KeepAlive(mutex);
            }
        }

        static void ShowError(object error)
        {
            MessageBox.Show("Apex Hub ran into a problem:\n\n" + error, MainForm.AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public partial class MainForm : Form
    {
        public const string AppName = "Apex Hub";
        const float W = 960f, H = 640f;   // logical size; scaled for the screen's DPI

        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint threadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr GetModuleHandle(string name);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "ApexHub";
        static readonly string[] OldRunNames = { "MouseRemapper", "ApexMouseMapper" };   // earlier names of the app

        // Picture parts: Button values 0-5, then the left button.
        static readonly string[] PartNames = {
            "RIGHT BUTTON", "MIDDLE BUTTON", "SIDE BUTTON  ·  BACK", "SIDE BUTTON  ·  FORWARD",
            "WHEEL TILT LEFT", "WHEEL TILT RIGHT", "LEFT BUTTON" };

        class Callout
        {
            public Button Button;
            public RectangleF Card;
            public PointF Elbow, Anchor;
            public bool LeftSide;
            public PointF Port { get { return new PointF(LeftSide ? Card.Right : Card.X, Card.Y + Card.Height / 2); } }
        }

        static Callout Make(Button button, bool left, int row, PointF anchor)
        {
            float top = 119 + row * 130;
            Callout c = new Callout();
            c.Button = button;
            c.LeftSide = left;
            c.Anchor = anchor;
            c.Card = new RectangleF(left ? 32 : 692, top, 236, 64);
            c.Elbow = new PointF(left ? 312 : 648, top + 32);
            return c;
        }

        readonly Callout[] callouts = {
            Make(Button.TiltLeft, true, 0, MouseArt.TiltLeftTip),
            Make(Button.Forward, true, 1, MouseArt.ForwardTip),
            Make(Button.Back, true, 2, MouseArt.BackTip),
            Make(Button.Middle, false, 0, MouseArt.WheelTip),
            Make(Button.TiltRight, false, 1, MouseArt.TiltRightTip),
            Make(Button.Right, false, 2, MouseArt.RightTip),
        };

        // Clickable areas other than the cards.
        const int HitPill = 10, HitRemap = 11, HitStartup = 12;
        static readonly RectangleF PillRect = new RectangleF(788, 32, 140, 32);
        static readonly RectangleF RemapRect = new RectangleF(36, 578, 170, 32);
        static readonly RectangleF StartupRect = new RectangleF(232, 578, 240, 32);

        readonly Engine engine = new Engine();
        readonly string configPath = Path.Combine(Application.StartupPath, "apex-hub.ini");
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem enabledItem = new ToolStripMenuItem("Remapping on");
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = new Stopwatch();
        readonly float[] flash = new float[7];
        readonly float scale;
        HookProc hookProc;   // kept in a field so it is not garbage collected
        IntPtr hook;
        Bitmap background;
        ActionPicker picker;
        bool startWithWindows;
        int hover = -1;
        int capturing = -1;   // card waiting for a custom key combination
        int lastInput = -1;
        string notice;

        public MainForm()
        {
            Text = AppName;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg0;
            DoubleBuffered = true;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;   // shrink to fit small screens
            scale = Math.Min(scale, Math.Min((work.Width - 40) / W, (work.Height - 40 - SystemInformation.CaptionHeight) / H));
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            Icon appIcon = LoadIcon();
            Icon = appIcon;
            LoadSettings();
            InitStages();
            if (needsSave) Save();   // write the starter profiles straight away
            InitStartup();
            InitTabs();

            animTimer.Interval = 15;
            animTimer.Tick += OnAnimate;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkRenderer();
            enabledItem.Click += delegate { SetEnabled(!engine.Enabled); };
            menu.Opening += delegate
            {
                menu.Items.Clear();
                menu.Items.Add("Open " + AppName, null, delegate { ShowWindow(); });
                menu.Items.Add(new ToolStripSeparator());
                AddProfileItems(menu.Items);
                menu.Items.Add(new ToolStripSeparator());
                enabledItem.Checked = engine.Enabled;
                menu.Items.Add(enabledItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Exit", null, delegate { Quit(); });
            };
            menu.Items.Add("-");   // lets the menu open; its items are built in Opening
            tray.Icon = new Icon(appIcon, SystemInformation.SmallIconSize);
            tray.Text = AppName + " \u00B7 " + profile.Name;
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.Visible = true;
            InitAudio(appIcon);
            InitStats();
        }

        static Icon LoadIcon()
        {
            using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"))
                return s == null ? SystemIcons.Application : new Icon(s);
        }

        // ---------- mouse hook ----------

        public void StartHook()
        {
            if (!IsHandleCreated) CreateHandle();   // needed for BeginInvoke even while the window is hidden
            engine.Output = delegate(ActionDef a, bool down)
            {
                // act after the hook returns; Windows drops hooks that are slow to answer
                if (a.Kind == Kind.MicMute)
                {
                    if (down) BeginInvoke((MethodInvoker)ToggleMic);
                    return;
                }
                if (a.Kind == Kind.PushToTalk)
                {
                    bool held = down;
                    BeginInvoke((MethodInvoker)delegate { PushToTalk(held); });
                    return;
                }
                if (a.Kind == Kind.NextOutput)
                {
                    if (down) BeginInvoke((MethodInvoker)NextOutput);
                    return;
                }
                if (a.Kind == Kind.NextStage)
                {
                    if (down) BeginInvoke((MethodInvoker)NextStage);
                    return;
                }
                BeginInvoke((MethodInvoker)delegate { Injector.Send(a, down); });
            };
            engine.Pressed = delegate(Button b) { Report((int)b); };
            hookProc = OnMouse;
            using (ProcessModule module = Process.GetCurrentProcess().MainModule)
                hook = SetWindowsHookEx(14, hookProc, GetModuleHandle(module.ModuleName), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            StartAutoSwitch();
        }

        IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            int message = (int)wParam;
            if (code >= 0 && message == 0x200)
                StatsMove(Marshal.ReadInt32(lParam, 0), Marshal.ReadInt32(lParam, 4));   // movement: only counted
            else if (code >= 0)
            {
                MSLLHOOKSTRUCT data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                if (data.dwExtraInfo != Engine.Marker) StatsInput(message, data.mouseData);
                if (message == 0x201 && data.dwExtraInfo != Engine.Marker) Report(MouseArt.LeftPart);
                if (engine.Handle(message, data.mouseData, data.dwExtraInfo)) return new IntPtr(1);
            }
            return CallNextHookEx(hook, code, wParam, lParam);
        }

        // Lights up a part of the picture when its button is pressed.
        void Report(int part)
        {
            if (!Visible) return;
            BeginInvoke((MethodInvoker)delegate
            {
                flash[part] = 1f;
                lastInput = part;
                StartAnimation();
            });
        }

        // ---------- settings ----------

        string StartupCommand { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }

        // Reads the "start with Windows" entry. It is pointed at this copy only when the copy it
        // names no longer exists (the app was moved), so a second or test copy never takes it over.
        void InitStartup()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key == null) return;
                string current = key.GetValue(RunName) as string;
                startWithWindows = current != null;
                foreach (string old in OldRunNames)
                {
                    if (key.GetValue(old) != null) startWithWindows = true;
                    key.DeleteValue(old, false);
                }
                if (startWithWindows && (current == null || !File.Exists(ExePath(current))))
                    key.SetValue(RunName, StartupCommand);
            }
        }

        // The program path from a command line such as "C:\path\app.exe" --tray.
        static string ExePath(string command)
        {
            if (!command.StartsWith("\"")) return command.Split(' ')[0];
            int end = command.IndexOf('"', 1);
            return end > 0 ? command.Substring(1, end - 1) : command;
        }

        void SetStartup(bool on)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue(RunName, StartupCommand);
                else key.DeleteValue(RunName, false);
            }
            startWithWindows = on;
            Invalidate();
        }

        void SetEnabled(bool on)
        {
            engine.Enabled = on;
            enabledItem.Checked = on;
            Save();
            ApplyPttState();
            Invalidate();
        }

        ActionDef Current(Button b)
        {
            ActionDef a;
            return engine.Map.TryGetValue(b, out a) ? a : Actions.All[0];
        }

        static string Describe(ActionDef a)
        {
            if (!a.Id.StartsWith("custom:")) return a.Label;
            List<string> parts = new List<string>();
            foreach (Keys k in a.Keys)
                parts.Add(k == Keys.ControlKey ? "Ctrl" : k == Keys.Menu ? "Alt" : k == Keys.ShiftKey ? "Shift" : k.ToString());
            return "Custom: " + string.Join(" + ", parts.ToArray());
        }

        Color StateColor(ActionDef a)
        {
            if (a.Kind == Kind.Default) return Theme.Idle;
            return a.Kind == Kind.Disabled ? Theme.Magenta : Theme.Cyan;
        }

        // ---------- interaction ----------

        PointF Logical(Point p) { return new PointF(p.X / scale, p.Y / scale); }

        int HitTest(Point p)
        {
            PointF q = Logical(p);
            for (int i = 0; i < TabNames.Length; i++)
                if (TabRect(i).Contains(q)) return HitTab0 + i;
            if (PillRect.Contains(q)) return HitPill;
            if (RemapRect.Contains(q)) return HitRemap;
            if (StartupRect.Contains(q)) return HitStartup;
            if (tab == TabSpeed) return HitSensitivity(q);
            if (tab == TabAudio) return HitAudio(q);
            if (tab == TabDevice) return HitDevice(q);
            if (tab == TabStats) return HitStats(q);
            for (int i = 0; i < callouts.Length; i++)
                if (callouts[i].Card.Contains(q)) return i;
            return -1;
        }

        void SetHover(int h)
        {
            if (h == hover) return;
            hover = h;
            Cursor = h < 0 ? Cursors.Default : (h == HitPad ? Cursors.SizeWE : Cursors.Hand);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (sliderDrag >= 0) SensitivityDrag(Logical(e.Location));
            else if (audioDrag >= 0) AudioDrag(Logical(e.Location));
            else SetHover(HitTest(e.Location));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (sliderDrag >= 0) EndSliderDrag();
            audioDrag = -1;
            if (dpiDragging) FinishDpi();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (tab == TabSpeed) SensitivityWheel(HitTest(e.Location), e.Delta);
            else if (tab == TabAudio) AudioWheel(HitTest(e.Location), e.Delta);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (capturing >= 0)
            {
                capturing = -1;   // clicking anywhere cancels waiting for a shortcut
                Invalidate();
            }
            if (hit >= HitTab0 && hit < HitTab0 + TabNames.Length) SetTab(hit - HitTab0);
            else if (hit == HitPill) ShowProfileMenu();
            else if (hit == HitRemap) SetEnabled(!engine.Enabled);
            else if (hit == HitStartup) SetStartup(!startWithWindows);
            else if (tab == TabSpeed) SensitivityDown(hit, Logical(e.Location));
            else if (tab == TabAudio) AudioDown(hit, Logical(e.Location));
            else if (tab == TabDevice) DeviceDown(hit);
            else if (tab == TabStats) StatsDown(hit);
            else if (hit >= 0 && hit < callouts.Length) OpenPicker(hit);
        }

        void OpenPicker(int index)
        {
            Callout c = callouts[index];
            if (picker != null) picker.Dispose();
            picker = new ActionPicker((int)Math.Round(c.Card.Width * scale), scale, Current(c.Button));
            picker.Picked += delegate(ActionDef a) { Choose(index, a); };
            picker.Show(this, new Point((int)Math.Round(c.Card.X * scale), (int)Math.Round((c.Card.Bottom + 6) * scale)));
        }

        void Choose(int index, ActionDef a)
        {
            if (a.Id == "custom")
            {
                capturing = index;   // the next key combination typed becomes the shortcut
                Activate();
                Focus();
                StartAnimation();
                Invalidate();
                return;
            }
            engine.Map[callouts[index].Button] = a;
            Save();
            ApplyPttState();
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing < 0) return base.ProcessCmdKey(ref msg, keyData);
            Keys code = keyData & Keys.KeyCode;
            // wait for a real key, not just Ctrl/Shift/Alt/Win
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin)
                return true;
            if (keyData != Keys.Escape)
            {
                engine.Map[callouts[capturing].Button] = Actions.Custom(keyData);
                Save();
            }
            capturing = -1;
            Invalidate();
            return true;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (capturing >= 0 && (picker == null || !picker.Visible))
            {
                capturing = -1;
                Invalidate();
            }
        }

        void StartAnimation()
        {
            if (animTimer.Enabled) return;
            clock.Restart();
            animTimer.Start();
        }

        void OnAnimate(object sender, EventArgs e)
        {
            float dt = (float)clock.Elapsed.TotalSeconds;
            clock.Restart();
            bool busy = capturing >= 0;
            for (int i = 0; i < flash.Length; i++)
            {
                if (flash[i] <= 0) continue;
                flash[i] = Math.Max(0f, flash[i] - dt / 0.8f);
                busy = true;
            }
            Invalidate();
            if (!busy) animTimer.Stop();
        }

        float Pulse()
        {
            return 0.55f + 0.45f * (float)Math.Sin(Environment.TickCount / 180.0);
        }

        // ---------- drawing ----------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Windows 11 dark title bar in the app's colours; ignored on older versions.
            int on = 1, caption = ColorRef(Theme.Bg0), text = ColorRef(Theme.Dim), border = ColorRef(Color.FromArgb(0, 120, 140));
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            DwmSetWindowAttribute(Handle, 34, ref border, 4);
            DwmSetWindowAttribute(Handle, 35, ref caption, 4);
            DwmSetWindowAttribute(Handle, 36, ref text, 4);
        }

        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (background == null) background = DrawBackground();
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(background, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale, scale);

            DrawTabs(g);
            if (tab == TabSpeed) DrawSensitivityTab(g);
            else if (tab == TabAudio) DrawAudioTab(g);
            else if (tab == TabDevice) DrawDeviceTab(g);
            else if (tab == TabStats) DrawStatsTab(g);
            else
            {
                Brackets(g, new RectangleF(326, 112, 308, 432), 16);
                DrawText(g, Theme.Spaced("INPUT MAP  \u00B7  " + profile.Name.ToUpperInvariant() + " PROFILE"), Theme.Small, Theme.A(Theme.Cyan, 120), new RectangleF(348, 104, 300, 16), StringAlignment.Near);
                DrawMouse(g);
                for (int i = 0; i < callouts.Length; i++) DrawLine(g, i);
                for (int i = 0; i < callouts.Length; i++) DrawCard(g, i);
                DrawReadout(g);
            }
            DrawPill(g);
            DrawToggle(g, RemapRect, engine.Enabled, hover == HitRemap, "REMAPPING");
            DrawToggle(g, StartupRect, startWithWindows, hover == HitStartup, "START WITH WINDOWS");
        }

        // Everything that never changes, drawn once.
        Bitmap DrawBackground()
        {
            Bitmap bmp = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(scale, scale);
                RectangleF all = new RectangleF(0, 0, W, H);
                using (LinearGradientBrush b = new LinearGradientBrush(all, Theme.Bg0, Theme.Bg1, 90f))
                    g.FillRectangle(b, all);

                using (Pen grid = new Pen(Color.FromArgb(13, 0, 229, 255), 1f))
                {
                    for (float x = 0; x <= W; x += 32) g.DrawLine(grid, x, 96, x, 556);
                    for (float y = 96; y <= 556; y += 32) g.DrawLine(grid, 0, y, W, y);
                }
                using (GraphicsPath halo = new GraphicsPath())
                {
                    halo.AddEllipse(200, 40, 560, 560);
                    using (PathGradientBrush b = new PathGradientBrush(halo))
                    {
                        b.CenterColor = Color.FromArgb(46, 0, 170, 255);
                        b.SurroundColors = new[] { Color.FromArgb(0, 0, 170, 255) };
                        g.FillPath(b, halo);
                    }
                }

                // header and footer bands
                using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 4, 7, 14)))
                {
                    g.FillRectangle(b, 0, 0, W, 96);
                    g.FillRectangle(b, 0, 556, W, H - 556);
                }
                AccentLine(g, 95, false);
                AccentLine(g, 556, true);

                DrawTitle(g);

                using (StringFormat f = Theme.Format(StringAlignment.Far))
                using (SolidBrush b = new SolidBrush(Theme.Dim))
                {
                    g.DrawString(Theme.Spaced("LEFT BUTTON ALWAYS STAYS A NORMAL CLICK"), Theme.Small, b, new RectangleF(470, 572, 456, 14), f);
                    g.DrawString(Theme.Spaced("CLOSE THE WINDOW TO KEEP APEX RUNNING NEAR THE CLOCK"), Theme.Small, b, new RectangleF(470, 589, 456, 14), f);
                }
                using (StringFormat f = Theme.Format(StringAlignment.Far))
                using (SolidBrush b = new SolidBrush(Theme.A(Theme.Violet, 230)))
                    g.DrawString(Theme.Spaced(Copyright.ToUpperInvariant() + "  ·  MIT LICENSE"), Theme.Small, b, new RectangleF(400, 612, 526, 14), f);
            }
            return bmp;
        }

        static void AccentLine(Graphics g, float y, bool reverse)
        {
            RectangleF r = new RectangleF(0, y, W, 1.5f);
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, y - 1, W, 4), Color.Black, Color.Black, 0f))
            {
                ColorBlend blend = new ColorBlend();
                blend.Colors = reverse
                    ? new[] { Theme.A(Theme.Violet, 0), Theme.A(Theme.Violet, 200), Theme.Cyan }
                    : new[] { Theme.Cyan, Theme.A(Theme.Violet, 200), Theme.A(Theme.Violet, 0) };
                blend.Positions = new[] { 0f, 0.55f, 1f };
                b.InterpolationColors = blend;
                g.FillRectangle(b, r);
            }
        }

        static void DrawTitle(Graphics g)
        {
            using (GraphicsPath pex = new GraphicsPath())
            using (GraphicsPath rest = new GraphicsPath())
            {
                // "A" is a drawn mouse sized to the font's capitals; "PEX" follows it.
                pex.AddString("PEX", Theme.Display, (int)Theme.DisplayStyle, 34f, new PointF(0, 18), StringFormat.GenericTypographic);
                RectangleF caps = pex.GetBounds();
                RectangleF a = new RectangleF(36, caps.Top, caps.Height * 0.9f, caps.Height);
                using (Matrix shift = new Matrix())
                {
                    shift.Translate(a.Right + 7 - caps.Left, 0);   // room for the ear cup
                    pex.Transform(shift);
                }
                RectangleF word = RectangleF.Union(a, pex.GetBounds());
                rest.AddString("HUB", Theme.Display, (int)Theme.DisplayStyle, 34f, new PointF(word.Right + 12, 18), StringFormat.GenericTypographic);

                using (LinearGradientBrush b = new LinearGradientBrush(word, Theme.Cyan, Color.FromArgb(120, 200, 255), 90f))
                {
                    MouseLetter.Draw(g, a, b);
                    Theme.Glow(g, pex, Theme.Cyan, 0.7f);
                    g.FillPath(b, pex);
                }
                using (SolidBrush b = new SolidBrush(Theme.Text))
                    g.FillPath(b, rest);
            }
            using (SolidBrush dim = new SolidBrush(Theme.Dim))
            using (SolidBrush violet = new SolidBrush(Theme.Violet))
            {
                string sub = Theme.Spaced("MOUSE & AUDIO CONTROL");
                g.DrawString(sub, Theme.Small, dim, 37, 63);
                float w = g.MeasureString(sub, Theme.Small).Width;
                g.DrawString(Theme.Spaced("//  V" + Version), Theme.Small, violet, 37 + w + 4, 63);
            }
        }

        // Version and copyright come from AssemblyInfo.cs.
        static string Version
        {
            get
            {
                AssemblyInformationalVersionAttribute a = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    typeof(MainForm).Assembly, typeof(AssemblyInformationalVersionAttribute));
                return a == null ? "" : a.InformationalVersion;
            }
        }

        // "© 2026 Company"
        static string Copyright
        {
            get
            {
                AssemblyCopyrightAttribute a = (AssemblyCopyrightAttribute)Attribute.GetCustomAttribute(
                    typeof(MainForm).Assembly, typeof(AssemblyCopyrightAttribute));
                return a == null ? "" : a.Copyright.Replace("Copyright ", "");
            }
        }

        static void Brackets(Graphics g, RectangleF r, float len)
        {
            using (Pen p = new Pen(Theme.A(Theme.Cyan, 110), 1.5f))
            {
                g.DrawLines(p, new[] { new PointF(r.X, r.Y + len), new PointF(r.X, r.Y), new PointF(r.X + len, r.Y) });
                g.DrawLines(p, new[] { new PointF(r.Right - len, r.Y), new PointF(r.Right, r.Y), new PointF(r.Right, r.Y + len) });
                g.DrawLines(p, new[] { new PointF(r.X, r.Bottom - len), new PointF(r.X, r.Bottom), new PointF(r.X + len, r.Bottom) });
                g.DrawLines(p, new[] { new PointF(r.Right - len, r.Bottom), new PointF(r.Right, r.Bottom), new PointF(r.Right, r.Bottom - len) });
            }
        }

        // How brightly a part is lit: a recent press, or hovering over its card.
        float Highlight(int part)
        {
            float h = flash[part];
            for (int i = 0; i < callouts.Length; i++)
                if ((int)callouts[i].Button == part && (hover == i || capturing == i)) h = Math.Max(h, 0.35f);
            return h;
        }

        void DrawMouse(Graphics g)
        {
            Color[] tint = new Color[7];
            float[] glow = new float[7];
            for (int part = 0; part < 7; part++)
            {
                glow[part] = Highlight(part);
                if (part == MouseArt.LeftPart || !engine.Enabled) continue;
                ActionDef a = Current((Button)part);
                if (a.Kind != Kind.Default) tint[part] = StateColor(a);
            }
            MouseArt.Draw(g, tint, glow);
        }

        void DrawLine(Graphics g, int i)
        {
            Callout c = callouts[i];
            ActionDef a = Current(c.Button);
            float lit = Highlight((int)c.Button);
            Color color = Theme.Mix(StateColor(a), Theme.Cyan, lit);
            int alpha = engine.Enabled ? (a.Kind == Kind.Default ? 170 : 235) : 110;
            PointF[] pts = { c.Port, c.Elbow, c.Anchor };

            using (Pen halo = new Pen(Theme.A(Theme.Bg0, 210), 5f) { LineJoin = LineJoin.Round })
                g.DrawLines(halo, pts);
            if (lit > 0)
                using (Pen glow = new Pen(Theme.A(Theme.Cyan, (int)(110 * lit)), 6f) { LineJoin = LineJoin.Round })
                    g.DrawLines(glow, pts);
            using (Pen pen = new Pen(Theme.A(color, alpha), 1.5f) { LineJoin = LineJoin.Round })
                g.DrawLines(pen, pts);

            using (SolidBrush ring = new SolidBrush(Theme.A(color, 70)))
                g.FillEllipse(ring, c.Anchor.X - 7, c.Anchor.Y - 7, 14, 14);
            using (SolidBrush dot = new SolidBrush(Theme.A(color, 255)))
            {
                g.FillEllipse(dot, c.Anchor.X - 3.5f, c.Anchor.Y - 3.5f, 7, 7);
                g.FillRectangle(dot, c.Port.X - 3, c.Port.Y - 3, 6, 6);
            }
        }

        void DrawCard(Graphics g, int i)
        {
            Callout c = callouts[i];
            ActionDef a = Current(c.Button);
            Color state = StateColor(a);
            bool hot = hover == i, waiting = capturing == i;
            float lit = flash[(int)c.Button];
            RectangleF r = c.Card;

            using (GraphicsPath p = Theme.Round(r, 9))
            {
                if (lit > 0 || waiting) Theme.Glow(g, p, Theme.Cyan, waiting ? Pulse() : lit);
                using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(245, 17, 27, 46), Color.FromArgb(245, 10, 17, 30), 90f))
                    g.FillPath(b, p);
                if (hot)
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, 14))) g.FillPath(b, p);
                Color border = hot || waiting ? Theme.Cyan : Theme.Mix(Theme.A(state, 120), Theme.Cyan, lit);
                using (Pen pen = new Pen(border, 1.2f)) g.DrawPath(pen, p);
            }
            using (SolidBrush bar = new SolidBrush(engine.Enabled ? state : Theme.Idle))
                g.FillRectangle(bar, r.X + 1, r.Y + 16, 3, r.Height - 32);

            using (StringFormat left = Theme.Format(StringAlignment.Near))
            using (SolidBrush title = new SolidBrush(Theme.A(Theme.Cyan, 190)))
            {
                g.DrawString(Theme.Spaced(PartNames[(int)c.Button]), Theme.Label, title, new RectangleF(r.X + 16, r.Y + 8, r.Width - 32, 18), left);

                string value = waiting ? "Press keys now…" : Describe(a);
                Color valueColor = waiting ? Theme.A(Theme.Cyan, (int)(130 + 125 * Pulse()))
                    : (a.Kind == Kind.Default ? Theme.Dim : (a.Kind == Kind.Disabled ? Theme.Magenta : Theme.Text));
                using (SolidBrush vb = new SolidBrush(valueColor))
                    g.DrawString(value, Theme.Value, vb, new RectangleF(r.X + 16, r.Y + 28, r.Width - 50, 28), left);
            }

            float cx = r.Right - 22, cy = r.Y + 42;
            using (Pen chevron = new Pen(hot ? Theme.Cyan : Theme.Dim, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(chevron, new[] { new PointF(cx - 5, cy - 3), new PointF(cx, cy + 2), new PointF(cx + 5, cy - 3) });
        }

        // The profile switcher at the top right; amber when remapping is paused.
        void DrawPill(Graphics g)
        {
            bool on = engine.Enabled, hot = hover == HitPill;
            Color c = on ? Theme.Cyan : Theme.Amber;
            DrawText(g, Theme.Spaced(on ? "PROFILE" : "PROFILE  \u00B7  PAUSED"), Theme.Small, Theme.A(c, 170),
                new RectangleF(PillRect.X + 14, PillRect.Y - 18, PillRect.Width, 14), StringAlignment.Near);
            using (GraphicsPath p = Theme.Round(PillRect, PillRect.Height / 2))
            {
                if (hot) Theme.Glow(g, p, c, 0.6f);
                using (SolidBrush b = new SolidBrush(Theme.A(c, hot ? 40 : 22))) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.A(c, hot ? 255 : 170), 1.2f)) g.DrawPath(pen, p);
            }
            float cx = PillRect.X + 20, cy = PillRect.Y + PillRect.Height / 2;
            using (SolidBrush b = new SolidBrush(Theme.A(c, 60))) g.FillEllipse(b, cx - 7, cy - 7, 14, 14);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - 3.5f, cy - 3.5f, 7, 7);
            DrawText(g, Theme.Spaced(profile.Name.ToUpperInvariant()), Theme.Label, Theme.Text,
                new RectangleF(PillRect.X + 34, PillRect.Y + 2.5f, PillRect.Width - 62, PillRect.Height), StringAlignment.Near);
            float vx = PillRect.Right - 20, vy = cy;
            using (Pen chevron = new Pen(hot ? Theme.Cyan : Theme.Dim, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(chevron, new[] { new PointF(vx - 4, vy - 2), new PointF(vx, vy + 2), new PointF(vx + 4, vy - 2) });
        }

        void DrawReadout(Graphics g)
        {
            RectangleF top = new RectangleF(330, 506, 300, 16), bottom = new RectangleF(300, 522, 360, 22);
            using (StringFormat f = Theme.Format(StringAlignment.Center))
            using (SolidBrush dim = new SolidBrush(Theme.Dim))
            {
                if (notice != null)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Magenta))
                        g.DrawString(notice, Theme.Small, b, new RectangleF(300, 512, 360, 20), f);
                    return;
                }
                if (capturing >= 0)
                {
                    g.DrawString(Theme.Spaced("CUSTOM SHORTCUT"), Theme.Small, dim, top, f);
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, (int)(130 + 125 * Pulse()))))
                        g.DrawString("PRESS KEYS  ·  ESC TO CANCEL", Theme.Readout, b, bottom, f);
                    return;
                }
                if (lastInput < 0)
                {
                    g.DrawString(Theme.Spaced("PRESS ANY MOUSE BUTTON TO TEST"), Theme.Small, dim, new RectangleF(300, 514, 360, 18), f);
                    return;
                }
                g.DrawString(Theme.Spaced("LAST INPUT"), Theme.Small, dim, top, f);
                using (SolidBrush b = new SolidBrush(Theme.Mix(Theme.Cyan, Color.White, flash[lastInput])))
                    g.DrawString(PartNames[lastInput], Theme.Readout, b, bottom, f);
            }
        }

        void DrawToggle(Graphics g, RectangleF r, bool on, bool hot, string label)
        {
            RectangleF track = new RectangleF(r.X, r.Y + 6, 40, 20);
            using (GraphicsPath p = Theme.Round(track, 10))
            {
                if (on) Theme.Glow(g, p, Theme.Cyan, hot ? 1f : 0.55f);
                using (SolidBrush b = new SolidBrush(on ? Theme.A(Theme.Cyan, 210) : Color.FromArgb(26, 38, 58))) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? Theme.Cyan : (hot ? Theme.Dim : Theme.Idle), 1.2f)) g.DrawPath(pen, p);
            }
            float knob = on ? track.Right - 17 : track.X + 3;
            using (SolidBrush b = new SolidBrush(on ? Theme.Bg0 : (hot ? Theme.Text : Theme.Dim)))
                g.FillEllipse(b, knob, track.Y + 3, 14, 14);
            using (StringFormat f = Theme.Format(StringAlignment.Near))
            using (SolidBrush b = new SolidBrush(on || hot ? Theme.Text : Theme.Dim))
                g.DrawString(Theme.Spaced(label), Theme.Label, b, new RectangleF(track.Right + 12, r.Y + 2.5f, r.Width - 52, r.Height), f);
        }

        // ---------- window ----------

        public void ShowWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        void Quit()
        {
            if (picker != null) picker.Close();
            ReleasePtt();   // never leave the microphone muted by push-to-talk
            SaveStats();
            StopAutoSwitch();
            UnhookWindowsHookEx(hook);
            engine.ReleaseAll();
            Application.DoEvents();   // let the queued releases go out
            tray.Visible = false;
            Application.Exit();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                if (tab == TabSpeed) RefreshPointerState();
                if (tab == TabDevice) StartDeviceTab();
                if (tab == TabAudio) StartAudioTab();
                return;
            }
            StopDeviceTab();
            StopAudioTab();
            sliderDrag = -1;
            capturing = -1;
            animTimer.Stop();
            for (int i = 0; i < flash.Length; i++) flash[i] = 0;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
