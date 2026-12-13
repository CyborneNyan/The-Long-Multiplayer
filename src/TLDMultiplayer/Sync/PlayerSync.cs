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
        /// <summary>Zuletzt empfangener Zustand eines Mitspielers.</summary>
        public sealed class RemoteState
        {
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
            float rate = Config.PlayerSendRate;
            if (rate <= 0f || now - _lastSent < 1f / rate) return;

            List<ulong> peers = PeerConnections.GetConnected();
            if (peers.Count == 0) return;

            if (!TryReadLocal(out string scene, out Vector3 position, out float yaw, out float pitch)) return;
            _lastSent = now;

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
                Log.Info($"PlayerSync: erster Spielerzustand von {sender} (Szene {scene})");
            }
            else if (!IsNewer(sequence, state.Sequence))
            {
                return; // verspätetes altes Paket
            }

            if (state.Scene != null && state.Scene != scene)
                Log.Info($"PlayerSync: {sender} wechselt Szene {state.Scene} → {scene}");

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
    }
}
