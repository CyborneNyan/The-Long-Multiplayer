using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TLDMultiplayer.Core;

namespace TLDMultiplayer.Network.Steam
{
    /// <summary>
    /// Eigene Verbindung (Pipe) der Mod zu Steam. Ergebnisse von Steam-Aufrufen, die über diese Pipe gemacht werden,
    /// landen nur hier und werden nicht vom Callback-Dispatcher des Spiels verbraucht (siehe docs\Steam.md, Abschnitt 8).
    /// RunFrame() jeden Frame aufrufen, solange die Pipe offen ist.
    /// </summary>
    public static class SteamPipe
    {
        /// <summary>Ergebnis eines Steam-Aufrufs (Inhalt der Ergebnis-Struktur als Bytes).</summary>
        public readonly struct CallResult
        {
            public readonly int CallbackId;
            public readonly byte[] Data;
            public readonly bool Failed;

            public CallResult(int callbackId, byte[] data, bool failed)
            {
                CallbackId = callbackId;
                Data = data;
                Failed = failed;
            }
        }

        private static IntPtr _client;
        private static int _pipe;
        private static int _user;
        private static readonly Dictionary<ulong, CallResult> _results = new Dictionary<ulong, CallResult>();
        private static readonly IntPtr _callbackMsg = Marshal.AllocHGlobal(SteamNative.CallbackMsgSize);

        public static bool IsOpen => _pipe != 0;

        /// <summary>ISteamMatchmaking auf der eigenen Pipe (nur gültig, wenn IsOpen).</summary>
        public static IntPtr Matchmaking { get; private set; }

        /// <summary>Pipe öffnen, falls noch nicht offen. false = fehlgeschlagen (Grund im Log).</summary>
        public static bool EnsureOpen()
        {
            if (IsOpen) return true;

            _client = SteamNative.SteamInternal_CreateInterface(SteamNative.SteamClientVersion);
            if (_client == IntPtr.Zero)
            {
                Log.Error($"Steam-Pipe: {SteamNative.SteamClientVersion} nicht verfügbar");
                return false;
            }

            _pipe = SteamNative.SteamAPI_ISteamClient_CreateSteamPipe(_client);
            if (_pipe == 0)
            {
                Log.Error("Steam-Pipe: CreateSteamPipe fehlgeschlagen");
                return false;
            }

            _user = SteamNative.SteamAPI_ISteamClient_ConnectToGlobalUser(_client, _pipe);
            if (_user == 0)
            {
                Log.Error("Steam-Pipe: ConnectToGlobalUser fehlgeschlagen");
                SteamNative.SteamAPI_ISteamClient_BReleaseSteamPipe(_client, _pipe);
                _pipe = 0;
                return false;
            }

            Matchmaking = SteamNative.SteamAPI_ISteamClient_GetISteamMatchmaking(_client, _user, _pipe, SteamNative.SteamMatchmakingVersion);
            if (Matchmaking == IntPtr.Zero)
            {
                Log.Error($"Steam-Pipe: {SteamNative.SteamMatchmakingVersion} nicht verfügbar");
                Close();
                return false;
            }

            Log.Info($"Steam-Pipe geöffnet (Pipe {_pipe}, User {_user})");
            return true;
        }

        /// <summary>Jeden Frame: Steam-Nachrichten der eigenen Pipe abholen und Ergebnisse von Aufrufen merken.</summary>
        public static void RunFrame()
        {
            if (!IsOpen) return;

            SteamNative.SteamAPI_ManualDispatch_RunFrame(_pipe);
            while (SteamNative.SteamAPI_ManualDispatch_GetNextCallback(_pipe, _callbackMsg))
            {
                try
                {
                    int callbackId = Marshal.ReadInt32(_callbackMsg, SteamNative.CallbackMsgIdOffset);
                    if (callbackId == SteamNative.CallbackIdApiCallCompleted)
                        StoreCallResult(Marshal.ReadIntPtr(_callbackMsg, SteamNative.CallbackMsgParamOffset));
                    else
                        Log.Debug($"Steam-Pipe: Callback {callbackId} (nicht verwendet)");
                }
                finally
                {
                    SteamNative.SteamAPI_ManualDispatch_FreeLastCallback(_pipe);
                }
            }
        }

        /// <summary>Ergebnis eines Aufrufs abholen, falls schon da (wird dabei entfernt).</summary>
        public static bool TryTakeResult(ulong apiCall, out CallResult result)
        {
            if (_results.TryGetValue(apiCall, out result))
            {
                _results.Remove(apiCall);
                return true;
            }
            return false;
        }

        /// <summary>Pipe schließen (z. B. beim Beenden des Spiels).</summary>
        public static void Close()
        {
            if (!IsOpen) return;
            if (_user != 0) SteamNative.SteamAPI_ISteamClient_ReleaseUser(_client, _pipe, _user);
            SteamNative.SteamAPI_ISteamClient_BReleaseSteamPipe(_client, _pipe);
            Log.Info("Steam-Pipe geschlossen");
            _pipe = 0;
            _user = 0;
            Matchmaking = IntPtr.Zero;
            _results.Clear();
        }

        private static void StoreCallResult(IntPtr param)
        {
            // param zeigt auf SteamAPICallCompleted_t
            ulong apiCall = (ulong)Marshal.ReadInt64(param, 0);
            int resultId = Marshal.ReadInt32(param, SteamNative.ApiCallCompletedCallbackIdOffset);
            int resultSize = Marshal.ReadInt32(param, SteamNative.ApiCallCompletedSizeOffset);

            IntPtr buffer = Marshal.AllocHGlobal(Math.Max(1, resultSize));
            try
            {
                bool ok = SteamNative.SteamAPI_ManualDispatch_GetAPICallResult(_pipe, apiCall, buffer, resultSize, resultId, out bool failed);
                var data = new byte[resultSize];
                if (ok) Marshal.Copy(buffer, data, 0, resultSize);
                _results[apiCall] = new CallResult(resultId, data, !ok || failed);
                Log.Debug($"Steam-Pipe: Ergebnis für Aufruf {apiCall} (Callback {resultId}, {resultSize} Bytes, ok={ok && !failed})");
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
