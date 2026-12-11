// Switches profile automatically when a chosen program comes to the front, and back when it leaves.
// Also the dialog for choosing those programs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ApexHub
{
    static class ProcessInfo
    {
        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        // Works for most programs, including many running as administrator (limited query access).
        public static string ExePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }

    public partial class MainForm
    {
        delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")]
        static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);

        static readonly int SelfPid = Process.GetCurrentProcess().Id;
        bool autoSwitch = true;
        Profile returnTo;          // profile to go back to after an automatic switch
        WinEventProc foregroundProc;   // kept in a field so it is not garbage collected
        IntPtr foregroundHook;

        void StartAutoSwitch()
        {
            foregroundProc = OnForeground;
            foregroundHook = SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, foregroundProc, 0, 0, 0);   // foreground changes, out of context
        }

        void StopAutoSwitch()
        {
            if (foregroundHook != IntPtr.Zero) UnhookWinEvent(foregroundHook);
            foregroundHook = IntPtr.Zero;
        }

        void OnForeground(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (!autoSwitch || hwnd == IntPtr.Zero) return;
            int pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == SelfPid) return;   // our own window or pop-ups
            string path = ProcessInfo.ExePath(pid);
            if (path != null) ForegroundApp(Path.GetFileName(path));
        }

        // Exposed separately so it can be tested without real windows.
        void ForegroundApp(string exe)
        {
            if (!autoSwitch) return;
            Profile target = ProfileForApp(exe);
            if (target != null)
            {
                if (target == profile) return;
                if (returnTo == null) returnTo = profile;
                ApplyProfile(target, false);   // no pop-up: it could disturb a full-screen game
            }
            else if (returnTo != null)
            {
                Profile back = returnTo;
                returnTo = null;
                if (allProfiles.Contains(back)) ApplyProfile(back, false);
            }
        }

        Profile ProfileForApp(string exe)
        {
            foreach (Profile p in allProfiles)
                foreach (string app in p.Apps)
                    if (string.Equals(app, exe, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        void EditApps(Profile p)
        {
            using (AppsDialog d = new AppsDialog(p, allProfiles))
                d.ShowDialog(this);
            Save();
            Invalidate();
        }
    }

    // Lists the programs that open a profile, with Add running app / Browse / Remove.
    class AppsDialog : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        readonly Profile profile;
        readonly List<Profile> all;
        readonly ListBox list = new ListBox();
        readonly Label status = new Label();
        readonly ContextMenuStrip running = new ContextMenuStrip();

        public AppsDialog(Profile profile, List<Profile> all)
        {
            this.profile = profile;
            this.all = all;
            Text = "Apps that open “" + profile.Name + "”";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Bg1;
            ForeColor = Theme.Text;
            ClientSize = new Size(440, 340);

            Label prompt = new Label();
            prompt.Text = "When one of these programs is in front, Apex switches to “" + profile.Name
                + "”. When you leave it, the profile you were using comes back.";
            prompt.Location = new Point(18, 14);
            prompt.Size = new Size(404, 66);
            prompt.ForeColor = Theme.Dim;

            list.Location = new Point(18, 86);
            list.Size = new Size(262, 196);
            list.BorderStyle = BorderStyle.FixedSingle;
            list.BackColor = Theme.Panel;
            list.ForeColor = Theme.Text;
            list.IntegralHeight = false;
            foreach (string app in profile.Apps) list.Items.Add(app);

            System.Windows.Forms.Button add = MakeButton("Running apps…", 86);
            System.Windows.Forms.Button browse = MakeButton("Browse…", 126);
            System.Windows.Forms.Button remove = MakeButton("Remove", 166);
            System.Windows.Forms.Button done = MakeButton("Done", 250);
            done.BackColor = Color.FromArgb(0, 84, 104);
            done.FlatAppearance.BorderColor = Theme.Cyan;
            done.DialogResult = DialogResult.OK;
            AcceptButton = done;
            CancelButton = done;

            status.Location = new Point(18, 292);
            status.Size = new Size(404, 40);
            status.ForeColor = Theme.Cyan;

            running.Renderer = new DarkRenderer();
            add.Click += delegate { ShowRunning(add); };
            browse.Click += delegate { Browse(); };
            remove.Click += delegate
            {
                if (list.SelectedItem == null) return;
                profile.Apps.Remove((string)list.SelectedItem);
                list.Items.Remove(list.SelectedItem);
            };
            Controls.AddRange(new Control[] { prompt, list, add, browse, remove, done, status });
        }

        System.Windows.Forms.Button MakeButton(string text, int y)
        {
            System.Windows.Forms.Button b = new System.Windows.Forms.Button();
            b.Text = text;
            b.Location = new Point(290, y);
            b.Size = new Size(132, 32);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Panel;
            b.ForeColor = Theme.Text;
            b.FlatAppearance.BorderColor = Theme.Idle;
            b.Cursor = Cursors.Hand;
            return b;
        }

        void Add(string exe)
        {
            exe = Path.GetFileName(exe);
            if (exe.Length == 0) return;
            foreach (string app in profile.Apps)
                if (string.Equals(app, exe, StringComparison.OrdinalIgnoreCase)) { status.Text = exe + " is already in the list."; return; }
            string moved = null;
            foreach (Profile other in all)
                if (other != profile && other.Apps.RemoveAll(delegate(string a) { return string.Equals(a, exe, StringComparison.OrdinalIgnoreCase); }) > 0)
                    moved = other.Name;
            profile.Apps.Add(exe);
            list.Items.Add(exe);
            status.Text = moved == null ? "Added " + exe + "." : "Added " + exe + " (moved from “" + moved + "”).";
        }

        // A menu of programs that currently have a window open.
        void ShowRunning(Control under)
        {
            running.Items.Clear();
            SortedDictionary<string, ToolStripMenuItem> items = new SortedDictionary<string, ToolStripMenuItem>(StringComparer.CurrentCultureIgnoreCase);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == self || p.MainWindowHandle == IntPtr.Zero) continue;
                    string path = ProcessInfo.ExePath(p.Id);
                    if (path == null || !seen.Add(Path.GetFileName(path))) continue;
                    string exe = Path.GetFileName(path), label = exe;
                    try
                    {
                        string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                        if (!string.IsNullOrEmpty(d) && d.Trim().Length > 0) label = d.Trim() + "  (" + exe + ")";
                    }
                    catch (FileNotFoundException) { }
                    Image icon = null;
                    try { using (Icon i = Icon.ExtractAssociatedIcon(path)) icon = i.ToBitmap(); }
                    catch (ArgumentException) { }
                    catch (FileNotFoundException) { }
                    string chosen = exe;
                    items[label] = new ToolStripMenuItem(label, icon, delegate { Add(chosen); });
                }
                catch (InvalidOperationException) { }   // the process ended while we looked
                finally { p.Dispose(); }
            }
            foreach (ToolStripMenuItem item in items.Values) running.Items.Add(item);
            if (running.Items.Count == 0) running.Items.Add("No programs with windows found").Enabled = false;
            running.Show(under, new Point(0, under.Height));
        }

        void Browse()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Choose a program";
                d.Filter = "Programs (*.exe)|*.exe";
                if (d.ShowDialog(this) == DialogResult.OK) Add(d.FileName);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1, caption = Theme.Bg1.R | (Theme.Bg1.G << 8) | (Theme.Bg1.B << 16);
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            DwmSetWindowAttribute(Handle, 35, ref caption, 4);
        }
    }
}
