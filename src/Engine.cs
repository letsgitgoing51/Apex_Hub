// Remapping logic: which button was pressed and what it should do instead.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ApexHub
{
    public enum Button { Right, Middle, Back, Forward, TiltLeft, TiltRight }

    public enum Kind { Default, Disabled, Click, Keys, NextStage, MicMute, PushToTalk, NextOutput }

    public class ActionDef
    {
        public string Id;
        public string Label;
        public string Group = "";   // short category tag shown in the picker list
        public Kind Kind;
        public Button Click;     // for Kind.Click (Right or Middle; ignored when LeftClick)
        public bool LeftClick;
        public Keys[] Keys;      // for Kind.Keys, pressed in order and released in reverse

        public override string ToString() { return Label; }
    }

    public static class Actions
    {
        public static readonly List<ActionDef> All = Build();

        static List<ActionDef> Build()
        {
            List<ActionDef> list = new List<ActionDef>();
            list.Add(new ActionDef { Id = "default", Label = "Normal (unchanged)", Kind = Kind.Default });
            list.Add(new ActionDef { Id = "disabled", Label = "Disabled (do nothing)", Kind = Kind.Disabled });
            list.Add(new ActionDef { Id = "leftclick", Label = "Left click", Group = "MOUSE", Kind = Kind.Click, LeftClick = true });
            list.Add(new ActionDef { Id = "rightclick", Label = "Right click", Group = "MOUSE", Kind = Kind.Click, Click = Button.Right });
            list.Add(new ActionDef { Id = "middleclick", Label = "Middle click", Group = "MOUSE", Kind = Kind.Click, Click = Button.Middle });
            list.Add(new ActionDef { Id = "nextprofile", Label = "Next sensitivity stage", Group = "SPEED", Kind = Kind.NextStage });
            list.Add(new ActionDef { Id = "micmute", Label = "Mute / unmute microphone", Group = "AUDIO", Kind = Kind.MicMute });
            list.Add(new ActionDef { Id = "pushtotalk", Label = "Push to talk (hold)", Group = "AUDIO", Kind = Kind.PushToTalk });
            list.Add(new ActionDef { Id = "nextoutput", Label = "Next audio output", Group = "AUDIO", Kind = Kind.NextOutput });
            Add(list, "EDIT", "copy", "Copy (Ctrl+C)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.C);
            Add(list, "EDIT", "paste", "Paste (Ctrl+V)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.V);
            Add(list, "EDIT", "cut", "Cut (Ctrl+X)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.X);
            Add(list, "EDIT", "undo", "Undo (Ctrl+Z)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.Z);
            Add(list, "EDIT", "redo", "Redo (Ctrl+Y)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.Y);
            Add(list, "EDIT", "save", "Save (Ctrl+S)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.S);
            Add(list, "KEY", "enter", "Enter", System.Windows.Forms.Keys.Enter);
            Add(list, "KEY", "escape", "Escape", System.Windows.Forms.Keys.Escape);
            Add(list, "KEY", "delete", "Delete", System.Windows.Forms.Keys.Delete);
            Add(list, "WEB", "back", "Browser back", System.Windows.Forms.Keys.BrowserBack);
            Add(list, "WEB", "forward", "Browser forward", System.Windows.Forms.Keys.BrowserForward);
            Add(list, "WEB", "newtab", "New tab (Ctrl+T)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.T);
            Add(list, "WEB", "closetab", "Close tab (Ctrl+W)", System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.W);
            Add(list, "WINDOWS", "switchwindow", "Switch window (Alt+Tab)", System.Windows.Forms.Keys.Menu, System.Windows.Forms.Keys.Tab);
            Add(list, "WINDOWS", "taskview", "Task view (Win+Tab)", System.Windows.Forms.Keys.LWin, System.Windows.Forms.Keys.Tab);
            Add(list, "WINDOWS", "desktop", "Show desktop (Win+D)", System.Windows.Forms.Keys.LWin, System.Windows.Forms.Keys.D);
            Add(list, "WINDOWS", "snip", "Screenshot (Win+Shift+S)", System.Windows.Forms.Keys.LWin, System.Windows.Forms.Keys.ShiftKey, System.Windows.Forms.Keys.S);
            Add(list, "MEDIA", "playpause", "Play / pause", System.Windows.Forms.Keys.MediaPlayPause);
            Add(list, "MEDIA", "nexttrack", "Next track", System.Windows.Forms.Keys.MediaNextTrack);
            Add(list, "MEDIA", "prevtrack", "Previous track", System.Windows.Forms.Keys.MediaPreviousTrack);
            Add(list, "MEDIA", "volup", "Volume up", System.Windows.Forms.Keys.VolumeUp);
            Add(list, "MEDIA", "voldown", "Volume down", System.Windows.Forms.Keys.VolumeDown);
            Add(list, "MEDIA", "mute", "Mute", System.Windows.Forms.Keys.VolumeMute);
            list.Add(new ActionDef { Id = "custom", Label = "Custom shortcut...", Group = "CUSTOM", Kind = Kind.Keys, Keys = new Keys[0] });
            return list;
        }

        static void Add(List<ActionDef> list, string group, string id, string label, params Keys[] keys)
        {
            list.Add(new ActionDef { Id = id, Label = label, Group = group, Kind = Kind.Keys, Keys = keys });
        }

        // A custom shortcut is stored as "custom:<Keys value including modifier flags>".
        public static ActionDef Parse(string text)
        {
            if (text != null && text.StartsWith("custom:"))
            {
                int value;
                if (int.TryParse(text.Substring(7), out value)) return Custom((Keys)value);
            }
            foreach (ActionDef a in All) if (a.Id == text) return a;
            return All[0];
        }

        public static ActionDef Custom(Keys data)
        {
            List<Keys> keys = new List<Keys>();
            if ((data & System.Windows.Forms.Keys.Control) != 0) keys.Add(System.Windows.Forms.Keys.ControlKey);
            if ((data & System.Windows.Forms.Keys.Alt) != 0) keys.Add(System.Windows.Forms.Keys.Menu);
            if ((data & System.Windows.Forms.Keys.Shift) != 0) keys.Add(System.Windows.Forms.Keys.ShiftKey);
            Keys main = data & System.Windows.Forms.Keys.KeyCode;
            if (main != System.Windows.Forms.Keys.None && !keys.Contains(main)) keys.Add(main);
            return new ActionDef { Id = "custom:" + (int)data, Label = "Custom shortcut...", Kind = Kind.Keys, Keys = keys.ToArray() };
        }
    }

    public class Engine
    {
        public bool Enabled = true;
        public Dictionary<Button, ActionDef> Map = new Dictionary<Button, ActionDef>();   // the current profile's mappings

        // Called with (action, true) on press and (action, false) on release.
        public Action<ActionDef, bool> Output;
        // Called for every button press, so the window can show which button is which.
        public Action<Button> Pressed;

        // Marks the input this app generates, so it is never remapped a second time.
        public static readonly IntPtr Marker = new IntPtr(0x4D52454D);

        // Buttons whose press was swallowed; their release must be handled the same way.
        readonly Dictionary<Button, ActionDef> held = new Dictionary<Button, ActionDef>();

        // Returns true when the original mouse event must be blocked.
        public bool Handle(int message, uint mouseData, IntPtr extraInfo)
        {
            if (extraInfo == Marker) return false;

            short high = unchecked((short)(mouseData >> 16));
            Button button;
            bool down;

            switch (message)
            {
                case 0x204: button = Button.Right; down = true; break;
                case 0x205: button = Button.Right; down = false; break;
                case 0x207: button = Button.Middle; down = true; break;
                case 0x208: button = Button.Middle; down = false; break;
                case 0x20B: button = high == 1 ? Button.Back : Button.Forward; down = true; break;
                case 0x20C: button = high == 1 ? Button.Back : Button.Forward; down = false; break;
                case 0x20E: // tilt wheel: there is no release event, so press and release at once
                    if (high == 0) return false;
                    button = high < 0 ? Button.TiltLeft : Button.TiltRight;
                    if (Pressed != null) Pressed(button);
                    ActionDef tilt = Lookup(button);
                    if (tilt == null) return false;
                    Send(tilt, true);
                    Send(tilt, false);
                    return true;
                default: return false;
            }

            if (down)
            {
                if (Pressed != null) Pressed(button);
                ActionDef action = Lookup(button);
                if (action == null) return false;
                held[button] = action;
                Send(action, true);
                return true;
            }

            ActionDef started;
            if (!held.TryGetValue(button, out started)) return false;
            held.Remove(button);
            Send(started, false);
            return true;
        }

        public void ReleaseAll()
        {
            foreach (ActionDef a in held.Values) Send(a, false);
            held.Clear();
        }

        ActionDef Lookup(Button button)
        {
            ActionDef a;
            if (!Enabled || !Map.TryGetValue(button, out a) || a.Kind == Kind.Default) return null;
            return a;
        }

        void Send(ActionDef action, bool down)
        {
            if (action.Kind != Kind.Disabled && Output != null) Output(action, down);
        }
    }

    // Turns actions into real Windows input.
    public static class Injector
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int index);

        public static void Send(ActionDef action, bool down)
        {
            List<INPUT> inputs = new List<INPUT>();
            if (action.Kind == Kind.Click)
            {
                // SendInput works on physical buttons, so honour the left-handed "swap buttons" setting.
                bool swapped = GetSystemMetrics(23) != 0;
                uint flags;
                if (action.LeftClick) flags = swapped ? (down ? 0x08u : 0x10u) : (down ? 0x02u : 0x04u);
                else if (action.Click == Button.Right) flags = swapped ? (down ? 0x02u : 0x04u) : (down ? 0x08u : 0x10u);
                else flags = down ? 0x20u : 0x40u;
                INPUT i = new INPUT { type = 0 };
                i.u.mi.dwFlags = flags;
                i.u.mi.dwExtraInfo = Engine.Marker;
                inputs.Add(i);
            }
            else if (action.Kind == Kind.Keys)
            {
                for (int n = 0; n < action.Keys.Length; n++)
                {
                    Keys key = action.Keys[down ? n : action.Keys.Length - 1 - n];
                    INPUT i = new INPUT { type = 1 };
                    i.u.ki.wVk = (ushort)key;
                    i.u.ki.wScan = (ushort)MapVirtualKey((uint)key, 0);
                    i.u.ki.dwFlags = (down ? 0u : 2u) | (IsExtended(key) ? 1u : 0u);
                    i.u.ki.dwExtraInfo = Engine.Marker;
                    inputs.Add(i);
                }
            }
            if (inputs.Count > 0) SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static bool IsExtended(Keys key)
        {
            int vk = (int)key;
            return (vk >= 0x21 && vk <= 0x2E)      // page up/down, home, end, arrows, insert, delete
                || vk == 0x5B || vk == 0x5C        // Windows keys
                || (vk >= 0xA6 && vk <= 0xB7);     // browser, volume and media keys
        }
    }
}
