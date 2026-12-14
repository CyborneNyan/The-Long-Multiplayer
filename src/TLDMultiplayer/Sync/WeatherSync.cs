using System;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using GameManager = Il2Cpp.GameManager;
using Weather = Il2Cpp.Weather;
using WeatherStage = Il2Cpp.WeatherStage;
using WeatherTransition = Il2Cpp.WeatherTransition;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 2.6: Wetter vom Host. Der Host sendet seine Region und Wetterstufe (z. B. Clear, Blizzard),
    /// der Client erzwingt dieselbe Stufe, wenn er in derselben Region ist.
    /// Erzwungen wird über WeatherTransition.ForceUnmanagedWeatherStage; beim Ende der Sitzung wird das aufgehoben.
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class WeatherSync
    {
        /// <summary>Zuletzt vom Host empfangenes Wetter (nur Client).</summary>
        public static bool HasHostWeather { get; private set; }
        public static string HostRegion { get; private set; }
        public static WeatherStage HostStage { get; private set; }

        private static float _lastSent = float.NegativeInfinity;
        private static WeatherStage _lastSentStage = WeatherStage.Undefined;
        private static bool _forced;
        private static WeatherStage _forcedStage = WeatherStage.Undefined;
        private static float _forcedAt = float.NegativeInfinity;
        private static bool _registered;
        private static bool _errorLogged;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.WeatherState, OnWeatherState);
            PeerConnections.Removed += id =>
            {
                HasHostWeather = false;
                Release("Verbindung getrennt");
            };
        }

        /// <summary>Jeden Frame: Host sendet bei Änderung sofort, sonst im Takt von Config.WeatherSyncSeconds.</summary>
        public static void Update(float now)
        {
            if (!PeerConnections.IsHost || PlayerSync.LocalScene == null) return;
            // Direkt nach dem Laden liefert das Spiel kurz eine alte Wetterstufe (Test 2026-12-14: Clear, 1 s später LightFog)
            if (now - PlayerSync.LocalSceneChangedAt < Config.WeatherSceneSettleSeconds) return;
            if (!TryReadLocal(out string region, out WeatherStage stage)) return;
            if (stage == _lastSentStage && now - _lastSent < Config.WeatherSyncSeconds) return;

            var peers = PeerConnections.GetConnected();
            if (peers.Count == 0) return;
            if (stage != _lastSentStage) Log.Info($"WeatherSync: Wetter beim Host jetzt {stage} ({region})");
            _lastSent = now;
            _lastSentStage = stage;

            byte[] data = new MessageWriter(MessageId.WeatherState).WriteString(region).WriteInt((int)stage).ToArray();
            foreach (ulong id in peers)
                SteamP2P.Send(id, data, reliable: false);
        }

        /// <summary>Eigene Region (Außenregion, auch wenn man in einem Gebäude ist) und Wetterstufe lesen.</summary>
        public static bool TryReadLocal(out string region, out WeatherStage stage)
        {
            region = null;
            stage = WeatherStage.Undefined;
            try
            {
                Weather weather = GameManager.GetWeatherComponent();
                if (weather == null) return false;
                stage = weather.GetWeatherStage();
                region = GetRegion();
                return region != null;
            }
            catch (Exception ex)
            {
                LogErrorOnce("WeatherSync: eigenes Wetter nicht lesbar", ex);
                return false;
            }
        }

        private static string GetRegion()
        {
            var set = GameManager.m_LastOutdoorSceneSet;
            string name = set != null ? set.name : null;
            return string.IsNullOrEmpty(name) ? PlayerSync.LocalScene : name;
        }

        private static void OnWeatherState(ulong sender, MessageReader reader)
        {
            string region = reader.ReadString();
            var stage = (WeatherStage)reader.ReadInt();
            if (PeerConnections.IsHost || !PeerConnections.IsConnected(sender)) return;

            HostRegion = region;
            HostStage = stage;
            HasHostWeather = true;

            if (PlayerSync.LocalScene == null) return;
            if (!TryReadLocal(out string ownRegion, out WeatherStage ownStage)) return;

            if (ownRegion != region)
            {
                // Andere Region: dort gilt das eigene Wetter
                Release($"andere Region als der Host ({ownRegion} / {region})");
                return;
            }
            if (ownStage == stage) return; // stimmt schon
            // Bereits erzwungen und der Übergang läuft noch: nicht neu starten
            if (_forced && _forcedStage == stage && UnityEngine.Time.unscaledTime - _forcedAt < Config.WeatherTransitionSeconds * 2f) return;

            try
            {
                WeatherTransition transition = GameManager.GetWeatherTransitionComponent();
                if (transition == null) return;
                transition.ForceUnmanagedWeatherStage(stage, Config.WeatherTransitionSeconds);
                _forced = true;
                _forcedStage = stage;
                _forcedAt = UnityEngine.Time.unscaledTime;
                Log.Info($"WeatherSync: Wetter vom Host übernommen: {stage} in {region} (war {ownStage}, Übergang {Config.WeatherTransitionSeconds} s)");
            }
            catch (Exception ex)
            {
                LogErrorOnce("WeatherSync: Wetter konnte nicht gesetzt werden", ex);
            }
        }

        /// <summary>Erzwungenes Wetter aufheben, das Spiel steuert das Wetter wieder selbst.</summary>
        public static void Release(string reason)
        {
            if (!_forced) return;
            _forced = false;
            _forcedStage = WeatherStage.Undefined;
            try
            {
                WeatherTransition transition = GameManager.GetWeatherTransitionComponent();
                if (transition != null) transition.ForceUnmanagedWeatherStage(WeatherStage.Undefined, Config.WeatherTransitionSeconds);
                Log.Info($"WeatherSync: eigenes Wetter wieder aktiv ({reason})");
            }
            catch (Exception ex)
            {
                LogErrorOnce("WeatherSync: erzwungenes Wetter konnte nicht aufgehoben werden", ex);
            }
        }

        private static void LogErrorOnce(string message, Exception ex)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            Log.Error(message, ex);
        }
    }
}
