using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;

namespace SpotHush
{
    public sealed class SmtcInfo
    {
        public bool Available { get; set; }
        public bool HasSession { get; set; }
        public string SourceAppId { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string PlaybackStatus { get; set; }

        public SmtcInfo()
        {
            SourceAppId = "";
            Title = "";
            Artist = "";
            Album = "";
            PlaybackStatus = "";
        }
    }

    // Late-bound Windows SMTC reader (no compile-time WinMD SDK required).
    public sealed class SmtcProbe
    {
        private const int AsyncTimeoutMs = 450;

        private bool _initAttempted;
        private bool _supported;
        private object _sessionManager;
        private Type _managerType;
        private Type _mediaPropsType;
        private MethodInfo _asTaskGeneric;
        private MethodInfo _getSessionsMethod;
        private MethodInfo _getCurrentSessionMethod;
        private PropertyInfo _sourceAppIdProp;
        private MethodInfo _getPlaybackInfoMethod;
        private MethodInfo _tryGetMediaPropsMethod;
        private DateTime _lastRetryUtc = DateTime.MinValue;

        public SmtcInfo Probe()
        {
            SmtcInfo result = new SmtcInfo();
            try
            {
                if (!EnsureInitialized())
                {
                    return result;
                }

                result.Available = true;

                object spotifySession = FindSpotifySession();
                if (spotifySession == null)
                {
                    return result;
                }

                result.HasSession = true;
                if (_sourceAppIdProp != null)
                {
                    result.SourceAppId = SafeString(_sourceAppIdProp.GetValue(spotifySession, null));
                }

                if (_getPlaybackInfoMethod != null)
                {
                    object playbackInfo = _getPlaybackInfoMethod.Invoke(spotifySession, null);
                    if (playbackInfo != null)
                    {
                        PropertyInfo statusProp = playbackInfo.GetType().GetProperty("PlaybackStatus");
                        if (statusProp != null)
                        {
                            object statusObj = statusProp.GetValue(playbackInfo, null);
                            if (statusObj != null)
                            {
                                result.PlaybackStatus = statusObj.ToString();
                            }
                        }
                    }
                }

                if (_tryGetMediaPropsMethod != null)
                {
                    object asyncOp = _tryGetMediaPropsMethod.Invoke(spotifySession, null);
                    Type propsResultType = _mediaPropsType;
                    if (propsResultType == null && _tryGetMediaPropsMethod.ReturnType.IsGenericType)
                    {
                        propsResultType = _tryGetMediaPropsMethod.ReturnType.GetGenericArguments()[0];
                    }
                    object props = AwaitWinRtOp(asyncOp, propsResultType, AsyncTimeoutMs);
                    if (props != null)
                    {
                        Type propsType = props.GetType();
                        PropertyInfo titleProp = propsType.GetProperty("Title");
                        PropertyInfo artistProp = propsType.GetProperty("Artist");
                        PropertyInfo albumProp = propsType.GetProperty("AlbumTitle");

                        if (titleProp != null) result.Title = SafeString(titleProp.GetValue(props, null));
                        if (artistProp != null) result.Artist = SafeString(artistProp.GetValue(props, null));
                        if (albumProp != null) result.Album = SafeString(albumProp.GetValue(props, null));
                    }
                }
            }
            catch
            {
                // Drop cached manager so the next call can re-acquire cleanly.
                _sessionManager = null;
                _initAttempted = false;
                _lastRetryUtc = DateTime.UtcNow;
            }

            return result;
        }

        private bool EnsureInitialized()
        {
            if (_sessionManager != null)
            {
                return true;
            }

            if (_initAttempted && !_supported)
            {
                return false;
            }

            if (_lastRetryUtc != DateTime.MinValue && (DateTime.UtcNow - _lastRetryUtc).TotalSeconds < 5)
            {
                return false;
            }

            _initAttempted = true;
            _lastRetryUtc = DateTime.UtcNow;

            if (_asTaskGeneric == null)
            {
                Type extType = Type.GetType(
                    "System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                if (extType == null)
                {
                    _supported = false;
                    return false;
                }

                MethodInfo[] methods = extType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (!string.Equals(m.Name, "AsTask", StringComparison.Ordinal)) continue;
                    if (!m.IsGenericMethodDefinition) continue;
                    if (m.GetGenericArguments().Length != 1) continue;
                    ParameterInfo[] parms = m.GetParameters();
                    if (parms.Length != 1) continue;
                    if (parms[0].ParameterType.Name.StartsWith("IAsyncOperation`1", StringComparison.Ordinal))
                    {
                        _asTaskGeneric = m;
                        break;
                    }
                }

                if (_asTaskGeneric == null)
                {
                    _supported = false;
                    return false;
                }
            }

            Type managerType = Type.GetType(
                "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime");
            if (managerType == null)
            {
                _supported = false;
                return false;
            }
            _managerType = managerType;
            _mediaPropsType = Type.GetType(
                "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties, Windows.Media.Control, ContentType=WindowsRuntime");

            MethodInfo requestAsync = managerType.GetMethod("RequestAsync", BindingFlags.Public | BindingFlags.Static);
            if (requestAsync == null)
            {
                _supported = false;
                return false;
            }

            object op = requestAsync.Invoke(null, null);
            object manager = AwaitWinRtOp(op, managerType, 1200);
            if (manager == null)
            {
                _supported = true; // Temporary failure; retry after cooldown.
                return false;
            }

            _sessionManager = manager;
            _getSessionsMethod = manager.GetType().GetMethod("GetSessions", Type.EmptyTypes);
            _getCurrentSessionMethod = manager.GetType().GetMethod("GetCurrentSession", Type.EmptyTypes);
            _supported = true;
            return true;
        }

        private object FindSpotifySession()
        {
            if (_sessionManager == null) return null;

            object matched = null;
            if (_getSessionsMethod != null)
            {
                object sessionsObj = _getSessionsMethod.Invoke(_sessionManager, null);
                IEnumerable sessions = sessionsObj as IEnumerable;
                if (sessions != null)
                {
                    foreach (object session in sessions)
                    {
                        if (session == null) continue;
                        EnsureSessionMembers(session.GetType());
                        string appId = _sourceAppIdProp != null
                            ? SafeString(_sourceAppIdProp.GetValue(session, null))
                            : "";
                        if (appId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = session;
                            break;
                        }
                    }
                }
            }

            if (matched == null && _getCurrentSessionMethod != null)
            {
                object current = _getCurrentSessionMethod.Invoke(_sessionManager, null);
                if (current != null)
                {
                    EnsureSessionMembers(current.GetType());
                    string appId = _sourceAppIdProp != null
                        ? SafeString(_sourceAppIdProp.GetValue(current, null))
                        : "";
                    if (appId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matched = current;
                    }
                }
            }

            return matched;
        }

        private void EnsureSessionMembers(Type sessionType)
        {
            if (_sourceAppIdProp == null)
            {
                _sourceAppIdProp = sessionType.GetProperty("SourceAppUserModelId");
            }
            if (_getPlaybackInfoMethod == null)
            {
                _getPlaybackInfoMethod = sessionType.GetMethod("GetPlaybackInfo", Type.EmptyTypes);
            }
            if (_tryGetMediaPropsMethod == null)
            {
                _tryGetMediaPropsMethod = sessionType.GetMethod("TryGetMediaPropertiesAsync", Type.EmptyTypes);
            }
        }

        private object AwaitWinRtOp(object asyncOp, Type resultType, int timeoutMs)
        {
            if (asyncOp == null || _asTaskGeneric == null || resultType == null) return null;

            MethodInfo closedAsTask = _asTaskGeneric.MakeGenericMethod(resultType);
            Task task = closedAsTask.Invoke(null, new object[] { asyncOp }) as Task;
            if (task == null)
            {
                return null;
            }

            try
            {
                if (!task.Wait(timeoutMs))
                {
                    return null;
                }
            }
            catch
            {
                return null;
            }

            if (task.IsFaulted || task.IsCanceled)
            {
                return null;
            }

            PropertyInfo resultProp = task.GetType().GetProperty("Result");
            return resultProp != null ? resultProp.GetValue(task, null) : null;
        }

        private static string SafeString(object value)
        {
            return value == null ? "" : value.ToString().Trim();
        }
    }
}
