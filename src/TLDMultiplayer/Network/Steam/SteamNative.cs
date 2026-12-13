using System;
using System.Runtime.InteropServices;

namespace TLDMultiplayer.Network.Steam
{
    /// <summary>
    /// Direkte Aufrufe in die steam_api64.dll des Spiels (Steam Flat-API), siehe docs\Steam.md.
    /// Das Spiel initialisiert Steam selbst; hier wird nur mitgenutzt.
    /// Interface-Versionen passend zur DLL von TLD 2.61: SteamUser021, SteamFriends017, SteamUtils010,
    /// SteamMatchmaking009, SteamNetworkingMessages002, SteamNetworkingUtils004.
    /// Nur die Funktionen, die die Mod wirklich braucht.
    /// </summary>
    internal static class SteamNative
    {
        private const string Dll = "steam_api64";
        private const CallingConvention Cdecl = CallingConvention.Cdecl;

        // ---- Konstanten aus dem Steamworks SDK (feste Werte der Steam-API, keine Einstellungen) ----

        /// <summary>ELobbyType: nur für Freunde sichtbar.</summary>
        public const int LobbyTypeFriendsOnly = 1;

        /// <summary>Callback-ID von LobbyCreated_t (k_iSteamMatchmakingCallbacks + 13).</summary>
        public const int CallbackIdLobbyCreated = 513;

        /// <summary>Callback-ID von LobbyEnter_t (k_iSteamMatchmakingCallbacks + 4).</summary>
        public const int CallbackIdLobbyEnter = 504;

        /// <summary>EResult k_EResultOK.</summary>
        public const int ResultOk = 1;

        /// <summary>EChatRoomEnterResponse k_EChatRoomEnterResponseSuccess.</summary>
        public const int ChatRoomEnterSuccess = 1;

        /// <summary>EFriendFlags k_EFriendFlagImmediate (normale Freunde).</summary>
        public const int FriendFlagImmediate = 0x04;

        /// <summary>Sendeflags: zuverlässig + kaputte Sitzung automatisch neu aufbauen.</summary>
        public const int SendReliableAutoRestart = 8 | 32;

        /// <summary>Sendeflags: unzuverlässig (schnell) + kaputte Sitzung automatisch neu aufbauen.</summary>
        public const int SendUnreliableAutoRestart = 0 | 32;

        /// <summary>Größe der Struktur SteamNetworkingIdentity in Bytes.</summary>
        public const int NetworkingIdentitySize = 136;

        /// <summary>Byte-Offset von m_identityPeer in SteamNetworkingMessage_t (64 Bit).</summary>
        public const int MessagePeerIdentityOffset = 16;

        // Größen und Offsets der Callback-Strukturen (Windows, Packing 8)
        public const int LobbyCreatedSize = 16;   // int m_eResult @0, uint64 m_ulSteamIDLobby @8
        public const int LobbyEnterSize = 24;     // uint64 lobby @0, uint32 perms @8, bool locked @12, uint32 response @16
        public const int LobbyEnterResponseOffset = 16;
        public const int FriendGameInfoSize = 24; // uint64 gameID @0, uint32 ip @8, uint16 port @12, uint16 queryPort @14, uint64 lobby @16
        public const int FriendGameInfoLobbyOffset = 16;
        public const ulong GameIdAppIdMask = 0xFFFFFF; // die unteren 24 Bit der CGameID sind die AppID

        // ---- Allgemein ----

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_IsSteamRunning();

        // ---- Interfaces holen ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamUser_v021();
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamFriends_v017();
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamUtils_v010();
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamMatchmaking_v009();
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamNetworkingMessages_SteamAPI_v002();
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_SteamNetworkingUtils_SteamAPI_v004();

        // ---- ISteamUser ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamUser_GetSteamID(IntPtr self);

        // ---- ISteamFriends ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_ISteamFriends_GetPersonaName(IntPtr self);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int SteamAPI_ISteamFriends_GetFriendCount(IntPtr self, int friendFlags);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamFriends_GetFriendByIndex(IntPtr self, int index, int friendFlags);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr SteamAPI_ISteamFriends_GetFriendPersonaName(IntPtr self, ulong steamIdFriend);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamFriends_GetFriendGamePlayed(IntPtr self, ulong steamIdFriend, IntPtr friendGameInfo);

        // ---- ISteamUtils ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr self);

        // ---- ISteamMatchmaking ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamMatchmaking_CreateLobby(IntPtr self, int lobbyType, int maxMembers);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamMatchmaking_JoinLobby(IntPtr self, ulong steamIdLobby);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_ISteamMatchmaking_LeaveLobby(IntPtr self, ulong steamIdLobby);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(IntPtr self, ulong steamIdLobby);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(IntPtr self, ulong steamIdLobby, int member);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyOwner(IntPtr self, ulong steamIdLobby);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamMatchmaking_SetLobbyData(IntPtr self, ulong steamIdLobby, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyData(IntPtr self, ulong steamIdLobby, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);

        // ---- ISteamNetworkingMessages ----

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern int SteamAPI_ISteamNetworkingMessages_SendMessageToUser(IntPtr self, IntPtr identityRemote, IntPtr data, uint dataSize, int sendFlags, int remoteChannel);

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern int SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel(IntPtr self, int localChannel, IntPtr[] outMessages, int maxMessages);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamNetworkingMessages_CloseSessionWithUser(IntPtr self, IntPtr identityRemote);

        // ---- ISteamNetworkingUtils ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_ISteamNetworkingUtils_InitRelayNetworkAccess(IntPtr self);

        // ---- Eigene Steam-Pipe (ISteamClient, SteamClient020) und Manual Dispatch, siehe docs\Steam.md Abschnitt 8 ----

        public const string SteamClientVersion = "SteamClient020";
        public const string SteamMatchmakingVersion = "SteamMatchMaking009"; // Schreibweise genau so wie in Steam (großes M)
        public const string SteamUtilsVersion = "SteamUtils010";

        /// <summary>Callback-ID von SteamAPICallCompleted_t (k_iSteamUtilsCallbacks + 3).</summary>
        public const int CallbackIdApiCallCompleted = 703;

        // CallbackMsg_t (Packing 8): int m_hSteamUser @0, int m_iCallback @4, uint8* m_pubParam @8, int m_cubParam @16
        public const int CallbackMsgSize = 24;
        public const int CallbackMsgIdOffset = 4;
        public const int CallbackMsgParamOffset = 8;
        public const int CallbackMsgParamSizeOffset = 16;

        // SteamAPICallCompleted_t: uint64 m_hAsyncCall @0, int m_iCallback @8, uint32 m_cubParam @12
        public const int ApiCallCompletedCallbackIdOffset = 8;
        public const int ApiCallCompletedSizeOffset = 12;

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern IntPtr SteamInternal_CreateInterface([MarshalAs(UnmanagedType.LPUTF8Str)] string version);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int SteamAPI_ISteamClient_CreateSteamPipe(IntPtr self);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int SteamAPI_ISteamClient_ConnectToGlobalUser(IntPtr self, int steamPipe);

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern IntPtr SteamAPI_ISteamClient_GetISteamMatchmaking(IntPtr self, int steamUser, int steamPipe, [MarshalAs(UnmanagedType.LPUTF8Str)] string version);

        [DllImport(Dll, CallingConvention = Cdecl)]
        public static extern IntPtr SteamAPI_ISteamClient_GetISteamUtils(IntPtr self, int steamPipe, [MarshalAs(UnmanagedType.LPUTF8Str)] string version);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_ISteamClient_ReleaseUser(IntPtr self, int steamPipe, int steamUser);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ISteamClient_BReleaseSteamPipe(IntPtr self, int steamPipe);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_ManualDispatch_RunFrame(int steamPipe);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ManualDispatch_GetNextCallback(int steamPipe, IntPtr callbackMsg);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_ManualDispatch_FreeLastCallback(int steamPipe);

        [DllImport(Dll, CallingConvention = Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool SteamAPI_ManualDispatch_GetAPICallResult(int steamPipe, ulong apiCall, IntPtr callback, int callbackSize, int callbackExpected, [MarshalAs(UnmanagedType.I1)] out bool failed);

        // ---- Hilfsfunktionen für Strukturen ----

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_SteamNetworkingIdentity_SetSteamID64(IntPtr self, ulong steamId);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern ulong SteamAPI_SteamNetworkingIdentity_GetSteamID64(IntPtr self);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void SteamAPI_SteamNetworkingMessage_t_Release(IntPtr self);

        /// <summary>Liest einen UTF-8-String, den Steam zurückgibt (Zeiger bleibt im Besitz von Steam).</summary>
        public static string ReadUtf8(IntPtr ptr)
        {
            return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
        }
    }
}
