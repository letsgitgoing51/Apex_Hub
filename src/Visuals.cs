// Look and feel: colours, fonts, the mouse illustration and the dark drop-down list.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ApexHub
{
    static class Theme
    {
        public static readonly Color Bg0 = Color.FromArgb(7, 11, 20);
        public static readonly Color Bg1 = Color.FromArgb(12, 19, 34);
        public static readonly Color Panel = Color.FromArgb(14, 22, 38);
        public static readonly Color Hover = Color.FromArgb(17, 44, 64);
        public static readonly Color Cyan = Color.FromArgb(0, 229, 255);
        public static readonly Color Violet = Color.FromArgb(139, 92, 246);
        public static readonly Color Magenta = Color.FromArgb(255, 61, 139);
        public static readonly Color Amber = Color.FromArgb(255, 184, 0);
        public static readonly Color Text = Color.FromArgb(230, 241, 255);
        public static readonly Color Dim = Color.FromArgb(122, 139, 163);
        public static readonly Color Idle = Color.FromArgb(74, 96, 124);

        public static readonly FontFamily Display = Family("Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Segoe UI");
        public static readonly FontStyle DisplayStyle = Display.Name.Contains("Semi") ? FontStyle.Regular : FontStyle.Bold;
        public static readonly FontFamily Body = Family("Segoe UI Semibold", "Segoe UI");
        public static readonly FontFamily Plain = Family("Segoe UI");

        // Sizes are in logical pixels; the window scales everything for the screen's DPI.
        public static readonly Font Label = Px(Display, 11f, FontStyle.Regular);
        public static readonly Font Small = Px(Display, 10f, FontStyle.Regular);
        public static readonly Font Value = Px(Body, 15f, FontStyle.Regular);
        public static readonly Font Readout = Px(Display, 16f, DisplayStyle);
        public static readonly Font Big = Px(Display, 44f, DisplayStyle);
        public static readonly Font Heading = Px(Body, 20f, FontStyle.Regular);
        public static readonly Font Row = Px(Body, 14f, FontStyle.Regular);
        public static readonly Font Note = Px(Plain, 13f, FontStyle.Regular);

        static FontFamily Family(params string[] names)
        {
            foreach (string name in names)
            {
                try { return new FontFamily(name); }
                catch (ArgumentException) { }
            }
            return FontFamily.GenericSansSerif;
        }

        static Font Px(FontFamily family, float size, FontStyle style)
        {
            if (!family.IsStyleAvailable(style)) style = FontStyle.Regular;
            return new Font(family, size, style, GraphicsUnit.Pixel);
        }

        public static Color A(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // Letter-spaced capitals for the techy labels.
        public static string Spaced(string text)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (char c in text)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Soft neon halo around a shape.
        public static void Glow(Graphics g, GraphicsPath path, Color c, float strength)
        {
            float[] widths = { 14f, 8f, 4f };
            int[] alphas = { 14, 30, 64 };
            for (int i = 0; i < widths.Length; i++)
                using (Pen pen = new Pen(A(c, (int)(alphas[i] * strength)), widths[i]) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, path);
        }

        public static StringFormat Format(StringAlignment horizontal)
        {
            StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
            f.Alignment = horizontal;
            f.LineAlignment = StringAlignment.Center;
            f.Trimming = StringTrimming.EllipsisCharacter;
            return f;
        }
    }

    // Top-down drawing of a 7-button mouse, in logical pixels.
    // Part numbers follow the Button enum (0-5) with 6 for the left button.
    static class MouseArt
    {
        public const int LeftPart = 6;

        public static readonly PointF WheelTip = new PointF(480, 186);
        public static readonly PointF TiltLeftTip = new PointF(452, 212);
        public static readonly PointF TiltRightTip = new PointF(508, 212);
        public static readonly PointF ForwardTip = new PointF(369, 312);
        public static readonly PointF BackTip = new PointF(369, 360);
        public static readonly PointF RightTip = new PointF(548, 258);

        static readonly GraphicsPath body = MakeBody();
        static readonly GraphicsPath leftButton = MakeHalf(true);
        static readonly GraphicsPath rightButton = MakeHalf(false);
        static readonly GraphicsPath seam = MakeSeam();
        static readonly RectangleF wellRect = new RectangleF(464, 176, 32, 72);
        static readonly RectangleF wheelRect = new RectangleF(470, 182, 20, 60);
        static readonly RectangleF forwardRect = new RectangleF(366, 292, 16, 40);
        static readonly RectangleF backRect = new RectangleF(366, 340, 16, 40);

        static GraphicsPath MakeBody()
        {
            GraphicsPath p = new GraphicsPath();
            p.AddBezier(480, 150, 540, 150, 580, 178, 580, 240);
            p.AddBezier(580, 240, 580, 300, 586, 360, 576, 410);
            p.AddBezier(576, 410, 566, 458, 530, 482, 480, 482);
            p.AddBezier(480, 482, 430, 482, 394, 458, 384, 410);
            p.AddBezier(384, 410, 374, 360, 380, 300, 380, 240);
            p.AddBezier(380, 240, 380, 178, 420, 150, 480, 150);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath MakeHalf(bool left)
        {
            GraphicsPath p = new GraphicsPath();
            if (left)
            {
                p.AddBezier(480, 150, 420, 150, 380, 178, 380, 240);
                p.AddLine(380, 240, 380, 272);
                p.AddBezier(380, 272, 405, 281, 450, 284, 480, 284);
            }
            else
            {
                p.AddBezier(480, 150, 540, 150, 580, 178, 580, 240);
                p.AddLine(580, 240, 580, 272);
                p.AddBezier(580, 272, 555, 281, 510, 284, 480, 284);
            }
            p.CloseFigure();
            return p;
        }

        static GraphicsPath MakeSeam()
        {
            GraphicsPath p = new GraphicsPath();
            p.AddBezier(381, 272, 405, 281, 450, 284, 480, 284);
            p.AddBezier(480, 284, 510, 284, 555, 281, 579, 272);
            p.StartFigure();
            p.AddLine(480, 152, 480, 176);
            p.StartFigure();
            p.AddLine(480, 248, 480, 284);
            return p;
        }

        // tint: colour per part for its current setting (Color.Empty = unchanged); glow: 0-1 highlight per part.
        public static void Draw(Graphics g, Color[] tint, float[] glow)
        {
            // floor shadow
            using (GraphicsPath shadow = new GraphicsPath())
            {
                shadow.AddEllipse(380, 458, 200, 48);
                using (PathGradientBrush b = new PathGradientBrush(shadow))
                {
                    b.CenterColor = Color.FromArgb(170, 0, 0, 0);
                    b.SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) };
                    g.FillPath(b, shadow);
                }
            }

            Theme.Glow(g, body, Theme.Cyan, 0.8f);
            using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, 150), new PointF(0, 483),
                Color.FromArgb(28, 41, 64), Color.FromArgb(10, 15, 27)))
                g.FillPath(b, body);

            // sheen on the upper left
            GraphicsState state = g.Save();
            g.SetClip(body, CombineMode.Intersect);
            using (GraphicsPath sheen = new GraphicsPath())
            {
                sheen.AddEllipse(350, 110, 220, 260);
                using (PathGradientBrush b = new PathGradientBrush(sheen))
                {
                    b.CenterPoint = new PointF(440, 200);
                    b.CenterColor = Color.FromArgb(30, 255, 255, 255);
                    b.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(b, sheen);
                }
            }
            g.Restore(state);

            Surface(g, leftButton, tint[LeftPart], glow[LeftPart]);
            Surface(g, rightButton, tint[(int)Button.Right], glow[(int)Button.Right]);

            using (Pen groove = new Pen(Color.FromArgb(4, 7, 13), 3.5f))
                g.DrawPath(groove, seam);
            using (Pen line = new Pen(Theme.A(Theme.Cyan, 80), 1f))
                g.DrawPath(line, seam);

            Wheel(g, tint[(int)Button.Middle], glow[(int)Button.Middle]);
            Chevron(g, true, tint[(int)Button.TiltLeft], glow[(int)Button.TiltLeft]);
            Chevron(g, false, tint[(int)Button.TiltRight], glow[(int)Button.TiltRight]);

            // palm logo and light strip
            using (StringFormat f = Theme.Format(StringAlignment.Center))
            using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, 110)))
                g.DrawString(Theme.Spaced("APEX"), Theme.Small, b, new RectangleF(420, 404, 120, 16), f);
            using (GraphicsPath strip = new GraphicsPath())
            {
                strip.AddBezier(436, 452, 456, 466, 504, 466, 524, 452);
                Theme.Glow(g, strip, Theme.Cyan, 0.9f);
                using (Pen pen = new Pen(Theme.A(Theme.Cyan, 230), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawPath(pen, strip);
            }

            using (Pen outline = new Pen(Theme.A(Theme.Cyan, 215), 1.6f))
                g.DrawPath(outline, body);

            SideButton(g, forwardRect, tint[(int)Button.Forward], glow[(int)Button.Forward]);
            SideButton(g, backRect, tint[(int)Button.Back], glow[(int)Button.Back]);
        }

        static void Surface(Graphics g, GraphicsPath p, Color tint, float glow)
        {
            if (!tint.IsEmpty)
                using (SolidBrush b = new SolidBrush(Theme.A(tint, 26))) g.FillPath(b, p);
            if (glow > 0)
            {
                Theme.Glow(g, p, Theme.Cyan, glow);
                using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, (int)(120 * glow)))) g.FillPath(b, p);
            }
        }

        static void Wheel(Graphics g, Color tint, float glow)
        {
            using (GraphicsPath well = Theme.Round(wellRect, 16))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(4, 7, 13)))
                g.FillPath(b, well);

            using (GraphicsPath wheel = Theme.Round(wheelRect, 10))
            {
                if (glow > 0) Theme.Glow(g, wheel, Theme.Cyan, glow);
                using (LinearGradientBrush b = new LinearGradientBrush(wheelRect, Color.Black, Color.Black, 0f))
                {
                    ColorBlend blend = new ColorBlend();
                    blend.Colors = new[] { Color.FromArgb(16, 24, 40), Color.FromArgb(58, 80, 112), Color.FromArgb(16, 24, 40) };
                    blend.Positions = new[] { 0f, 0.5f, 1f };
                    b.InterpolationColors = blend;
                    g.FillPath(b, wheel);
                }
                using (Pen rib = new Pen(Color.FromArgb(70, 160, 200, 230), 1f))
                    for (float y = 190; y <= 234; y += 5.5f) g.DrawLine(rib, 474, y, 486, y);
                Color edge = tint.IsEmpty ? Theme.Cyan : tint;
                if (!tint.IsEmpty || glow > 0)
                    using (SolidBrush b = new SolidBrush(Theme.A(glow > 0 ? Theme.Cyan : tint, (int)(40 + 120 * glow)))) g.FillPath(b, wheel);
                using (Pen pen = new Pen(Theme.A(edge, (int)(140 + 115 * glow)), 1.3f)) g.DrawPath(pen, wheel);
            }
        }

        static void Chevron(Graphics g, bool left, Color tint, float glow)
        {
            float x = left ? 458 : 502, d = left ? -6 : 6;
            PointF[] pts = { new PointF(x, 205), new PointF(x + d, 212), new PointF(x, 219) };
            if (glow > 0)
                using (Pen halo = new Pen(Theme.A(Theme.Cyan, (int)(140 * glow)), 7f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLines(halo, pts);
            Color c = glow > 0 ? Theme.Cyan : (tint.IsEmpty ? Theme.Dim : tint);
            using (Pen pen = new Pen(c, 2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, pts);
        }

        static void SideButton(Graphics g, RectangleF r, Color tint, float glow)
        {
            using (GraphicsPath p = Theme.Round(r, 7))
            {
                if (glow > 0) Theme.Glow(g, p, Theme.Cyan, glow);
                using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(54, 74, 106), Color.FromArgb(18, 27, 44), 0f))
                    g.FillPath(b, p);
                if (!tint.IsEmpty)
                    using (SolidBrush b = new SolidBrush(Theme.A(tint, 70))) g.FillPath(b, p);
                if (glow > 0)
                    using (SolidBrush b = new SolidBrush(Theme.A(Theme.Cyan, (int)(150 * glow)))) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.A(tint.IsEmpty ? Theme.Cyan : tint, tint.IsEmpty ? 130 : 240), 1.3f))
                    g.DrawPath(pen, p);
            }
        }
    }

    // The "A" of APEX drawn as a mouse: the rounded front is the top of the A, the button
    // seam is its crossbar, with the scroll wheel inside and a little headset on top.
    static class MouseLetter
    {
        public static void Draw(Graphics g, RectangleF box, Brush fill)
        {
            float stroke = box.Height * 0.15f;   // about the stem weight of the title font
            float half = stroke / 2;
            float left = box.X + half, right = box.Right - half, top = box.Y + half, bottom = box.Bottom;
            float cx = (left + right) / 2, w = right - left, h = bottom - top;

            // Legs run a little past the baseline and are clipped there, so their ends sit flat like the font's.
            float run = stroke * 0.7f, slope = (w * 0.12f) / (h * 0.55f);
            PointF[] leftSide = {
                new PointF(left - run * slope, bottom + run), new PointF(left + w * 0.12f, bottom - h * 0.55f),
                new PointF(cx - w * 0.36f, top), new PointF(cx, top) };
            PointF[] rightSide = {
                new PointF(cx, top), new PointF(cx + w * 0.36f, top),
                new PointF(right - w * 0.12f, bottom - h * 0.55f), new PointF(right + run * slope, bottom + run) };

            float barY = top + h * 0.58f, sag = h * 0.09f;
            PointF barLeft = AtHeight(leftSide, barY);
            PointF barRight = new PointF(2 * cx - barLeft.X, barY);
            float wheelTop = top + half + h * 0.06f;
            RectangleF wheel = new RectangleF(cx - stroke * 0.5f, wheelTop, stroke, barY - wheelTop - h * 0.1f);

            // headset: an ear cup on each shoulder of the A and a band arching over the top
            float cupY = top + h * 0.14f, cupW = stroke * 0.95f, cupH = h * 0.2f;
            float cupX = AtHeight(leftSide, cupY).X - stroke * 0.95f;   // just outside the dome
            RectangleF cupLeft = new RectangleF(cupX - cupW / 2, cupY - cupH / 2, cupW, cupH);
            RectangleF cupRight = new RectangleF(2 * cx - cupX - cupW / 2, cupY - cupH / 2, cupW, cupH);

            using (GraphicsPath body = new GraphicsPath())
            using (GraphicsPath bar = new GraphicsPath())
            using (GraphicsPath band = new GraphicsPath())
            using (GraphicsPath cups = new GraphicsPath())
            using (GraphicsPath wheelPath = Theme.Round(wheel, wheel.Width / 2))
            {
                body.AddBezier(leftSide[0], leftSide[1], leftSide[2], leftSide[3]);
                body.AddBezier(rightSide[0], rightSide[1], rightSide[2], rightSide[3]);
                bar.AddBezier(barLeft, new PointF(cx - w * 0.2f, barY + sag), new PointF(cx + w * 0.2f, barY + sag), barRight);
                band.AddBezier(new PointF(cupLeft.X + cupW / 2, cupLeft.Y + cupW * 0.3f), new PointF(cupLeft.X + cupW * 0.2f, top - h * 0.36f),
                    new PointF(cupRight.Right - cupW * 0.2f, top - h * 0.36f), new PointF(cupRight.X + cupW / 2, cupRight.Y + cupW * 0.3f));
                cups.AddPath(Theme.Round(cupLeft, cupW / 2), false);
                cups.AddPath(Theme.Round(cupRight, cupW / 2), false);

                GraphicsState state = g.Save();
                g.SetClip(new RectangleF(box.X - 40, box.Y - 60, box.Width + 80, box.Height + 60), CombineMode.Intersect);

                // neon halo
                float[] glowWidths = { stroke + 10, stroke + 5 };
                int[] glowAlphas = { 16, 38 };
                for (int i = 0; i < glowWidths.Length; i++)
                    using (Pen glow = new Pen(Theme.A(Theme.Cyan, glowAlphas[i]), glowWidths[i]) { LineJoin = LineJoin.Round })
                    {
                        g.DrawPath(glow, body);
                        g.DrawPath(glow, bar);
                        g.DrawPath(glow, band);
                        g.DrawPath(glow, cups);
                    }

                using (Pen pen = new Pen(fill, stroke) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, body);
                using (Pen pen = new Pen(fill, stroke * 0.8f))
                    g.DrawPath(pen, bar);
                using (Pen seam = new Pen(fill, stroke * 0.3f))
                    g.DrawLine(seam, cx, wheel.Bottom, cx, barY + sag * 0.75f);
                using (Pen gap = new Pen(Theme.Bg0, stroke * 0.45f))   // dark ring so the wheel stands apart
                    g.DrawPath(gap, wheelPath);
                g.FillPath(fill, wheelPath);
                using (Pen headband = new Pen(fill, stroke * 0.42f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawPath(headband, band);
                using (Pen gap = new Pen(Theme.Bg0, stroke * 0.4f))   // dark edge so the cups stand off the A
                    g.DrawPath(gap, cups);
                g.FillPath(fill, cups);
                g.Restore(state);
            }
        }

        // Point on a cubic Bezier that runs bottom-to-top, at the given height.
        static PointF AtHeight(PointF[] p, float y)
        {
            float lo = 0, hi = 1;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) / 2;
                if (At(p, mid).Y > y) lo = mid; else hi = mid;
            }
            return At(p, (lo + hi) / 2);
        }

        static PointF At(PointF[] p, float t)
        {
            float u = 1 - t, a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
            return new PointF(a * p[0].X + b * p[1].X + c * p[2].X + d * p[3].X,
                              a * p[0].Y + b * p[1].Y + c * p[2].Y + d * p[3].Y);
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Color.FromArgb(0, 150, 170); } }
        public override Color MenuItemBorder { get { return Theme.Hover; } }
        public override Color MenuItemSelected { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Hover; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color SeparatorDark { get { return Color.FromArgb(34, 50, 72); } }
        public override Color SeparatorLight { get { return Theme.Panel; } }
        public override Color CheckBackground { get { return Theme.Panel; } }
        public override Color CheckSelectedBackground { get { return Theme.Hover; } }
        public override Color CheckPressedBackground { get { return Theme.Hover; } }
    }

    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Theme.Cyan, Math.Max(1.5f, r.Height / 8f)))
                e.Graphics.DrawLines(pen, new[] {
                    new PointF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.55f),
                    new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.75f),
                    new PointF(r.Left + r.Width * 0.8f, r.Top + r.Height * 0.3f) });
        }
    }

    // The drop-down list of actions that opens under a button's card.
    class ActionPicker : ToolStripDropDown
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        readonly ListBox list = new ListBox();
        readonly Font tagFont;
        int hot = -1;

        public event Action<ActionDef> Picked;

        public ActionPicker(int width, float scale, ActionDef current)
        {
            Renderer = new DarkRenderer();
            DropShadowEnabled = false;
            Padding = Padding.Empty;

            list.BorderStyle = BorderStyle.None;
            list.Font = new Font(Theme.Body, 14f * scale, GraphicsUnit.Pixel);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = (int)Math.Round(30 * scale);
            list.IntegralHeight = false;
            list.BackColor = Theme.Panel;
            list.ForeColor = Theme.Text;
            tagFont = new Font(Theme.Display, 10f * scale, GraphicsUnit.Pixel);

            foreach (ActionDef a in Actions.All) list.Items.Add(a);
            int selected = current.Id.StartsWith("custom") ? Actions.All.Count - 1 : Actions.All.IndexOf(current);
            list.SelectedIndex = Math.Max(0, selected);
            list.Size = new Size(width - 2, Math.Min(list.Items.Count, 12) * list.ItemHeight);

            list.HandleCreated += delegate { SetWindowTheme(list.Handle, "DarkMode_Explorer", null); };
            list.DrawItem += DrawItem;
            list.MouseMove += delegate(object s, MouseEventArgs e) { SetHot(list.IndexFromPoint(e.Location)); };
            list.MouseLeave += delegate { SetHot(-1); };
            list.MouseClick += delegate(object s, MouseEventArgs e) { Commit(list.IndexFromPoint(e.Location)); };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; Commit(list.SelectedIndex); }
            };

            ToolStripControlHost host = new ToolStripControlHost(list);
            host.AutoSize = false;
            host.Size = list.Size;
            host.Margin = new Padding(1);
            host.Padding = Padding.Empty;
            Items.Add(host);

            Opened += delegate
            {
                list.TopIndex = Math.Max(0, list.SelectedIndex - 5);
                list.Focus();
            };
        }

        void SetHot(int index)
        {
            if (index == hot) return;
            hot = index;
            list.Invalidate();
        }

        void Commit(int index)
        {
            if (index < 0 || index >= list.Items.Count) return;
            ActionDef chosen = (ActionDef)list.Items[index];
            Close(ToolStripDropDownCloseReason.ItemClicked);
            if (Picked != null) Picked(chosen);
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            ActionDef a = (ActionDef)list.Items[e.Index];
            bool selected = e.Index == list.SelectedIndex;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush b = new SolidBrush(e.Index == hot ? Theme.Hover : Theme.Panel))
                g.FillRectangle(b, e.Bounds);
            if (selected)
                using (SolidBrush b = new SolidBrush(Theme.Cyan))
                    g.FillRectangle(b, e.Bounds.X, e.Bounds.Y + e.Bounds.Height / 4, Math.Max(2, e.Bounds.Height / 10), e.Bounds.Height / 2);

            int pad = e.Bounds.Height / 2;
            Rectangle text = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, e.Bounds.Width - pad * 2, e.Bounds.Height);
            Color color = selected ? Theme.Cyan : (a.Kind == Kind.Default ? Theme.Dim : Theme.Text);
            TextRenderer.DrawText(g, a.Label, list.Font, text, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (a.Group.Length > 0)
                TextRenderer.DrawText(g, a.Group, tagFont, text, a.Group == "CUSTOM" ? Theme.Violet : Theme.Idle,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tagFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
