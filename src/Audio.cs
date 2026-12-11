// Audio devices, volume, meters and per-app sessions through Windows' Core Audio API.
// Everything here runs on the UI thread; only the device-change callback arrives elsewhere,
// and it just raises a flag.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace ApexHub
{
    class AudioDevice
    {
        public string Id, Name;
        public bool Capture;
    }

    // One app's sound: all of its sessions grouped together (a browser can have several).
    class AppAudio
    {
        public string Key, Name;
        public Bitmap Icon;
        public readonly List<ISimpleAudioVolume> Volumes = new List<ISimpleAudioVolume>();
        public readonly List<IAudioMeterInformation> Meters = new List<IAudioMeterInformation>();

        public float Volume
        {
            get { float v = 0; try { if (Volumes.Count > 0) Volumes[0].GetMasterVolume(out v); } catch (COMException) { } return v; }
            set { Guid g = Guid.Empty; foreach (ISimpleAudioVolume s in Volumes) try { s.SetMasterVolume(Math.Max(0, Math.Min(1, value)), ref g); } catch (COMException) { } }
        }

        public bool Mute
        {
            get { bool m = false; try { if (Volumes.Count > 0) Volumes[0].GetMute(out m); } catch (COMException) { } return m; }
            set { Guid g = Guid.Empty; foreach (ISimpleAudioVolume s in Volumes) try { s.SetMute(value, ref g); } catch (COMException) { } }
        }

        public float Peak
        {
            get
            {
                float max = 0;
                foreach (IAudioMeterInformation m in Meters)
                {
                    float v;
                    try { if (m.GetPeakValue(out v) == 0 && v > max) max = v; } catch (COMException) { }
                }
                return max;
            }
        }
    }

    class AudioSystem
    {
        const int Active = 1, ClsctxAll = 0x17;
        static Guid IidEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid IidMeter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        static Guid IidSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        static PROPERTYKEY FriendlyName = new PROPERTYKEY(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

        readonly IMMDeviceEnumerator enumerator;
        readonly DeviceWatcher watcher;   // kept alive while registered with Windows
        readonly Dictionary<string, IAudioEndpointVolume> volumes = new Dictionary<string, IAudioEndpointVolume>();
        readonly Dictionary<string, IAudioMeterInformation> meters = new Dictionary<string, IAudioMeterInformation>();
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public AudioSystem()
        {
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                watcher = new DeviceWatcher(this);
                enumerator.RegisterEndpointNotificationCallback(watcher);
            }
            catch (COMException) { enumerator = null; }
        }

        public bool Available { get { return enumerator != null; } }

        // Set from Windows' callback thread when devices are added, removed or the default changes.
        public volatile bool Changed = true;

        internal void OnChanged()
        {
            Changed = true;
        }

        // Drop cached objects after a device change; called on the UI thread.
        public void Refresh()
        {
            volumes.Clear();
            meters.Clear();
            Changed = false;
        }

        public List<AudioDevice> Devices(bool capture)
        {
            List<AudioDevice> list = new List<AudioDevice>();
            if (enumerator == null) return list;
            try
            {
                IMMDeviceCollection all;
                if (enumerator.EnumAudioEndpoints(capture ? 1 : 0, Active, out all) != 0) return list;
                int count;
                all.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice d;
                    if (all.Item(i, out d) != 0) continue;
                    AudioDevice a = new AudioDevice();
                    d.GetId(out a.Id);
                    a.Name = NameOf(d);
                    a.Capture = capture;
                    list.Add(a);
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            return list;
        }

        static string NameOf(IMMDevice d)
        {
            IPropertyStore store;
            if (d.OpenPropertyStore(0, out store) != 0) return "Audio device";
            PROPVARIANT v = new PROPVARIANT();
            PROPERTYKEY key = FriendlyName;
            try
            {
                if (store.GetValue(ref key, out v) == 0 && v.vt == 31) return Marshal.PtrToStringUni(v.pointer);
            }
            finally { PropVariantClear(ref v); }
            return "Audio device";
        }

        // role 0 = console (most apps), 2 = communications (calls).
        public string DefaultId(bool capture, int role)
        {
            if (enumerator == null) return null;
            try
            {
                IMMDevice d;
                if (enumerator.GetDefaultAudioEndpoint(capture ? 1 : 0, role, out d) != 0) return null;
                string id;
                d.GetId(out id);
                return id;
            }
            catch (COMException) { return null; }
        }

        public string DefaultId(bool capture) { return DefaultId(capture, 0); }

        public bool Exists(string id)
        {
            if (string.IsNullOrEmpty(id) || enumerator == null) return false;
            try
            {
                IMMDevice d;
                int state;
                return enumerator.GetDevice(id, out d) == 0 && d.GetState(out state) == 0 && state == Active;
            }
            catch (COMException) { return false; }
        }

        // Makes a device the default for everything: apps, media and calls.
        public bool SetDefault(string id)
        {
            try
            {
                IPolicyConfig policy = (IPolicyConfig)new PolicyConfigComObject();
                bool ok = true;
                for (int role = 0; role < 3; role++) ok &= policy.SetDefaultEndpoint(id, role) == 0;
                Changed = true;
                return ok;
            }
            catch (COMException) { return false; }
            catch (InvalidCastException) { return false; }
        }

        object Activate(string id, Guid iid)
        {
            if (enumerator == null || id == null) return null;
            try
            {
                IMMDevice d;
                if (enumerator.GetDevice(id, out d) != 0) return null;
                object o;
                return d.Activate(ref iid, ClsctxAll, IntPtr.Zero, out o) == 0 ? o : null;
            }
            catch (COMException) { return null; }
        }

        IAudioEndpointVolume Endpoint(string id)
        {
            if (id == null) return null;
            IAudioEndpointVolume v;
            if (!volumes.TryGetValue(id, out v))
            {
                v = Activate(id, IidEndpointVolume) as IAudioEndpointVolume;
                if (v != null) volumes[id] = v;
            }
            return v;
        }

        public float GetVolume(string id)
        {
            IAudioEndpointVolume v = Endpoint(id);
            float level = 0;
            try { if (v != null) v.GetMasterVolumeLevelScalar(out level); } catch (COMException) { }
            return level;
        }

        public void SetVolume(string id, float level)
        {
            IAudioEndpointVolume v = Endpoint(id);
            Guid g = Guid.Empty;
            try { if (v != null) v.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, level)), ref g); } catch (COMException) { }
        }

        public bool GetMute(string id)
        {
            IAudioEndpointVolume v = Endpoint(id);
            bool m = false;
            try { if (v != null) v.GetMute(out m); } catch (COMException) { }
            return m;
        }

        public void SetMute(string id, bool mute)
        {
            IAudioEndpointVolume v = Endpoint(id);
            Guid g = Guid.Empty;
            try { if (v != null) v.SetMute(mute, ref g); } catch (COMException) { }
        }

        public float Peak(string id)
        {
            if (id == null) return 0;
            IAudioMeterInformation m;
            if (!meters.TryGetValue(id, out m))
            {
                m = Activate(id, IidMeter) as IAudioMeterInformation;
                if (m != null) meters[id] = m;
            }
            float v = 0;
            try { if (m != null) m.GetPeakValue(out v); } catch (COMException) { }
            return v;
        }

        // The microphone used by apps and by calls (often the same device).
        public bool MicMuted
        {
            get { string id = DefaultId(true); return id != null && GetMute(id); }
            set
            {
                string a = DefaultId(true, 0), b = DefaultId(true, 2);
                if (a != null) SetMute(a, value);
                if (b != null && b != a) SetMute(b, value);
            }
        }

        // True when some program is recording from this microphone right now (a call, a recorder...).
        public bool CaptureActive(string id)
        {
            IAudioSessionManager2 manager = Activate(id, IidSessionManager2) as IAudioSessionManager2;
            if (manager == null) return false;
            try
            {
                IAudioSessionEnumerator sessions;
                if (manager.GetSessionEnumerator(out sessions) != 0) return false;
                int count;
                sessions.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 s;
                    if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                    int state;
                    if (s.GetState(out state) == 0 && state == 1) return true;   // 1 = active
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            return false;
        }

        // Apps currently using the default output, grouped by program.
        public List<AppAudio> Sessions()
        {
            List<AppAudio> apps = new List<AppAudio>();
            IAudioSessionManager2 manager = Activate(DefaultId(false), IidSessionManager2) as IAudioSessionManager2;
            if (manager == null) return apps;
            try
            {
                IAudioSessionEnumerator sessions;
                if (manager.GetSessionEnumerator(out sessions) != 0) return apps;
                int count;
                sessions.GetCount(out count);
                Dictionary<string, AppAudio> byKey = new Dictionary<string, AppAudio>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 s;
                    if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                    int state;
                    s.GetState(out state);
                    if (state == 2) continue;   // expired
                    uint pid;
                    s.GetProcessId(out pid);
                    bool system = s.IsSystemSoundsSession() == 0;
                    string path = system ? null : ProcessInfo.ExePath((int)pid);
                    string key = system ? "system" : (path ?? ("pid:" + pid));
                    AppAudio app;
                    if (!byKey.TryGetValue(key, out app))
                    {
                        app = new AppAudio();
                        app.Key = key;
                        app.Name = system ? "System sounds" : AppName(path, pid);
                        app.Icon = system ? null : IconFor(path);
                        byKey[key] = app;
                        apps.Add(app);
                    }
                    ISimpleAudioVolume volume = s as ISimpleAudioVolume;
                    IAudioMeterInformation meter = s as IAudioMeterInformation;
                    if (volume != null) app.Volumes.Add(volume);
                    if (meter != null) app.Meters.Add(meter);
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            apps.Sort(delegate(AppAudio x, AppAudio y)
            {
                if (x.Key == "system") return 1;
                if (y.Key == "system") return -1;
                return string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return apps;
        }

        static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The program's own description ("Spotify", "Google Chrome"), read once per program.
        static string AppName(string path, uint pid)
        {
            if (path == null) return "App " + pid;
            string name;
            if (names.TryGetValue(path, out name)) return name;
            name = Path.GetFileNameWithoutExtension(path);
            try
            {
                string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrEmpty(d) && d.Trim().Length > 0) name = d.Trim();
            }
            catch (FileNotFoundException) { }
            names[path] = name;
            return name;
        }

        Bitmap IconFor(string path)
        {
            if (path == null) return null;
            Bitmap b;
            if (icons.TryGetValue(path, out b)) return b;
            try
            {
                using (Icon i = Icon.ExtractAssociatedIcon(path)) b = i == null ? null : i.ToBitmap();
            }
            catch (ArgumentException) { b = null; }
            catch (FileNotFoundException) { b = null; }
            icons[path] = b;
            return b;
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT value);
    }

    // Receives device changes from Windows (on its own thread) and only raises a flag.
    // Public so Windows can call back into it through COM.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class DeviceWatcher : IMMNotificationClient
    {
        readonly AudioSystem owner;
        internal DeviceWatcher(AudioSystem owner) { this.owner = owner; }
        public int OnDeviceStateChanged(string id, int state) { owner.OnChanged(); return 0; }
        public int OnDeviceAdded(string id) { owner.OnChanged(); return 0; }
        public int OnDeviceRemoved(string id) { owner.OnChanged(); return 0; }
        public int OnDefaultDeviceChanged(int flow, int role, string id) { owner.OnChanged(); return 0; }
        public int OnPropertyValueChanged(string id, PROPERTYKEY key) { return 0; }
    }

    // ---------- COM definitions (Windows SDK: mmdeviceapi.h, endpointvolume.h, audiopolicy.h) ----------

    [StructLayout(LayoutKind.Sequential)]
    public struct PROPERTYKEY
    {
        public Guid fmtid;
        public int pid;
        public PROPERTYKEY(Guid f, int p) { fmtid = f; pid = p; }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PROPVARIANT
    {
        [FieldOffset(0)] public short vt;
        [FieldOffset(8)] public IntPtr pointer;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PROPERTYKEY key);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr groupingParam, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr groupingParam, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // Undocumented but stable since Windows Vista; the standard way apps change the default device.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
