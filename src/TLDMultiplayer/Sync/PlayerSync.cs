using System;
using System.Collections.Generic;
using GameManager = Il2Cpp.GameManager;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using UnityEngine;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 2.1: eigenen Spielerzustand (Szene, Position, Blickrichtung) regelmäßig an alle verbundenen
    /// Mitspieler senden und den empfangenen Zustand der Mitspieler speichern.
    /// Darstellung der Mitspieler folgt in 2.2. Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class PlayerSync
    {
        /// <summary>Eine empfangene Position mit Ankunftszeit (für die Glättung, Roadmap 2.3).</summary>
        public struct Snapshot
        {
            public float Time;
            public Vector3 Position;
            public float Yaw;
        }

        // Höchstzahl gemerkter Positionen pro Mitspieler (bei 10/s reicht das für 2 s)
        private const int MaxSnapshots = 20;

        /// <summary>Zuletzt empfangener Zustand eines Mitspielers.</summary>
        public sealed class RemoteState
        {
            /// <summary>false = Mitspieler ist im Hauptmenü oder lädt (leere Szene empfangen).</summary>
            public bool InGame;

            /// <summary>Letzte Positionen, älteste zuerst.</summary>
            public readonly List<Snapshot> Snapshots = new List<Snapshot>();

            /// <summary>
            /// Geglättete Position und Drehung zum Zeitpunkt renderTime (= jetzt − InterpolationDelay).
            /// Zwischen zwei bekannten Positionen wird überblendet; fehlen neuere, bleibt die Figur auf der letzten stehen.
            /// </summary>
            public void Sample(float renderTime, out Vector3 position, out float yaw)
            {
                position = Position;
                yaw = Yaw;
                int count = Snapshots.Count;
                if (count == 0) return;

                if (renderTime <= Snapshots[0].Time)
                {
                    position = Snapshots[0].Position;
                    yaw = Snapshots[0].Yaw;
                    return;
                }
                for (int i = count - 1; i > 0; i--)
                {
                    Snapshot a = Snapshots[i - 1];
                    Snapshot b = Snapshots[i];
                    if (renderTime < a.Time) continue;
                    if (renderTime >= b.Time) break; // neuer als alles Bekannte: auf der letzten stehen bleiben
                    float t = (renderTime - a.Time) / Mathf.Max(b.Time - a.Time, 0.0001f);
                    position = Vector3.Lerp(a.Position, b.Position, t);
                    yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
                    return;
                }
                Snapshot last = Snapshots[count - 1];
                position = last.Position;
                yaw = last.Yaw;
            }

            public uint Sequence;
            public string Scene;
            public Vector3 Position;
            public float Yaw;
            public float Pitch;
            public float ReceivedAt;
            public float LastDebugLog = float.NegativeInfinity;
        }

        private static readonly Dictionary<ulong, RemoteState> _remote = new Dictionary<ulong, RemoteState>();
        private static uint _sequence;
        private static float _lastSent = float.NegativeInfinity;
        private static bool _registered;
        private static bool _readErrorLogged;

        /// <summary>Eigene Szene (null = nicht im Spiel). Wird in Update jeden Frame neu gelesen.</summary>
        public static string LocalScene { get; private set; }
        /// <summary>Zeitpunkt des letzten eigenen Szenenwechsels (Unity-Zeit).</summary>
        public static float LocalSceneChangedAt { get; private set; } = float.NegativeInfinity;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.PlayerState, OnPlayerState);
            PeerConnections.Removed += id => _remote.Remove(id);
        }

        /// <summary>Letzter Zustand eines Mitspielers oder null, wenn noch keiner angekommen ist.</summary>
        public static RemoteState GetRemote(ulong steamId) => _remote.TryGetValue(steamId, out RemoteState s) ? s : null;

        /// <summary>Jeden Frame aufrufen. Sendet im Takt von Config.PlayerSendRate.</summary>
        public static void Update(float now)
        {
            bool inGame = TryReadLocal(out string scene, out Vector3 position, out float yaw, out float pitch);
            string localScene = inGame ? scene : null;
            if (localScene != LocalScene)
            {
                Log.Debug($"PlayerSync: eigene Szene {LocalScene ?? "(nicht im Spiel)"} → {localScene ?? "(nicht im Spiel)"}");
                LocalScene = localScene;
                LocalSceneChangedAt = now;
            }

            // Im Spiel PlayerSendRate mal pro Sekunde, sonst „nicht im Spiel“ alle NotInGameSendSeconds
            float rate = Config.PlayerSendRate;
            float interval = inGame ? (rate > 0f ? 1f / rate : float.PositiveInfinity) : Config.NotInGameSendSeconds;
            if (now - _lastSent < interval) return;

            List<ulong> peers = PeerConnections.GetConnected();
            if (peers.Count == 0) return;
            _lastSent = now;

            if (!inGame)
            {
                scene = string.Empty;
                position = default;
                yaw = 0f;
                pitch = 0f;
            }

            byte[] data = new MessageWriter(MessageId.PlayerState)
                .WriteUInt(++_sequence)
                .WriteString(scene)
                .WriteVector3(position)
                .WriteFloat(yaw)
                .WriteFloat(pitch)
                .ToArray();
            foreach (ulong id in peers)
                SteamP2P.Send(id, data, reliable: false);
        }

        /// <summary>Eigenen Zustand aus dem Spiel lesen. false, wenn kein Spieler da ist (Hauptmenü, Laden).</summary>
        private static bool TryReadLocal(out string scene, out Vector3 position, out float yaw, out float pitch)
        {
            scene = null; position = default; yaw = 0f; pitch = 0f;
            try
            {
                if (GameManager.IsMainMenuActive() || GameManager.IsEmptySceneActive()) return false;

                Transform player = GameManager.GetPlayerTransform();
                Camera camera = GameManager.GetMainCamera();
                if (player == null || camera == null) return false;

                scene = GameManager.m_ActiveScene ?? string.Empty;
                position = player.position;
                Vector3 euler = camera.transform.eulerAngles;
                yaw = euler.y;
                pitch = NormalizeAngle(euler.x);
                return true;
            }
            catch (Exception ex)
            {
                // Nur einmal melden, sonst flutet es das Log jeden Frame
                if (!_readErrorLogged)
                {
                    _readErrorLogged = true;
                    Log.Error("PlayerSync: eigenen Spielerzustand nicht lesbar", ex);
                }
                return false;
            }
        }

        private static void OnPlayerState(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;

            uint sequence = reader.ReadUInt();
            string scene = reader.ReadString();
            Vector3 position = reader.ReadVector3();
            float yaw = reader.ReadFloat();
            float pitch = reader.ReadFloat();

            if (!_remote.TryGetValue(sender, out RemoteState state))
            {
                state = new RemoteState();
                _remote[sender] = state;
                Log.Info($"PlayerSync: erster Spielerzustand von {NetworkSession.GetName(sender)} ({SceneText(scene)})");
            }
            else if (!IsNewer(sequence, state.Sequence))
            {
                return; // verspätetes altes Paket
            }

            bool inGame = !string.IsNullOrEmpty(scene);
            bool sceneChanged = state.Scene != null && state.Scene != scene;
            if (sceneChanged)
                Log.Info($"PlayerSync: {NetworkSession.GetName(sender)} ist jetzt {SceneText(scene)} (du: {LocalScene ?? "nicht im Spiel"})");
            state.InGame = inGame;

            if (!inGame)
            {
                // Hauptmenü oder Laden: keine Position, alte verwerfen
                state.Snapshots.Clear();
                state.Sequence = sequence;
                state.Scene = scene;
                state.ReceivedAt = Time.unscaledTime;
                return;
            }

            // Szenenwechsel oder großer Sprung: nicht gleiten, sondern direkt umsetzen
            if (sceneChanged || (state.Snapshots.Count > 0 &&
                Vector3.Distance(state.Snapshots[state.Snapshots.Count - 1].Position, position) > Config.TeleportDistance))
            {
                if (!sceneChanged) Log.Debug($"PlayerSync: {sender} springt, Figur wird umgesetzt");
                state.Snapshots.Clear();
            }
            state.Snapshots.Add(new Snapshot { Time = Time.unscaledTime, Position = position, Yaw = yaw });
            if (state.Snapshots.Count > MaxSnapshots) state.Snapshots.RemoveAt(0);

            state.Sequence = sequence;
            state.Scene = scene;
            state.Position = position;
            state.Yaw = yaw;
            state.Pitch = pitch;
            state.ReceivedAt = Time.unscaledTime;

            if (Config.DebugLogging && state.ReceivedAt - state.LastDebugLog >= Config.PlayerDebugLogSeconds)
            {
                state.LastDebugLog = state.ReceivedAt;
                Log.Debug($"PlayerSync: {sender} #{sequence} Szene {scene}, Pos {Format(position)}, Drehung {yaw:F0}°, Blick {pitch:F0}°");
            }
        }

        /// <summary>Laufende Nummer neuer als die letzte? (berücksichtigt Überlauf)</summary>
        private static bool IsNewer(uint a, uint b) => (int)(a - b) > 0;

        private static float NormalizeAngle(float angle) => angle > 180f ? angle - 360f : angle;

        public static string Format(Vector3 v) => $"{v.x:F0} / {v.y:F0} / {v.z:F0}";

        private static string SceneText(string scene) => string.IsNullOrEmpty(scene) ? "nicht im Spiel" : $"in {scene}";
    }
}
