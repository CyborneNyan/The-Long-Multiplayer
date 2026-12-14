using System;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using UnityEngine;
using GameManager = Il2Cpp.GameManager;
using TimeOfDay = Il2Cpp.TimeOfDay;
using UniStormWeatherSystem = Il2Cpp.UniStormWeatherSystem;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 2.5: Uhrzeit vom Host. Der Host sendet regelmäßig Tag und Tageszeit,
    /// der Client übernimmt sie, wenn seine Zeit um mehr als die Toleranz abweicht.
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class TimeSync
    {
        private const float MinutesPerDay = 24f * 60f;

        /// <summary>Zuletzt vom Host empfangene Zeit (nur Client).</summary>
        public static bool HasHostTime { get; private set; }
        public static int HostDay { get; private set; }
        public static float HostNormalizedTime { get; private set; }

        private static float _lastSent = float.NegativeInfinity;
        private static bool _registered;
        private static bool _errorLogged;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.TimeState, OnTimeState);
            PeerConnections.Removed += id => HasHostTime = false;
        }

        /// <summary>Jeden Frame: Host sendet im Takt von Config.TimeSyncSeconds.</summary>
        public static void Update(float now)
        {
            if (!PeerConnections.IsHost || PlayerSync.LocalScene == null) return;
            // Direkt nach dem Laden liefert das Spiel kurz eine alte Uhrzeit (Test 2026-12-14: zweimal 15:35 statt 15:17)
            if (now - PlayerSync.LocalSceneChangedAt < Config.TimeSceneSettleSeconds) return;
            if (now - _lastSent < Config.TimeSyncSeconds) return;
            if (!TryReadLocal(out int day, out float normalized)) return;

            var peers = PeerConnections.GetConnected();
            if (peers.Count == 0) return;
            _lastSent = now;

            byte[] data = new MessageWriter(MessageId.TimeState).WriteInt(day).WriteFloat(normalized).ToArray();
            foreach (ulong id in peers)
                SteamP2P.Send(id, data, reliable: false);
        }

        /// <summary>Eigene Zeit lesen: Tag und Tageszeit (0 = Mitternacht, 0,5 = Mittag).</summary>
        public static bool TryReadLocal(out int day, out float normalized)
        {
            day = 0;
            normalized = 0f;
            try
            {
                TimeOfDay tod = GameManager.GetTimeOfDayComponent();
                if (tod == null) return false;
                day = tod.GetDayNumber();
                normalized = tod.GetNormalizedTime();
                return true;
            }
            catch (Exception ex)
            {
                LogErrorOnce("TimeSync: eigene Uhrzeit nicht lesbar", ex);
                return false;
            }
        }

        private static void OnTimeState(ulong sender, MessageReader reader)
        {
            int day = reader.ReadInt();
            float normalized = reader.ReadFloat();
            if (PeerConnections.IsHost || !PeerConnections.IsConnected(sender)) return;

            HostDay = day;
            HostNormalizedTime = normalized;
            HasHostTime = true;

            if (PlayerSync.LocalScene == null) return; // nicht im Spiel: später beim nächsten Paket
            if (Time.unscaledTime - PlayerSync.LocalSceneChangedAt < Config.TimeSceneSettleSeconds) return; // eigener Szenenwechsel: Uhrzeit erst nach dem Laden angleichen
            if (RestSync.IsActive) return; // gemeinsames Schlafen/Warten: Zeit läuft bei beiden selbst, danach angleichen (3.1)
            if (!TryReadLocal(out int ownDay, out float ownNormalized)) return;

            float diffMinutes = ((day - ownDay) + (normalized - ownNormalized)) * MinutesPerDay;
            if (Mathf.Abs(diffMinutes) <= Config.TimeSyncToleranceMinutes) return;

            try
            {
                GameManager.GetTimeOfDayComponent().SetNormalizedTime(normalized);
                if (day != ownDay)
                {
                    UniStormWeatherSystem uniStorm = GameManager.GetUniStorm();
                    if (uniStorm != null) uniStorm.SetDayNumber(day);
                }
                TryReadLocal(out int newDay, out float newNormalized);
                Log.Info($"TimeSync: Uhrzeit vom Host übernommen: Tag {day}, {Format(normalized)} " +
                         $"(war Tag {ownDay}, {Format(ownNormalized)}; jetzt Tag {newDay}, {Format(newNormalized)})");
            }
            catch (Exception ex)
            {
                LogErrorOnce("TimeSync: Uhrzeit konnte nicht gesetzt werden", ex);
            }
        }

        /// <summary>Tageszeit als „HH:MM“.</summary>
        public static string Format(float normalized)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(normalized, 1f) * MinutesPerDay);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        private static void LogErrorOnce(string message, Exception ex)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            Log.Error(message, ex);
        }
    }
}
