using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TLDMultiplayer.Core;

namespace TLDMultiplayer.Network.Steam
{
    /// <summary>Ein Freund, der gerade TLD spielt und in einer Lobby ist.</summary>
    public readonly struct HostingFriend
    {
        public readonly ulong SteamId;
        public readonly string Name;
        public readonly ulong LobbyId;

        public HostingFriend(ulong steamId, string name, ulong lobbyId)
        {
            SteamId = steamId;
            Name = name;
            LobbyId = lobbyId;
        }
    }

    /// <summary>
    /// Steam-Lobby: erstellen, beitreten, verlassen, Mitglieder abfragen.
    /// Alles per Polling (Poll regelmäßig aufrufen), keine Steam-Callbacks (siehe docs\Steam.md).
    /// </summary>
    public sealed class SteamLobby
    {
        public enum LobbyState { None, Creating, Joining, InLobby }

        /// <summary>Schlüssel in den Lobby-Daten, an dem eine Lobby dieser Mod erkannt wird (Wert: Mod-Version).</summary>
        private const string LobbyDataModKey = "tldmp_version";

        public LobbyState State { get; private set; } = LobbyState.None;
        public ulong LobbyId { get; private set; }
        public bool IsOwner { get; private set; }
        public ulong OwnerId { get; private set; }
        public IReadOnlyList<ulong> Members => _members;

        /// <summary>Lobby erstellt bzw. betreten.</summary>
        public event Action Entered;
        /// <summary>Erstellen oder Beitreten fehlgeschlagen (Grund als Text).</summary>
        public event Action<string> Failed;
        public event Action<ulong> MemberJoined;
        public event Action<ulong> MemberLeft;
        /// <summary>Die Lobby ist bei Steam nicht mehr vorhanden (z. B. Steam-Verbindung weg).</summary>
        public event Action Lost;

        private readonly List<ulong> _members = new List<ulong>();
        private ulong _pendingCall;

        /// <summary>Lobby erstellen (nur für Freunde sichtbar).</summary>
        public void Create(int maxPlayers)
        {
            if (State != LobbyState.None) return;
            IntPtr mm = SteamPipe.Matchmaking;
            _pendingCall = SteamNative.SteamAPI_ISteamMatchmaking_CreateLobby(mm, SteamNative.LobbyTypeFriendsOnly, maxPlayers);
            State = LobbyState.Creating;
            Log.Info($"Lobby wird erstellt (max. {maxPlayers} Spieler) …");
        }

        /// <summary>Einer bestehenden Lobby beitreten.</summary>
        public void Join(ulong lobbyId)
        {
            if (State != LobbyState.None) return;
            IntPtr mm = SteamPipe.Matchmaking;
            _pendingCall = SteamNative.SteamAPI_ISteamMatchmaking_JoinLobby(mm, lobbyId);
            State = LobbyState.Joining;
            Log.Info($"Trete Lobby {lobbyId} bei …");
        }

        /// <summary>Lobby verlassen und Zustand zurücksetzen.</summary>
        public void Leave()
        {
            if (LobbyId != 0)
            {
                SteamNative.SteamAPI_ISteamMatchmaking_LeaveLobby(SteamPipe.Matchmaking, LobbyId);
                Log.Info($"Lobby {LobbyId} verlassen");
            }
            Reset();
        }

        /// <summary>Regelmäßig aufrufen: wertet ausstehende Ergebnisse aus und gleicht die Mitgliederliste ab.</summary>
        public void Poll(ulong localSteamId)
        {
            switch (State)
            {
                case LobbyState.Creating:
                    PollCreate(localSteamId);
                    break;
                case LobbyState.Joining:
                    PollJoin(localSteamId);
                    break;
                case LobbyState.InLobby:
                    PollMembers(localSteamId);
                    break;
            }
        }

        /// <summary>Freunde, die gerade TLD spielen und in einer Lobby sind.</summary>
        public static List<HostingFriend> GetHostingFriends()
        {
            var result = new List<HostingFriend>();
            IntPtr friends = SteamNative.SteamAPI_SteamFriends_v017();
            IntPtr utils = SteamNative.SteamAPI_SteamUtils_v010();
            if (friends == IntPtr.Zero || utils == IntPtr.Zero) return result;

            uint ownAppId = SteamNative.SteamAPI_ISteamUtils_GetAppID(utils);
            IntPtr info = Marshal.AllocHGlobal(SteamNative.FriendGameInfoSize);
            try
            {
                int count = SteamNative.SteamAPI_ISteamFriends_GetFriendCount(friends, SteamNative.FriendFlagImmediate);
                for (int i = 0; i < count; i++)
                {
                    ulong friendId = SteamNative.SteamAPI_ISteamFriends_GetFriendByIndex(friends, i, SteamNative.FriendFlagImmediate);
                    if (!SteamNative.SteamAPI_ISteamFriends_GetFriendGamePlayed(friends, friendId, info)) continue;

                    ulong gameId = (ulong)Marshal.ReadInt64(info, 0);
                    ulong lobbyId = (ulong)Marshal.ReadInt64(info, SteamNative.FriendGameInfoLobbyOffset);
                    if ((gameId & SteamNative.GameIdAppIdMask) != ownAppId || lobbyId == 0) continue;

                    string name = SteamNative.ReadUtf8(SteamNative.SteamAPI_ISteamFriends_GetFriendPersonaName(friends, friendId));
                    result.Add(new HostingFriend(friendId, name, lobbyId));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(info);
            }
            return result;
        }

        private void PollCreate(ulong localSteamId)
        {
            if (!TryTakeCallResult(SteamNative.CallbackIdLobbyCreated, SteamNative.LobbyCreatedSize, out byte[] data, out string error))
            {
                if (error != null) Fail($"Lobby erstellen fehlgeschlagen: {error}");
                return;
            }

            int result = BitConverter.ToInt32(data, 0);
            ulong lobbyId = BitConverter.ToUInt64(data, 8);
            if (result != SteamNative.ResultOk || lobbyId == 0)
            {
                Fail($"Lobby erstellen fehlgeschlagen (Steam-Ergebnis {result})");
                return;
            }

            LobbyId = lobbyId;
            IsOwner = true;
            OwnerId = localSteamId;
            State = LobbyState.InLobby;
            SteamNative.SteamAPI_ISteamMatchmaking_SetLobbyData(SteamPipe.Matchmaking, lobbyId, LobbyDataModKey, ModInfo.Version);
            Log.Info($"Lobby erstellt: {lobbyId}");
            PollMembers(localSteamId);
            Entered?.Invoke();
        }

        private void PollJoin(ulong localSteamId)
        {
            if (!TryTakeCallResult(SteamNative.CallbackIdLobbyEnter, SteamNative.LobbyEnterSize, out byte[] data, out string error))
            {
                if (error != null) Fail($"Beitreten fehlgeschlagen: {error}");
                return;
            }

            ulong lobbyId = BitConverter.ToUInt64(data, 0);
            int response = BitConverter.ToInt32(data, SteamNative.LobbyEnterResponseOffset);
            if (response != SteamNative.ChatRoomEnterSuccess || lobbyId == 0)
            {
                Fail($"Beitreten fehlgeschlagen (Steam-Antwort {response})");
                return;
            }

            LobbyId = lobbyId;
            IntPtr mm = SteamPipe.Matchmaking;
            string modVersion = SteamNative.ReadUtf8(SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyData(mm, lobbyId, LobbyDataModKey));
            if (string.IsNullOrEmpty(modVersion))
            {
                SteamNative.SteamAPI_ISteamMatchmaking_LeaveLobby(mm, lobbyId);
                LobbyId = 0;
                Fail("Diese Lobby gehört nicht zu TLDMultiplayer");
                return;
            }
            if (modVersion != ModInfo.Version)
            {
                // Genaue Versionsprüfung kommt in Roadmap 1.3, hier nur ein Hinweis
                Log.Warning($"Host nutzt Mod-Version {modVersion}, du {ModInfo.Version}");
            }

            OwnerId = SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyOwner(mm, lobbyId);
            IsOwner = OwnerId == localSteamId;
            State = LobbyState.InLobby;
            Log.Info($"Lobby {lobbyId} beigetreten, Host: {OwnerId}");
            PollMembers(localSteamId);
            Entered?.Invoke();
        }

        private void PollMembers(ulong localSteamId)
        {
            IntPtr mm = SteamPipe.Matchmaking;
            int count = SteamNative.SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(mm, LobbyId);
            if (count <= 0)
            {
                // Mindestens man selbst müsste drin sein; 0 heißt: Lobby weg
                Log.Warning($"Lobby {LobbyId} ist nicht mehr vorhanden");
                Lost?.Invoke();
                return;
            }
            var current = new List<ulong>(count);
            for (int i = 0; i < count; i++)
                current.Add(SteamNative.SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(mm, LobbyId, i));

            var joined = current.FindAll(id => !_members.Contains(id));
            var left = _members.FindAll(id => !current.Contains(id));
            _members.Clear();
            _members.AddRange(current);

            // Ereignisse erst nach dem Abgleich auslösen: ein Empfänger darf dabei die Lobby verlassen
            foreach (ulong id in joined)
                if (id != localSteamId) MemberJoined?.Invoke(id);
            foreach (ulong id in left)
            {
                if (State != LobbyState.InLobby) break;
                if (id != localSteamId) MemberLeft?.Invoke(id);
            }
        }

        /// <summary>
        /// Holt das Ergebnis des ausstehenden Steam-Aufrufs von der eigenen Pipe. true = Ergebnis in data.
        /// false + error == null: noch nicht da. false + error != null: fehlgeschlagen.
        /// </summary>
        private bool TryTakeCallResult(int callbackId, int size, out byte[] data, out string error)
        {
            data = null;
            error = null;
            if (!SteamPipe.TryTakeResult(_pendingCall, out SteamPipe.CallResult result)) return false;

            if (result.Failed) error = "Steam meldet einen Fehler";
            else if (result.CallbackId != callbackId) error = $"unerwartetes Ergebnis (Callback {result.CallbackId})";
            else if (result.Data.Length < size) error = $"Ergebnis zu kurz ({result.Data.Length} statt {size} Bytes)";
            if (error != null) return false;

            data = result.Data;
            return true;
        }

        private void Fail(string reason)
        {
            Log.Warning(reason);
            Reset();
            Failed?.Invoke(reason);
        }

        private void Reset()
        {
            State = LobbyState.None;
            LobbyId = 0;
            IsOwner = false;
            OwnerId = 0;
            _pendingCall = 0;
            _members.Clear();
        }
    }
}
