using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SpotHush
{
    public sealed class AudioSessionSummary
    {
        public int SessionCount { get; set; }
        public bool AnyActive { get; set; }
        public float MaxPeak { get; set; }
        public bool AnyMuted { get; set; }
        public bool AllMuted { get; set; }
        public float AverageVolume { get; set; }
        public string DeviceId { get; set; }

        public AudioSessionSummary()
        {
            DeviceId = "";
        }
    }

    public sealed class SystemAudioSessionInfo
    {
        public uint ProcessId { get; set; }
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public int State { get; set; }
        public bool IsMuted { get; set; }
        public float Volume { get; set; }
        public float Peak { get; set; }
    }

    public sealed class AudioController
    {
        private const int CLSCTX_ALL = 0x17;
        private const int AudioSessionStateActive = 1;

        private static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        private static readonly Guid EventContextGuid = new Guid("8A91B4C2-3D5E-4F60-9A1B-2C3D4E5F6071");

        private sealed class SavedSessionState
        {
            public bool WasMuted { get; set; }
            public float OriginalVolume { get; set; }
        }

        private readonly Dictionary<string, SavedSessionState> _savedStates =
            new Dictionary<string, SavedSessionState>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();
        private bool _appliedControl;
        private MuteMode _appliedMode;

        public bool IsApplied { get { return _appliedControl; } }

        public AudioSessionSummary ProbeSpotifySessions(HashSet<uint> spotifyPids)
        {
            AudioSessionSummary summary = new AudioSessionSummary();
            if (spotifyPids == null || spotifyPids.Count == 0)
            {
                return summary;
            }

            List<MatchedSession> sessions = null;
            try
            {
                string deviceId;
                sessions = EnumerateSessions(spotifyPids, false, out deviceId);
                summary.DeviceId = deviceId;

                int count = sessions.Count;
                summary.SessionCount = count;
                if (count == 0)
                {
                    return summary;
                }

                int mutedCount = 0;
                float volSum = 0f;
                for (int i = 0; i < count; i++)
                {
                    MatchedSession s = sessions[i];
                    if (s.State == AudioSessionStateActive)
                    {
                        summary.AnyActive = true;
                    }
                    if (s.Peak > summary.MaxPeak)
                    {
                        summary.MaxPeak = s.Peak;
                    }
                    if (s.IsMuted)
                    {
                        mutedCount++;
                        summary.AnyMuted = true;
                    }
                    volSum += s.Volume;
                }

                summary.AllMuted = mutedCount == count;
                summary.AverageVolume = volSum / count;
            }
            catch
            {
            }
            finally
            {
                ReleaseSessions(sessions);
            }

            return summary;
        }

        // Returns true if SpotHush actually muted or lowered at least one session that wasn't already muted.
        public bool ApplySilence(HashSet<uint> spotifyPids, MuteMode mode, int duckPercent)
        {
            if (spotifyPids == null || spotifyPids.Count == 0)
            {
                return false;
            }

            if (duckPercent < 0) duckPercent = 0;
            if (duckPercent > 50) duckPercent = 50;
            float duckLevel = duckPercent / 100.0f;

            bool changedAny = false;
            List<MatchedSession> sessions = null;
            try
            {
                string deviceId;
                sessions = EnumerateSessions(spotifyPids, false, out deviceId);
                Guid ctx = EventContextGuid;

                for (int i = 0; i < sessions.Count; i++)
                {
                    MatchedSession s = sessions[i];
                    if (s.VolumeControl == null) continue;

                    SavedSessionState saved;
                    if (!_savedStates.TryGetValue(s.Key, out saved))
                    {
                        saved = new SavedSessionState();
                        saved.WasMuted = s.IsMuted;
                        saved.OriginalVolume = s.Volume;
                        _savedStates[s.Key] = saved;
                    }

                    // Respect sessions the user already intentionally muted before the ad.
                    if (saved.WasMuted)
                    {
                        continue;
                    }

                    if (mode == MuteMode.Mute || mode == MuteMode.PlayLocalAudio)
                    {
                        if (!s.IsMuted)
                        {
                            s.VolumeControl.SetMute(true, ref ctx);
                        }
                        changedAny = true;
                    }
                    else
                    {
                        float target = saved.OriginalVolume < duckLevel ? saved.OriginalVolume : duckLevel;
                        if (Math.Abs(s.Volume - target) > 0.005f)
                        {
                            s.VolumeControl.SetMasterVolume(target, ref ctx);
                        }
                        changedAny = true;
                    }
                }

                if (changedAny)
                {
                    _appliedControl = true;
                    _appliedMode = mode;
                }
            }
            catch
            {
            }
            finally
            {
                ReleaseSessions(sessions);
            }

            return changedAny;
        }

        // Restores audio state only for sessions that SpotHush modified.
        public void RestoreAudio(HashSet<uint> spotifyPids)
        {
            if (!_appliedControl && _savedStates.Count == 0)
            {
                return;
            }

            List<MatchedSession> sessions = null;
            try
            {
                string deviceId;
                sessions = EnumerateSessions(spotifyPids, true, out deviceId);
                Guid ctx = EventContextGuid;

                for (int i = 0; i < sessions.Count; i++)
                {
                    MatchedSession s = sessions[i];
                    if (s.VolumeControl == null) continue;

                    SavedSessionState saved;
                    if (!_savedStates.TryGetValue(s.Key, out saved))
                    {
                        continue;
                    }

                    if (saved.WasMuted)
                    {
                        // Leave user-muted session muted.
                        continue;
                    }

                    if (_appliedMode == MuteMode.Mute || _appliedMode == MuteMode.PlayLocalAudio)
                    {
                        s.VolumeControl.SetMute(false, ref ctx);
                    }
                    else
                    {
                        s.VolumeControl.SetMasterVolume(Clamp01(saved.OriginalVolume), ref ctx);
                        s.VolumeControl.SetMute(false, ref ctx);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                ReleaseSessions(sessions);
                _savedStates.Clear();
                _appliedControl = false;
            }
        }

        public void ResetTracking()
        {
            _savedStates.Clear();
            _appliedControl = false;
            if (_pidNameCache.Count > 128)
            {
                _pidNameCache.Clear();
            }
        }

        // Utility probe used by self-tests to confirm Windows Core Audio COM interop works.
        public List<SystemAudioSessionInfo> ListAllSessionsForDiagnostics()
        {
            List<SystemAudioSessionInfo> result = new List<SystemAudioSessionInfo>();
            List<MatchedSession> sessions = null;
            try
            {
                string deviceId;
                sessions = EnumerateSessions(null, true, out deviceId);
                for (int i = 0; i < sessions.Count; i++)
                {
                    MatchedSession s = sessions[i];
                    SystemAudioSessionInfo info = new SystemAudioSessionInfo();
                    info.ProcessId = s.ProcessId;
                    info.ProcessName = s.ProcessName;
                    info.DisplayName = s.DisplayName;
                    info.State = s.State;
                    info.IsMuted = s.IsMuted;
                    info.Volume = s.Volume;
                    info.Peak = s.Peak;
                    result.Add(info);
                }
            }
            finally
            {
                ReleaseSessions(sessions);
            }
            return result;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        private string GetProcessNameSafe(uint pid)
        {
            if (pid == 0) return "";
            string cached;
            if (_pidNameCache.TryGetValue(pid, out cached))
            {
                return cached;
            }
            try
            {
                using (Process proc = Process.GetProcessById((int)pid))
                {
                    string name = proc.ProcessName ?? "";
                    _pidNameCache[pid] = name;
                    return name;
                }
            }
            catch
            {
                return "";
            }
        }

        private sealed class MatchedSession
        {
            public string Key { get; set; }
            public uint ProcessId { get; set; }
            public string ProcessName { get; set; }
            public string DisplayName { get; set; }
            public int State { get; set; }
            public bool IsMuted { get; set; }
            public float Volume { get; set; }
            public float Peak { get; set; }
            public ISimpleAudioVolume VolumeControl { get; set; }
            public IAudioSessionControl RawControl { get; set; }
            public IAudioSessionControl2 Control2 { get; set; }
            public IAudioMeterInformation Meter { get; set; }
        }

        private List<MatchedSession> EnumerateSessions(HashSet<uint> spotifyPids, bool includeAll, out string deviceId)
        {
            deviceId = "";
            List<MatchedSession> matched = new List<MatchedSession>();

            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            object mgrObj = null;
            IAudioSessionManager2 manager = null;
            IAudioSessionEnumerator sessionEnum = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                int hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device);
                if (hr != 0 || device == null)
                {
                    return matched;
                }

                try
                {
                    string id;
                    if (device.GetId(out id) == 0 && id != null)
                    {
                        deviceId = id;
                    }
                }
                catch
                {
                }

                hr = device.Activate(IID_IAudioSessionManager2, CLSCTX_ALL, IntPtr.Zero, out mgrObj);
                if (hr != 0 || mgrObj == null)
                {
                    return matched;
                }

                manager = (IAudioSessionManager2)mgrObj;
                hr = manager.GetSessionEnumerator(out sessionEnum);
                if (hr != 0 || sessionEnum == null)
                {
                    return matched;
                }

                int count;
                if (sessionEnum.GetCount(out count) != 0 || count <= 0)
                {
                    return matched;
                }

                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctrl = null;
                    IAudioSessionControl2 ctrl2 = null;
                    bool kept = false;
                    try
                    {
                        if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl == null)
                        {
                            continue;
                        }

                        ctrl2 = ctrl as IAudioSessionControl2;
                        if (ctrl2 == null)
                        {
                            continue;
                        }

                        if (!includeAll && ctrl2.IsSystemSoundsSession() == 0)
                        {
                            continue;
                        }

                        uint pid = 0;
                        ctrl2.GetProcessId(out pid);

                        string displayName = "";
                        string iconPath = "";
                        string sessionId = "";
                        string instanceId = "";
                        try { ctrl.GetDisplayName(out displayName); } catch { }
                        try { ctrl.GetIconPath(out iconPath); } catch { }
                        try { ctrl2.GetSessionIdentifier(out sessionId); } catch { }
                        try { ctrl2.GetSessionInstanceIdentifier(out instanceId); } catch { }

                        string procName = "";
                        bool isMatch = includeAll;
                        if (!isMatch)
                        {
                            if (spotifyPids != null && spotifyPids.Contains(pid))
                            {
                                isMatch = true;
                                procName = "Spotify";
                            }
                            else
                            {
                                procName = GetProcessNameSafe(pid);
                                if (string.Equals(procName, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                                    ContainsSpotifyToken(displayName) ||
                                    ContainsSpotifyToken(iconPath) ||
                                    ContainsSpotifyToken(sessionId))
                                {
                                    isMatch = true;
                                }
                            }
                        }
                        else
                        {
                            procName = GetProcessNameSafe(pid);
                        }

                        if (!isMatch)
                        {
                            continue;
                        }

                        // Key uniquely identifies a session on this device for clean state restore.
                        string key = deviceId + "|" + (string.IsNullOrEmpty(instanceId) ? (pid + ":" + sessionId) : instanceId);

                        int state = 0;
                        try { ctrl.GetState(out state); } catch { }

                        ISimpleAudioVolume vol = ctrl as ISimpleAudioVolume;
                        bool isMuted = false;
                        float volume = 1f;
                        if (vol != null)
                        {
                            try { vol.GetMute(out isMuted); } catch { }
                            try { vol.GetMasterVolume(out volume); } catch { }
                        }

                        IAudioMeterInformation meter = ctrl as IAudioMeterInformation;
                        float peak = 0f;
                        if (meter != null)
                        {
                            try { meter.GetPeakValue(out peak); } catch { }
                        }

                        MatchedSession item = new MatchedSession();
                        item.Key = key;
                        item.ProcessId = pid;
                        item.ProcessName = procName;
                        item.DisplayName = displayName ?? "";
                        item.State = state;
                        item.IsMuted = isMuted;
                        item.Volume = Clamp01(volume);
                        item.Peak = peak;
                        item.VolumeControl = vol;
                        item.RawControl = ctrl;
                        item.Control2 = ctrl2;
                        item.Meter = meter;
                        matched.Add(item);
                        kept = true;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (!kept)
                        {
                            if (ctrl2 != null && !ReferenceEquals(ctrl2, ctrl)) MarshalRelease(ctrl2);
                            if (ctrl != null) MarshalRelease(ctrl);
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (sessionEnum != null) MarshalRelease(sessionEnum);
                if (manager != null && !ReferenceEquals(manager, mgrObj)) MarshalRelease(manager);
                if (mgrObj != null) MarshalRelease(mgrObj);
                if (device != null) MarshalRelease(device);
                if (enumerator != null) MarshalRelease(enumerator);
            }

            return matched;
        }

        private static bool ContainsSpotifyToken(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ReleaseSessions(List<MatchedSession> sessions)
        {
            if (sessions == null) return;
            for (int i = 0; i < sessions.Count; i++)
            {
                MatchedSession s = sessions[i];
                if (s == null) continue;
                // All QI interfaces share the underlying CCW; releasing the raw control avoids premature release.
                if (s.RawControl != null) MarshalRelease(s.RawControl);
            }
        }

        private static void MarshalRelease(object comObj)
        {
            try
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    Marshal.ReleaseComObject(comObj);
                }
            }
            catch
            {
            }
        }

        private enum EDataFlow
        {
            eRender = 0,
            eCapture = 1,
            eAll = 2
        }

        private enum ERole
        {
            eConsole = 0,
            eMultimedia = 1,
            eCommunications = 2
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);

            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(
                [MarshalAs(UnmanagedType.LPStruct)] Guid iid,
                int dwClsCtx,
                IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

            [PreserveSig]
            int GetState(out int pdwState);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            // Inherited from IAudioSessionManager (must stay in vtable order).
            [PreserveSig]
            int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IAudioSessionControl SessionControl);

            [PreserveSig]
            int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out ISimpleAudioVolume AudioVolume);

            // IAudioSessionManager2 methods.
            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);

            [PreserveSig]
            int RegisterSessionNotification(IntPtr SessionNotification);

            [PreserveSig]
            int UnregisterSessionNotification(IntPtr SessionNotification);

            [PreserveSig]
            int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionID, IntPtr duckNotification);

            [PreserveSig]
            int UnregisterDuckNotification(IntPtr duckNotification);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int SessionCount);

            [PreserveSig]
            int GetSession(int SessionCount, out IAudioSessionControl Session);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig]
            int GetState(out int pRetVal);

            [PreserveSig]
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);

            [PreserveSig]
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);

            [PreserveSig]
            int GetGroupingParam(out Guid pRetVal);

            [PreserveSig]
            int SetGroupingParam(ref Guid Override, ref Guid EventContext);

            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr NewNotifications);

            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // Inherited from IAudioSessionControl (must stay in vtable order).
            [PreserveSig]
            int GetState(out int pRetVal);

            [PreserveSig]
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);

            [PreserveSig]
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);

            [PreserveSig]
            int GetGroupingParam(out Guid pRetVal);

            [PreserveSig]
            int SetGroupingParam(ref Guid Override, ref Guid EventContext);

            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr NewNotifications);

            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr NewNotifications);

            // IAudioSessionControl2 methods.
            [PreserveSig]
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

            [PreserveSig]
            int GetProcessId(out uint pRetVal);

            [PreserveSig]
            int IsSystemSoundsSession();

            [PreserveSig]
            int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [ComImport]
        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig]
            int SetMasterVolume(float fLevel, ref Guid EventContext);

            [PreserveSig]
            int GetMasterVolume(out float pfLevel);

            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);
        }
    }
}
