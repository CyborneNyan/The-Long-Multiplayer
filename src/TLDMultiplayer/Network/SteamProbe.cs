using System;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network.Steam;

namespace TLDMultiplayer.Network
{
    /// <summary>
    /// Diagnose aus Roadmap 1.1: Prüft einmalig, ob die vom Spiel geladene steam_api64.dll über SteamNative
    /// erreichbar ist, und schreibt das Ergebnis per Log.Debug (nur bei aktivem DebugLogging). Details: docs\Steam.md
    /// </summary>
    public static class SteamProbe
    {
        private static bool _done;

        /// <summary>Bei jedem Szenenwechsel aufrufen; prüft genau einmal, sobald Steam bereit ist.</summary>
        public static void TryRun(string sceneName)
        {
            if (_done || !Config.DebugLogging) return;

            try
            {
                if (!SteamNative.SteamAPI_IsSteamRunning())
                {
                    Log.Debug($"SteamProbe ({sceneName}): Steam läuft noch nicht");
                    return;
                }

                IntPtr user = SteamNative.SteamAPI_SteamUser_v021();
                if (user == IntPtr.Zero)
                {
                    // Spiel hat SteamAPI noch nicht initialisiert, beim nächsten Szenenwechsel erneut versuchen
                    Log.Debug($"SteamProbe ({sceneName}): SteamUser noch nicht verfügbar");
                    return;
                }

                ulong steamId = SteamNative.SteamAPI_ISteamUser_GetSteamID(user);
                IntPtr friends = SteamNative.SteamAPI_SteamFriends_v017();
                string name = friends != IntPtr.Zero
                    ? SteamNative.ReadUtf8(SteamNative.SteamAPI_ISteamFriends_GetPersonaName(friends))
                    : "(unbekannt)";
                bool hasMatchmaking = SteamNative.SteamAPI_SteamMatchmaking_v009() != IntPtr.Zero;
                bool hasNetworkingMessages = SteamNative.SteamAPI_SteamNetworkingMessages_SteamAPI_v002() != IntPtr.Zero;

                Log.Debug($"SteamProbe ({sceneName}): Steam läuft, Name '{name}', SteamID {steamId}, " +
                          $"Matchmaking {(hasMatchmaking ? "verfügbar" : "FEHLT")}, " +
                          $"NetworkingMessages {(hasNetworkingMessages ? "verfügbar" : "FEHLT")}");
                _done = true;
            }
            catch (Exception ex)
            {
                Log.Error("SteamProbe fehlgeschlagen", ex);
                _done = true;
            }
        }
    }
}
