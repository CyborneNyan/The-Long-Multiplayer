using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using TLDMultiplayer.Network.Steam;
using UnityEngine;
using GameManager = Il2Cpp.GameManager;
using InterfaceManager = Il2Cpp.InterfaceManager;
using Panel_Rest = Il2Cpp.Panel_Rest;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.1: gemeinsam schlafen bzw. warten (entschieden 2026-12-13).
    /// Will ein Spieler schlafen/warten, hält Patches\RestPatches.cs das an und meldet es hier.
    /// Erst wenn beide wollen, legt der Host die Dauer fest (die kürzere) und beide starten gleichzeitig.
    /// Wacht einer auf (fertig, geweckt, abgebrochen), wacht der andere auch auf.
    /// </summary>
    public static class RestSync
    {
        private sealed class Request
        {
            public float Hours;
            public bool PassTimeOnly;
            public bool WakeAtFullRest;
        }

        private static Request _local;
        private static Request _remote;
        private static bool _active;
        private static bool _sawRunning;
        private static float _startedAt;
        // Wunsch gestellt um (unscaledTime) und Spielerposition dabei, für den Abbruch beim Warten auf den Mitspieler
        private static float _requestedAt;
        private static Vector3? _requestedPos;
        private static bool _endedByRemote;
        private static bool _registered;
        private static GUIStyle _overlayStyle;

        /// <summary>true, solange Patches\RestPatches.cs den nächsten Aufruf durchlassen soll (eigener Start).</summary>
        public static bool Bypass { get; private set; }

        /// <summary>Gemeinsames Schlafen/Warten läuft (Uhrzeit-Korrektur pausiert).</summary>
        public static bool IsActive => _active;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            MessageRouter.Register(MessageId.RestRequest, OnRestRequest);
            MessageRouter.Register(MessageId.RestCancel, OnRestCancel);
            MessageRouter.Register(MessageId.RestStart, OnRestStart);
            MessageRouter.Register(MessageId.RestEnd, OnRestEnd);
            PeerConnections.Removed += OnPeerRemoved;
        }

        /// <summary>
        /// Soll Schlafen/Warten abgestimmt werden? Nur wenn ein Mitspieler verbunden und im Spiel ist,
        /// sonst schläft man allein wie ohne Mod.
        /// </summary>
        public static bool ShouldCoordinate()
        {
            foreach (ulong id in PeerConnections.GetConnected())
            {
                PlayerSync.RemoteState state = PlayerSync.GetRemote(id);
                if (state != null && state.InGame) return true;
            }
            return false;
        }

        /// <summary>
        /// Würde das Spiel jetzt so lange Schlafen erlauben (genug Müdigkeit, keine Angst)?
        /// Wenn nicht, soll das Spiel normal reagieren (eigene Meldung), statt einen Wunsch zu senden.
        /// Bei Fehlern true, dann wie bisher abstimmen.
        /// </summary>
        public static bool GameAllowsSleep(int hours)
        {
            try
            {
                var rest = GameManager.GetRestComponent();
                if (rest == null) return true;
                bool allowed = rest.AllowedToSleepAmount(hours);
                bool fear = rest.IsFearOrAnxietyPreventingSleep();
                Log.Debug($"RestSync: Spiel-Prüfung für {hours} h: erlaubt={allowed}, Angst={fear}");
                return allowed && !fear;
            }
            catch (Exception ex)
            {
                Log.Error("RestSync: Prüfung, ob Schlafen erlaubt ist, fehlgeschlagen", ex);
                return true;
            }
        }

        /// <summary>Aus dem Patch: Spieler hat Schlafen/Warten gewählt. Statt zu starten auf den Mitspieler warten.</summary>
        public static void RequestLocal(float hours, bool passTimeOnly, bool wakeAtFullRest)
        {
            _local = new Request { Hours = hours, PassTimeOnly = passTimeOnly, WakeAtFullRest = wakeAtFullRest };
            _requestedAt = Time.unscaledTime;
            _requestedPos = ReadPlayerPosition();
            Log.Info($"RestSync: eigener Wunsch {Describe(_local)}, warte auf Mitspieler");
            SendToAll(new MessageWriter(MessageId.RestRequest).WriteFloat(hours).WriteBool(passTimeOnly).ToArray());
            TryStartAsHost();
        }

        /// <summary>
        /// Eigenen Wunsch zurückziehen, bevor es losging (Pausenmenü geöffnet, bewegt, Zeitlimit, Rast-Menü abgebrochen).
        /// Test 2026-12-14: Das Rast-Menü ist beim Warten schon zu, „Menü schließen“ allein reichte nicht.
        /// </summary>
        public static void CancelLocal(string reason)
        {
            if (_local == null || _active) return;
            _local = null;
            Log.Info($"RestSync: eigener Wunsch zurückgezogen ({reason})");
            SendToAll(new MessageWriter(MessageId.RestCancel).ToArray());
        }

        /// <summary>Jeden Frame: Ende des gemeinsamen Schlafens/Wartens erkennen.</summary>
        public static void Update(float now)
        {
            CheckPendingRequest(now);
            if (!_active) return;

            bool running = IsLocalResting();
            if (running)
            {
                _sawRunning = true;
                return;
            }
            if (!_sawRunning)
            {
                if (now - _startedAt > Config.RestStartTimeoutSeconds)
                {
                    Log.Warning($"RestSync: Schlafen/Warten hat nach {Config.RestStartTimeoutSeconds} s nicht begonnen, abgebrochen");
                    FinishLocal(notifyOther: true);
                }
                return;
            }

            // Lief und läuft nicht mehr: fertig, geweckt oder abgebrochen
            Log.Info($"RestSync: eigenes Schlafen/Warten beendet{(_endedByRemote ? " (vom Mitspieler beendet)" : "")}");
            FinishLocal(notifyOther: !_endedByRemote);
        }

        /// <summary>Aus OnGUI: Hinweis oben in der Mitte, während man wartet oder der Mitspieler wartet.</summary>
        public static void DrawOverlay()
        {
            string text = null;
            if (_local != null && !_active)
                text = $"Warte auf Mitspieler: {Describe(_local)} … (Esc oder Bewegen = abbrechen)";
            else if (_remote != null && !_active && _local == null)
                text = $"Mitspieler möchte {Describe(_remote)} – zum gemeinsamen Schlafen/Warten selbst Rast wählen";
            if (text == null) return;

            if (_overlayStyle == null)
                _overlayStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 16, wordWrap = true };
            const float width = 620f, height = 44f;
            GUI.Box(new Rect((Screen.width - width) / 2f, 40f, width, height), text, _overlayStyle);
        }

        /// <summary>Beim Warten auf den Mitspieler: abbrechen, wenn man sich bewegt oder das Zeitlimit abläuft.</summary>
        private static void CheckPendingRequest(float now)
        {
            if (_local == null || _active) return;
            if (now - _requestedAt > Config.RestRequestTimeoutSeconds)
            {
                CancelLocal($"Mitspieler hat nach {Config.RestRequestTimeoutSeconds:F0} s nicht mitgemacht");
                return;
            }
            if (_requestedPos == null) return;
            Vector3? pos = ReadPlayerPosition();
            if (pos == null) return;
            float moved = Vector3.Distance(_requestedPos.Value, pos.Value);
            if (moved > Config.RestCancelMoveDistance)
                CancelLocal($"bewegt ({moved:F1} m)");
        }

        private static Vector3? ReadPlayerPosition()
        {
            try
            {
                Transform player = GameManager.GetPlayerTransform();
                return player != null ? player.position : (Vector3?)null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---- Empfang ----

        private static void OnRestRequest(ulong sender, MessageReader reader)
        {
            float hours = reader.ReadFloat();
            bool passTimeOnly = reader.ReadBool();
            if (!PeerConnections.IsConnected(sender)) return;
            _remote = new Request { Hours = hours, PassTimeOnly = passTimeOnly };
            Log.Info($"RestSync: {NetworkSession.GetName(sender)} möchte {Describe(_remote)}");
            TryStartAsHost();
        }

        private static void OnRestCancel(ulong sender, MessageReader reader)
        {
            if (_remote == null || _active) return;
            _remote = null;
            Log.Info($"RestSync: {NetworkSession.GetName(sender)} hat den Wunsch zurückgezogen");
        }

        private static void OnRestStart(ulong sender, MessageReader reader)
        {
            float hours = reader.ReadFloat();
            if (PeerConnections.IsHost) return;
            if (_local == null)
            {
                Log.Warning($"RestSync: Start vom Host ({hours:F1} h) erhalten, aber kein eigener Wunsch mehr – ignoriert");
                SendToAll(new MessageWriter(MessageId.RestEnd).ToArray());
                return;
            }
            StartLocal(hours);
        }

        private static void OnRestEnd(ulong sender, MessageReader reader)
        {
            _remote = null;
            if (!_active) return;
            Log.Info($"RestSync: {NetworkSession.GetName(sender)} ist aufgewacht, beende eigenes Schlafen/Warten");
            _endedByRemote = true;
            if (!_sawRunning)
            {
                FinishLocal(notifyOther: false);
                return;
            }
            StopLocalResting();
        }

        private static void OnPeerRemoved(ulong steamId)
        {
            _remote = null;
            if (_local != null && !_active)
            {
                _local = null;
                Log.Info("RestSync: Mitspieler weg, eigener Wunsch verworfen (Rast bitte neu wählen)");
            }
        }

        // ---- Ablauf ----

        /// <summary>Nur Host: wollen beide, die kürzere Dauer festlegen und beide starten.</summary>
        private static void TryStartAsHost()
        {
            if (!PeerConnections.IsHost || _active || _local == null || _remote == null) return;
            float hours = Mathf.Min(_local.Hours, _remote.Hours);
            Log.Info($"RestSync: beide bereit, Start mit {hours:F1} h (Host {_local.Hours:F1} h, Client {_remote.Hours:F1} h)");
            SendToAll(new MessageWriter(MessageId.RestStart).WriteFloat(hours).ToArray());
            StartLocal(hours);
        }

        private static void StartLocal(float hours)
        {
            Request request = _local;
            _local = null;
            _remote = null;
            _active = true;
            _sawRunning = false;
            _endedByRemote = false;
            _startedAt = Time.unscaledTime;

            try
            {
                Panel_Rest panel = InterfaceManager.GetPanel<Panel_Rest>();
                if (panel == null) throw new InvalidOperationException("Panel_Rest nicht gefunden");
                Bypass = true;
                if (request.PassTimeOnly)
                {
                    panel.DoPassTime(hours);
                }
                else
                {
                    int wholeHours = Mathf.Max(1, Mathf.RoundToInt(hours));
                    panel.DoRest(wholeHours, request.WakeAtFullRest);
                }
                Log.Info($"RestSync: gemeinsam gestartet: {(request.PassTimeOnly ? "warten" : "schlafen")} {hours:F1} h");
            }
            catch (Exception ex)
            {
                Log.Error("RestSync: Schlafen/Warten konnte nicht gestartet werden", ex);
                FinishLocal(notifyOther: true);
            }
            finally
            {
                Bypass = false;
            }
        }

        private static void FinishLocal(bool notifyOther)
        {
            _active = false;
            _sawRunning = false;
            _endedByRemote = false;
            if (notifyOther) SendToAll(new MessageWriter(MessageId.RestEnd).ToArray());
        }

        private static bool IsLocalResting()
        {
            try
            {
                var rest = GameManager.GetRestComponent();
                var passTime = GameManager.GetPassTime();
                return (rest != null && rest.IsSleeping()) || (passTime != null && passTime.IsPassingTime());
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void StopLocalResting()
        {
            try
            {
                var rest = GameManager.GetRestComponent();
                if (rest != null && rest.IsSleeping()) rest.EndSleeping(false);
                var passTime = GameManager.GetPassTime();
                if (passTime != null && passTime.IsPassingTime()) passTime.End();
            }
            catch (Exception ex)
            {
                Log.Error("RestSync: eigenes Schlafen/Warten konnte nicht beendet werden", ex);
            }
        }

        private static void SendToAll(byte[] data)
        {
            List<ulong> peers = PeerConnections.GetConnected();
            foreach (ulong id in peers)
                SteamP2P.Send(id, data, reliable: true);
        }

        private static string Describe(Request r) => $"{(r.PassTimeOnly ? "warten" : "schlafen")} {r.Hours:F1} h";
    }
}
