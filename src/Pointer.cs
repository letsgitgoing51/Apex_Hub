// Windows pointer settings, the sensitivity pop-up, and details about connected mice.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace ApexHub
{
    // Windows' own pointer speed (1-20, default 10) and "Enhance pointer precision" (acceleration).
    static class PointerSettings
    {
        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint flags);
        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint action, uint param, [In, Out] int[] value, uint flags);

        const uint SpiGetMouse = 0x0003, SpiSetMouse = 0x0004, SpiGetSpeed = 0x0070, SpiSetSpeed = 0x0071;
        const uint Persist = 0x01 | 0x02;   // save to the user profile and tell other programs

        public static int Speed
        {
            get
            {
                int v = 10;
                SystemParametersInfo(SpiGetSpeed, 0, ref v, 0);
                return Clamp(v);
            }
        }

        // persist is false while a slider is being dragged and true once the value is final.
        public static void SetSpeed(int speed, bool persist)
        {
            SystemParametersInfo(SpiSetSpeed, 0, new IntPtr(Clamp(speed)), persist ? Persist : 0);
        }

        public static bool Precision
        {
            get
            {
                int[] v = new int[3];
                SystemParametersInfo(SpiGetMouse, 0, v, 0);
                return v[2] != 0;
            }
            set
            {
                // Windows' own values: thresholds 6 and 10 with acceleration on, all zero with it off.
                int[] v = value ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
                SystemParametersInfo(SpiSetMouse, 0, v, Persist);
            }
        }

        // How far the pointer moves for each unit of mouse movement at each speed step.
        static readonly float[] multipliers = {
            0.03125f, 0.0625f, 0.125f, 0.25f, 0.375f, 0.5f, 0.625f, 0.75f, 0.875f, 1f,
            1.25f, 1.5f, 1.75f, 2f, 2.25f, 2.5f, 2.75f, 3f, 3.25f, 3.5f };

        public static string Multiplier(int speed)
        {
            return "×" + multipliers[Clamp(speed) - 1].ToString("0.00", CultureInfo.InvariantCulture);
        }

        public static int Clamp(int speed) { return Math.Max(1, Math.Min(20, speed)); }
    }

    // A small pop-up near the bottom of the screen, shown when a button switches sensitivity profile.
    class Osd : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        const float W = 320, H = 66;
        readonly System.Windows.Forms.Timer hideTimer = new System.Windows.Forms.Timer();
        readonly float scale;
        string title = "", value = "";

        public Osd(float scale)
        {
            this.scale = scale;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Panel;
            DoubleBuffered = true;
            Size = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
            hideTimer.Interval = 1500;
            hideTimer.Tick += delegate { hideTimer.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;   // no activation, tool window, click-through, always on top
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2, border = Theme.Cyan.R | (Theme.Cyan.G << 8) | (Theme.Cyan.B << 16);
            DwmSetWindowAttribute(Handle, 33, ref round, 4);    // rounded corners on Windows 11
            DwmSetWindowAttribute(Handle, 34, ref border, 4);   // cyan border
        }

        public void Flash(string title, string value)
        {
            this.title = title;
            this.value = value;
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(work.Left + (work.Width - Width) / 2, work.Bottom - Height - (int)(56 * scale));
            if (!Visible) Show();
            Invalidate();
            hideTimer.Stop();
            hideTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale, scale);
            using (SolidBrush bar = new SolidBrush(Theme.Cyan))
                g.FillRectangle(bar, 0, 16, 3, H - 32);
            using (StringFormat f = Theme.Format(StringAlignment.Near))
            using (SolidBrush t = new SolidBrush(Theme.A(Theme.Cyan, 200)))
            using (SolidBrush v = new SolidBrush(Theme.Text))
            {
                g.DrawString(Theme.Spaced(title), Theme.Label, t, new RectangleF(20, 10, W - 40, 18), f);
                g.DrawString(value, Theme.Readout, v, new RectangleF(20, 30, W - 40, 26), f);
            }
        }
    }

    class MouseDevice
    {
        public IntPtr Handle;
        public string Path = "", Name = "", Maker = "", Connection = "Unknown";
        public int VendorId = -1, ProductId = -1, Buttons;
        public bool HorizontalWheel;
        public bool IsReal { get { return VendorId >= 0; } }
    }

    // Reads what Windows knows about each mouse: name, maker, IDs, connection and buttons.
    static class MouseDevices
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICELIST { public IntPtr hDevice; public uint dwType; }

        [StructLayout(LayoutKind.Explicit, Size = 32)]
        struct RID_DEVICE_INFO
        {
            [FieldOffset(0)] public uint cbSize;
            [FieldOffset(4)] public uint dwType;
            [FieldOffset(8)] public uint dwId;
            [FieldOffset(12)] public uint dwNumberOfButtons;
            [FieldOffset(16)] public uint dwSampleRate;
            [FieldOffset(20)] public int fHasHorizontalWheel;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [DllImport("user32.dll")]
        static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[] list, ref uint count, uint size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder data, ref uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, ref RID_DEVICE_INFO data, ref uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("hid.dll")]
        static extern bool HidD_GetAttributes(SafeFileHandle device, ref HIDD_ATTRIBUTES attributes);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetProductString(SafeFileHandle device, StringBuilder buffer, int bytes);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetManufacturerString(SafeFileHandle device, StringBuilder buffer, int bytes);

        const uint DeviceName = 0x20000007, DeviceInfo = 0x2000000b;

        public static List<MouseDevice> List()
        {
            List<MouseDevice> result = new List<MouseDevice>();
            uint count = 0, size = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
            GetRawInputDeviceList(null, ref count, size);
            if (count == 0) return result;
            RAWINPUTDEVICELIST[] list = new RAWINPUTDEVICELIST[count];
            if (GetRawInputDeviceList(list, ref count, size) == uint.MaxValue) return result;
            for (int i = 0; i < count; i++)
                if (list[i].dwType == 0) result.Add(Describe(list[i].hDevice));   // 0 = mouse
            return result;
        }

        public static MouseDevice Describe(IntPtr handle)
        {
            MouseDevice m = new MouseDevice();
            m.Handle = handle;

            uint chars = 0;
            GetRawInputDeviceInfo(handle, DeviceName, null, ref chars);
            if (chars > 0)
            {
                StringBuilder sb = new StringBuilder((int)chars + 1);
                if (GetRawInputDeviceInfo(handle, DeviceName, sb, ref chars) != uint.MaxValue) m.Path = sb.ToString();
            }

            RID_DEVICE_INFO info = new RID_DEVICE_INFO();
            info.cbSize = 32;
            uint infoSize = 32;
            if (GetRawInputDeviceInfo(handle, DeviceInfo, ref info, ref infoSize) != uint.MaxValue)
            {
                m.Buttons = (int)info.dwNumberOfButtons;
                m.HorizontalWheel = info.fHasHorizontalWheel != 0;
            }

            string path = m.Path.ToUpperInvariant();
            if (path.Contains("{00001812")) m.Connection = "Bluetooth LE";
            else if (path.Contains("{00001124")) m.Connection = "Bluetooth";
            else if (path.Contains("RDP_MOU") || path.Contains("TERMINPUT")) m.Connection = "Remote desktop";
            else if (!path.Contains("VID_") && (path.Contains("HID#") || path.Contains("ACPI#"))) m.Connection = "Built-in";   // laptop touchpads and pointing sticks
            else if (path.Contains("VID_")) m.Connection = "USB";
            else if (path.Length > 0) m.Connection = "Other";

            // IDs from the device path, replaced below by the device's own answer when it gives one
            Match vid = Regex.Match(path, @"VID[_&]([0-9A-F]{4,8})"), pid = Regex.Match(path, @"PID[_&]([0-9A-F]{4})");
            if (vid.Success) m.VendorId = Convert.ToInt32(vid.Groups[1].Value.Substring(vid.Groups[1].Value.Length - 4), 16);
            if (pid.Success) m.ProductId = Convert.ToInt32(pid.Groups[1].Value, 16);

            if (m.Path.Length > 0)
            {
                // access 0 is enough to ask for names and IDs, even though Windows owns the mouse
                using (SafeFileHandle h = CreateFile(m.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (!h.IsInvalid)
                    {
                        HIDD_ATTRIBUTES a = new HIDD_ATTRIBUTES();
                        a.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                        if (HidD_GetAttributes(h, ref a)) { m.VendorId = a.VendorID; m.ProductId = a.ProductID; }
                        StringBuilder sb = new StringBuilder(128);
                        if (HidD_GetProductString(h, sb, sb.Capacity * 2)) m.Name = sb.ToString().Trim();
                        sb = new StringBuilder(128);
                        if (HidD_GetManufacturerString(h, sb, sb.Capacity * 2)) m.Maker = sb.ToString().Trim();
                    }
                }
            }
            // Some devices repeat their name as the maker, and built-in touchpads report Windows' driver ("Microsoft").
            string known = VendorName(m.VendorId);
            if (m.Maker.Length == 0 || m.Maker == m.Name || (m.Maker == "Microsoft" && m.VendorId != 0x045E && known.Length > 0))
                m.Maker = known;
            if (m.Name.Length == 0) m.Name = m.Connection == "Remote desktop" ? "Remote desktop mouse" : "HID-compliant mouse";
            if (m.Name == "HIDI2C Device") m.Name = "Built-in touchpad";
            return m;
        }

        static string VendorName(int id)
        {
            switch (id)
            {
                case 0x046D: return "Logitech";
                case 0x1532: return "Razer";
                case 0x1038: return "SteelSeries";
                case 0x1B1C: return "Corsair";
                case 0x045E: return "Microsoft";
                case 0x03F0: return "HP";
                case 0x0951: return "Kingston / HyperX";
                case 0x413C: return "Dell";
                case 0x17EF: return "Lenovo";
                case 0x0B05: return "ASUS";
                case 0x05AC: return "Apple";
                case 0x093A: return "PixArt";
                case 0x06CB: return "Synaptics";
                case 0x04F3: return "Elan";
                case 0x258A: return "Sino Wealth";
                default: return "";
            }
        }
    }
}
