// Saved profiles: each holds button mappings, the three sensitivity stages and pointer precision.
// Also the settings file and the small dialog used to name a profile.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ApexHub
{
    class Profile
    {
        public string Name;
        public Dictionary<Button, ActionDef> Map = new Dictionary<Button, ActionDef>();
        public int[] Speeds = { 7, 10, 14 };   // Windows pointer speed (1-20) for each stage
        public int Stage = 1;                  // index of the stage in use
        public bool Precision = true;
        public bool SpeedsSet;                 // false until the stages have real values
        public string OutputId = "", InputId = "";   // audio devices to use ("" = leave as they are)
        public List<string> Apps = new List<string>();   // programs that switch to this profile

        public Profile(string name) { Name = name; }

        public Profile Copy(string name)
        {
            Profile p = new Profile(name);
            p.Map = new Dictionary<Button, ActionDef>(Map);
            p.Speeds = (int[])Speeds.Clone();
            p.Stage = Stage;
            p.Precision = Precision;
            p.SpeedsSet = SpeedsSet;
            p.OutputId = OutputId;
            p.InputId = InputId;
            return p;   // app rules are not copied: one app can only open one profile
        }
    }

    public partial class MainForm
    {
        readonly List<Profile> allProfiles = new List<Profile>();
        readonly ContextMenuStrip profileMenu = new ContextMenuStrip();
        Profile profile = new Profile("Default");   // the profile in use

        // Settings file layout:
        //   [General]            Enabled=1, ActiveProfile=Work
        //   [Profile:Work]       Back=paste, ..., Speed1=7, Speed2=10, Speed3=14, Stage=2, Precision=1
        // Files from older versions (no sections) become a single "Default" profile.
        void LoadSettings()
        {
            // settings files from the app's earlier names
            foreach (string oldName in new[] { "apex-mouse-mapper.ini", "mouse-remapper.ini" })
            {
                string old = Path.Combine(Application.StartupPath, oldName);
                try { if (!File.Exists(configPath) && File.Exists(old)) File.Move(old, configPath); }
                catch (IOException) { }
            }

            string activeName = null;
            bool seeded = false;
            Profile section = null, legacy = null;
            bool general = false;
            if (File.Exists(configPath))
            {
                foreach (string raw in File.ReadAllLines(configPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        general = line == "[General]";
                        section = null;
                        if (line.StartsWith("[Profile:") && line.Length > 10)
                        {
                            section = new Profile(line.Substring(9, line.Length - 10));
                            allProfiles.Add(section);
                        }
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq), value = line.Substring(eq + 1);

                    if (key == "Enabled" && section == null) { engine.Enabled = value != "0"; continue; }
                    if (general)
                    {
                        if (key == "ActiveProfile") activeName = value;
                        else if (key == "Seeded") seeded = value == "1";
                        else if (key == "AutoSwitch") autoSwitch = value != "0";
                        continue;
                    }
                    Profile target = section;
                    if (target == null)   // older single-profile file
                    {
                        if (legacy == null) { legacy = new Profile("Default"); allProfiles.Add(legacy); }
                        target = legacy;
                        if (key.Length == 8 && key.StartsWith("Profile")) key = "Speed" + key[7];   // old name for a stage
                        else if (key == "ActiveProfile") key = "Stage";
                    }
                    ApplySetting(target, key, value);
                }
            }
            if (allProfiles.Count == 0) allProfiles.Add(profile);
            if (!seeded) SeedProfiles();
            profile = allProfiles[0];
            foreach (Profile p in allProfiles) if (p.Name == activeName) profile = p;
            engine.Map = profile.Map;
        }

        // First run (or first run after updating): start with Default, Work and Gaming.
        // They begin as copies of Default; deleting one later does not bring it back.
        void SeedProfiles()
        {
            foreach (string name in StarterProfiles)
                if (!HasProfile(name))
                    allProfiles.Add(name == "Default" ? new Profile(name) : allProfiles[0].Copy(name));
            needsSave = true;
        }

        static readonly string[] StarterProfiles = { "Default", "Work", "Gaming" };
        bool needsSave;

        bool HasProfile(string name)
        {
            foreach (Profile p in allProfiles) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void ApplySetting(Profile p, string key, string value)
        {
            int n;
            bool number = int.TryParse(value, out n);
            if (Enum.IsDefined(typeof(Button), key))
                p.Map[(Button)Enum.Parse(typeof(Button), key)] = Actions.Parse(value);
            else if (number && key.Length == 6 && key.StartsWith("Speed") && key[5] >= '1' && key[5] <= '3')
            {
                p.Speeds[key[5] - '1'] = PointerSettings.Clamp(n);
                p.SpeedsSet = true;
            }
            else if (number && key == "Stage" && n >= 1 && n <= 3) p.Stage = n - 1;
            else if (key == "Precision") p.Precision = value != "0";
            else if (key == "Output") p.OutputId = value;
            else if (key == "Input") p.InputId = value;
            else if (key == "Apps")
                foreach (string app in value.Split('|')) if (app.Trim().Length > 0) p.Apps.Add(app.Trim());
        }

        void Save()
        {
            List<string> lines = new List<string>();
            lines.Add("[General]");
            lines.Add("Enabled=" + (engine.Enabled ? "1" : "0"));
            lines.Add("ActiveProfile=" + profile.Name);
            lines.Add("Seeded=1");
            lines.Add("AutoSwitch=" + (autoSwitch ? "1" : "0"));
            foreach (Profile p in allProfiles)
            {
                lines.Add("");
                lines.Add("[Profile:" + p.Name + "]");
                foreach (KeyValuePair<Button, ActionDef> m in p.Map) lines.Add(m.Key + "=" + m.Value.Id);
                for (int i = 0; i < p.Speeds.Length; i++) lines.Add("Speed" + (i + 1) + "=" + p.Speeds[i]);
                lines.Add("Stage=" + (p.Stage + 1));
                lines.Add("Precision=" + (p.Precision ? "1" : "0"));
                if (p.OutputId.Length > 0) lines.Add("Output=" + p.OutputId);
                if (p.InputId.Length > 0) lines.Add("Input=" + p.InputId);
                if (p.Apps.Count > 0) lines.Add("Apps=" + string.Join("|", p.Apps.ToArray()));
            }
            try
            {
                File.WriteAllLines(configPath, lines.ToArray());
                notice = null;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                notice = "COULD NOT SAVE SETTINGS: " + ex.Message;
            }
        }

        // A switch the user asked for: it also ends any automatic switch.
        void SwitchProfile(Profile p)
        {
            returnTo = null;
            ApplyProfile(p, true);
        }

        // Puts a profile's buttons, speed, precision and audio devices into effect.
        void ApplyProfile(Profile p, bool announce)
        {
            if (p == profile) return;
            engine.ReleaseAll();   // let go of anything the old mappings were holding down
            capturing = -1;
            if (picker != null) picker.Close();
            profile = p;
            engine.Map = p.Map;
            if (!p.SpeedsSet)
            {
                int current = PointerSettings.Speed;
                p.Speeds = new[] { PointerSettings.Clamp(current - 3), current, PointerSettings.Clamp(current + 4) };
                p.Stage = 1;
                p.SpeedsSet = true;
            }
            PointerSettings.SetSpeed(p.Speeds[p.Stage], true);
            if (PointerSettings.Precision != p.Precision) PointerSettings.Precision = p.Precision;
            ApplyProfileAudio(p);
            tray.Text = AppName + " · " + p.Name;
            Save();
            Invalidate();
            if (announce) osd.Flash("PROFILE", p.Name);
        }

        void ShowProfileMenu()
        {
            profileMenu.Renderer = new DarkRenderer();
            profileMenu.Items.Clear();
            AddProfileItems(profileMenu.Items);
            profileMenu.Items.Add(new ToolStripSeparator());
            profileMenu.Items.Add("New profile…", null, delegate { NewProfile(); });
            profileMenu.Items.Add("Rename “" + profile.Name + "”…", null, delegate { RenameProfile(); });
            ToolStripItem delete = profileMenu.Items.Add("Delete “" + profile.Name + "”", null, delegate { DeleteProfile(); });
            delete.Enabled = allProfiles.Count > 1;
            profileMenu.Items.Add(new ToolStripSeparator());
            string count = profile.Apps.Count == 0 ? "" : " (" + profile.Apps.Count + ")";
            profileMenu.Items.Add("Apps that open “" + profile.Name + "”" + count + "…", null, delegate { EditApps(profile); });
            ToolStripMenuItem auto = new ToolStripMenuItem("Switch profiles automatically", null, delegate
            {
                autoSwitch = !autoSwitch;
                returnTo = null;
                Save();
            });
            auto.Checked = autoSwitch;
            profileMenu.Items.Add(auto);
            profileMenu.Show(this, new Point((int)Math.Round(PillRect.X * scale), (int)Math.Round((PillRect.Bottom + 6) * scale)));
        }

        void AddProfileItems(ToolStripItemCollection items)
        {
            foreach (Profile p in allProfiles)
            {
                Profile target = p;
                ToolStripMenuItem item = new ToolStripMenuItem(p.Name, null, delegate { SwitchProfile(target); });
                item.Checked = p == profile;
                items.Add(item);
            }
        }

        void NewProfile()
        {
            string suggestion = "Profile " + (allProfiles.Count + 1);
            foreach (string idea in new[] { "Work", "Gaming", "Office", "Design" })
                if (CheckName(idea, null) == null) { suggestion = idea; break; }
            string name = AskName("New profile",
                "Name the new profile. It starts as a copy of “" + profile.Name + "”, so change only what you need.",
                suggestion, null);
            if (name == null) return;
            Profile p = profile.Copy(name);
            allProfiles.Add(p);
            SwitchProfile(p);
        }

        void RenameProfile()
        {
            string name = AskName("Rename profile", "New name for “" + profile.Name + "”:", profile.Name, profile);
            if (name == null) return;
            profile.Name = name;
            tray.Text = AppName + " · " + name;
            Save();
            Invalidate();
        }

        void DeleteProfile()
        {
            if (allProfiles.Count < 2) return;
            if (MessageBox.Show(this, "Delete the profile “" + profile.Name + "”? Its button and sensitivity settings will be lost.",
                AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            int index = allProfiles.IndexOf(profile);
            allProfiles.Remove(profile);
            if (returnTo != null && !allProfiles.Contains(returnTo)) returnTo = null;
            SwitchProfile(allProfiles[Math.Max(0, index - 1)]);
        }

        string AskName(string title, string prompt, string initial, Profile except)
        {
            using (NameDialog d = new NameDialog(title, prompt, initial, delegate(string name) { return CheckName(name, except); }))
                return d.ShowDialog(this) == DialogResult.OK ? d.Value : null;
        }

        string CheckName(string name, Profile except)
        {
            if (name.Length == 0) return "Enter a name.";
            if (name.Length > 24) return "Use 24 characters or fewer.";
            if (name.IndexOfAny(new[] { '[', ']', '=' }) >= 0) return "Names can't contain [ ] or =.";
            foreach (Profile p in allProfiles)
                if (p != except && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return "There's already a profile with that name.";
            return null;
        }
    }

    // Small dark dialog that asks for a profile name.
    class NameDialog : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        readonly TextBox box = new TextBox();
        readonly Label error = new Label();

        public string Value { get { return box.Text.Trim(); } }

        public NameDialog(string title, string prompt, string initial, Func<string, string> check)
        {
            Text = title;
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
            ClientSize = new Size(380, 172);

            Label label = new Label();
            label.Text = prompt;
            label.Location = new Point(18, 14);
            label.Size = new Size(344, 42);
            label.ForeColor = Theme.Dim;

            box.Text = initial;
            box.Location = new Point(18, 60);
            box.Width = 344;
            box.MaxLength = 24;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = Theme.Panel;
            box.ForeColor = Theme.Text;

            error.Location = new Point(18, 92);
            error.Size = new Size(344, 22);
            error.ForeColor = Theme.Magenta;

            System.Windows.Forms.Button ok = MakeButton("OK", 186, true);
            System.Windows.Forms.Button cancel = MakeButton("Cancel", 278, false);
            ok.Click += delegate
            {
                string problem = check(Value);
                if (problem == null) { DialogResult = DialogResult.OK; Close(); }
                else { error.Text = problem; box.Focus(); }
            };
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { label, box, error, ok, cancel });
        }

        static System.Windows.Forms.Button MakeButton(string text, int x, bool primary)
        {
            System.Windows.Forms.Button b = new System.Windows.Forms.Button();
            b.Text = text;
            b.Location = new Point(x, 124);
            b.Size = new Size(84, 32);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = primary ? Color.FromArgb(0, 84, 104) : Theme.Panel;
            b.ForeColor = Theme.Text;
            b.FlatAppearance.BorderColor = primary ? Theme.Cyan : Theme.Idle;
            b.Cursor = Cursors.Hand;
            return b;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1, caption = Theme.Bg1.R | (Theme.Bg1.G << 8) | (Theme.Bg1.B << 16);
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            DwmSetWindowAttribute(Handle, 35, ref caption, 4);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.SelectAll();
            box.Focus();
        }
    }
}
