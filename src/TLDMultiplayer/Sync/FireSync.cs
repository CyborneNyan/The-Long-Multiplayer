using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using Campfire = Il2Cpp.Campfire;
using CampfireState = Il2Cpp.CampfireState;
using Fire = Il2Cpp.Fire;
using FireManager = Il2Cpp.FireManager;
using FireState = Il2Cpp.FireState;
using GameManager = Il2Cpp.GameManager;
using GearItem = Il2Cpp.GearItem;
using GearManager = Il2Cpp.GearManager;
using HeatSourceManager = Il2Cpp.HeatSourceManager;
using ObjectGuid = Il2Cpp.ObjectGuid;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.4: Feuer (entschieden 2026-12-13: Öfen/Kamine und selbst gebaute Lagerfeuer).
    /// Statt viele Spielmethoden zu patchen, prüft die Mod im Takt von Config.FireSyncSeconds alle Feuerstellen der Szene
    /// (FireManager.m_Fires): Ändert sich der Zustand (an/aus/Glut), steigt die Restbrenndauer (nachgelegt)
    /// oder kommt eine neue Feuerstelle dazu (Lagerfeuer gebaut), wird der Stand als Spielstand-Daten (Fire.Serialize) gesendet.
    /// Der Mitspieler setzt das Feuer direkt auf brennend (Brenndauer, Wärmequelle, FireStateSet und Flammen-Effekt
    /// m_FX.TriggerStage, wie SkyCoop); reicht das nicht, Fallback über Fire.TurnOn mit kurz erzeugtem Brennstoff.
    /// „Aus“ wird nicht gesendet: Feuer gehen in TLD nur durch Abbrennen aus, das passiert bei beiden selbst.
    /// So kann ein missglücktes Übernehmen nie das echte Feuer des anderen ausmachen. „Ausgeblasen“ (Wind) wird gesendet.
    /// Zwischenstände beim Anzünden (Starting_*) werden nicht gesendet, sonst pendeln sie hin und her.
    /// Fehlt ein Lagerfeuer, wird es erzeugt (FireManager.InstantiateCampFire).
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class FireSync
    {
        private struct Known
        {
            public FireState State;
            public float Remaining;
        }

        private static SessionRecords _records;
        private static readonly Dictionary<string, Known> _known = new Dictionary<string, Known>();
        private static string _knownScene;
        private static float _lastPoll = float.NegativeInfinity;
        private static float _lastResync = float.NegativeInfinity;
        private static bool _registered;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            _records = new SessionRecords("FireSync", Apply);
            MessageRouter.Register(MessageId.FireState, OnReceived);
            // Neue Verbindung: Szene neu erfassen und dabei brennende Feuer senden (auch die aus dem Spielstand)
            PeerConnections.Connected += id => _knownScene = null;
            NetworkSession.Ended += () => { _knownScene = null; _known.Clear(); };
        }

        public static void Update(float now)
        {
            _records?.Update(now);
            if (!WorldIds.LocalReady(now) || now - _lastPoll < Config.FireSyncSeconds) return;
            _lastPoll = now;
            // Host: brennende Feuer regelmäßig zum Abgleich senden (Test 2026-12-15: Uhr des Partners sprang bei
            // Aktionen wie Zerlegen 2 h vor, sein Ofen brannte dadurch früher aus)
            bool resync = PeerConnections.IsHost && now - _lastResync >= Config.FireResyncSeconds;
            if (resync) _lastResync = now;
            Poll(resync);
        }

        // ---- Eigene Änderungen erkennen ----

        private static void Poll(bool resync)
        {
            string scene = PlayerSync.LocalScene;
            bool baseline = scene != _knownScene; // erste Prüfung in der Szene: merken, nur brennende Feuer senden
            if (baseline)
            {
                _known.Clear();
                _knownScene = scene;
            }
            bool connected = PeerConnections.GetConnected().Count > 0;

            var fires = FireManager.m_Fires;
            if (fires == null) return;
            for (int i = 0; i < fires.Count; i++)
            {
                Fire fire = fires[i];
                if (fire == null) continue;
                string guid = WorldIds.GetGuid(fire.gameObject);
                if (guid == null) continue;

                var now = new Known { State = fire.GetFireState(), Remaining = fire.GetRemainingLifeTimeSeconds() };
                bool isNew = !_known.TryGetValue(guid, out Known before);
                _known[guid] = now;
                if (!connected) continue;
                if (baseline)
                {
                    // Feuer, das schon brennt (z. B. aus dem Spielstand), sonst würde es nie übertragen (Test 2026-12-13)
                    // Nur echte Flammen: Glut hat im Spiel auch FullBurn, aber 0 min Rest (Test 2026-12-14)
                    if (IsBurning(fire)) Send(fire, guid, scene, "brennt bereits");
                    continue;
                }

                string reason = null;
                if (isNew) reason = fire.m_Campfire != null ? "neues Lagerfeuer" : "neue Feuerstelle";
                else if (now.State != before.State) reason = $"{before.State} → {now.State}";
                else if (now.Remaining > before.Remaining + Config.FireFuelThresholdSeconds) reason = $"nachgelegt (+{(now.Remaining - before.Remaining) / 60f:F0} min)";
                if (reason == null)
                {
                    if (resync && IsBurning(fire)) Send(fire, guid, scene, "Abgleich", quiet: true);
                    continue;
                }
                // Zwischenstände beim Anzünden nicht senden, „Aus“ auch nicht (nur neue Lagerfeuer dürfen aus sein)
                if (!IsSendable(now.State) && !(isNew && now.State == FireState.Off)) continue;
                // Heruntergebrannt (nur noch Glut): nicht als brennend melden, das passiert beim anderen von selbst
                if (now.State == FireState.FullBurn && !IsBurning(fire)) continue;

                Send(fire, guid, scene, reason);
            }
        }

        private static void Send(Fire fire, string guid, string scene, string reason, bool quiet = false)
        {
            try
            {
                Campfire campfire = fire.m_Campfire;
                Transform root = campfire != null ? campfire.transform : fire.transform;
                byte[] data = new MessageWriter(MessageId.FireState)
                    .WriteString(scene).WriteString(guid).WriteBool(campfire != null)
                    .WriteVector3(root.position).WriteQuaternion(root.rotation)
                    .WriteInt((int)fire.GetFireState()).WriteFloat(fire.GetRemainingLifeTimeSeconds())
                    .WriteString(fire.Serialize() ?? string.Empty)
                    .WriteString(campfire != null ? campfire.Serialize() ?? string.Empty : string.Empty)
                    .ToArray();
                _records.RememberAndSend(guid, scene, data);
                string text = $"FireSync: Feuer {guid} in {scene}: {reason}, Zustand {fire.GetFireState()}, Rest {fire.GetRemainingLifeTimeSeconds() / 60f:F0} min, an Mitspieler gemeldet";
                if (quiet) Log.Debug(text); else Log.Info(text);
            }
            catch (Exception ex)
            {
                Log.Error($"FireSync: Feuer {guid} konnte nicht gemeldet werden", ex);
            }
        }

        // ---- Empfang und Anwenden ----

        private static void OnReceived(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;
            string scene = reader.ReadString();
            string guid = reader.ReadString();
            bool isCampfire = reader.ReadBool();
            Vector3 position = reader.ReadVector3();
            Quaternion rotation = reader.ReadQuaternion();
            int state = reader.ReadInt();
            float remaining = reader.ReadFloat();
            string fireData = reader.ReadString();
            string campfireData = reader.ReadString();
            byte[] data = new MessageWriter(MessageId.FireState)
                .WriteString(scene).WriteString(guid).WriteBool(isCampfire)
                .WriteVector3(position).WriteQuaternion(rotation).WriteInt(state).WriteFloat(remaining)
                .WriteString(fireData).WriteString(campfireData)
                .ToArray();
            _records.Remember(guid, scene, data, applied: false);
            Log.Debug($"FireSync: {NetworkSession.GetName(sender)}: Feuer{(isCampfire ? " (Lagerfeuer)" : "")} in {scene} jetzt {(FireState)state}, Rest {remaining / 60f:F0} min ({guid})");
        }

        /// <summary>Endzustände, die gesendet werden (nicht die Zwischenstände Starting_* beim Anzünden).</summary>
        private static bool IsSendable(FireState state) => state == FireState.FullBurn || state == FireState.Blownout;

        private static bool IsBurning(Fire fire) => fire.GetFireState() == FireState.FullBurn && fire.GetRemainingLifeTimeSeconds() > 0f;

        private static void TryStep(Fire fire, string guid, string step, Action action)
        {
            try
            {
                action();
                Log.Info($"FireSync: Feuer {guid} Schritt {step}: {Describe(fire)}");
            }
            catch (Exception ex)
            {
                Log.Error($"FireSync: Feuer {guid} Schritt {step} fehlgeschlagen", ex);
            }
        }

        /// <summary>Innere Werte eines Feuers fürs Log.</summary>
        private static string Describe(Fire fire)
        {
            try
            {
                return $"Zustand {fire.GetFireState()}, brennt {fire.IsBurning()}, Glut {fire.IsEmbers()}, Rest {fire.GetRemainingLifeTimeSeconds() / 60f:F1} min, " +
                       $"Elapsed {fire.m_ElapsedOnTODSeconds:F0} s, Max {fire.m_MaxOnTODSeconds:F0} s, FullBurnTriggered {fire.m_FullBurnTriggered}, " +
                       $"FX {(fire.m_FX != null ? (fire.m_FX.gameObject.activeInHierarchy ? "aktiv" : "inaktiv") : "fehlt")}, " +
                       $"Wärme {(fire.m_HeatSource != null ? "vorhanden" : "fehlt")}, Start erfolgt {fire.m_StartHasBeenCalled}, aktiv {fire.gameObject.activeInHierarchy}";
            }
            catch (Exception ex)
            {
                return "Werte nicht lesbar: " + ex.Message;
            }
        }

        /// <summary>
        /// Feuer als brennend setzen, ohne Brennstoff: Brenndauer, Wärmequelle, Zustand, Flammen-Effekt (m_FX.TriggerStage),
        /// Lagerfeuer-Zustand. Der Effekt-Aufruf fehlte bisher; ohne ihn bleibt das Feuer unsichtbar.
        /// </summary>
        private static void ForceBurning(Fire fire, float remaining)
        {
            fire.m_StartedByPlayer = true;
            fire.m_MaxOnTODSeconds = fire.m_ElapsedOnTODSeconds + Math.Max(0f, remaining);
            if (fire.m_ApplyToHeatSource && fire.m_HeatSource != null)
            {
                if (!fire.m_HeatSource.IsTurnedOn()) fire.m_HeatSource.TurnOn();
                HeatSourceManager heat = GameManager.GetHeatSourceManagerComponent();
                if (heat != null && !heat.m_HeatSources.Contains(fire.m_HeatSource)) heat.AddHeatSource(fire.m_HeatSource);
            }
            fire.FireStateSet(FireState.FullBurn);
            if (fire.m_FX != null) fire.m_FX.TriggerStage(FireState.FullBurn, true, true);
            if (fire.m_Campfire != null) fire.m_Campfire.SetState(CampfireState.Lit);
        }

        /// <summary>Feuer als ausgegangen setzen (Gegenstück zu ForceBurning), falls TurnOff nicht reicht.</summary>
        private static void ForceOut(Fire fire)
        {
            if (fire.m_HeatSource != null)
            {
                if (fire.m_HeatSource.IsTurnedOn()) fire.m_HeatSource.TurnOff();
                GameManager.GetHeatSourceManagerComponent()?.RemoveHeatSource(fire.m_HeatSource);
            }
            fire.FireStateSet(FireState.Blownout);
            if (fire.m_FX != null) fire.m_FX.TriggerStage(FireState.Blownout, true, true);
            if (fire.m_Campfire != null) fire.m_Campfire.SetState(CampfireState.BurntOut);
        }

        /// <summary>Feuer anzünden wie das Spiel: kurz einen Brennstoff erzeugen, Fire.TurnOn, Brennstoff wieder entfernen.</summary>
        private static bool LightWithFuel(Fire fire)
        {
            GearItem fuel = GearItem.InstantiateGearItem(Config.FireLightFuelPrefab);
            if (fuel == null || fuel.m_FuelSourceItem == null)
            {
                Log.Warning($"FireSync: Brennstoff '{Config.FireLightFuelPrefab}' zum Anzünden nicht verfügbar");
                if (fuel != null) GearManager.DestroyGearObject(fuel);
                return false;
            }
            try
            {
                fire.TurnOn(fuel.m_FuelSourceItem, false);
            }
            finally
            {
                GearManager.DestroyGearObject(fuel);
            }
            return true;
        }

        private static ApplyResult Apply(MessageReader reader)
        {
            string scene = reader.ReadString();
            string guid = reader.ReadString();
            bool isCampfire = reader.ReadBool();
            Vector3 position = reader.ReadVector3();
            Quaternion rotation = reader.ReadQuaternion();
            var target = (FireState)reader.ReadInt();
            float remaining = reader.ReadFloat();
            string fireData = reader.ReadString();
            string campfireData = reader.ReadString();

            Fire fire = FireManager.FindFireByGuid(guid);
            if (fire == null && isCampfire)
            {
                FireManager manager = GameManager.GetFireManagerComponent();
                fire = manager != null ? manager.InstantiateCampFire() : null;
                if (fire == null)
                {
                    Log.Warning($"FireSync: Lagerfeuer {guid} konnte nicht erzeugt werden");
                    return ApplyResult.Done;
                }
                Transform root = fire.m_Campfire != null ? fire.m_Campfire.transform : fire.transform;
                root.SetPositionAndRotation(position, rotation);
                ObjectGuid.MaybeAttachObjectGuidAddOrReplace(fire.gameObject, guid);
                Log.Info($"FireSync: Lagerfeuer {guid} bei {PlayerSync.Format(position)} erzeugt");
            }
            if (fire == null) return ApplyResult.NotFound;

            if (target == FireState.FullBurn && remaining <= 0f)
            {
                // Ausgebrannt bzw. nur Glut: nicht anzünden, eigenes Feuer unverändert lassen
                // (Test 2026-12-14: Anzünden mit 0 min Rest löschte sonst bei beiden die Glut)
                Log.Info($"FireSync: Feuer {guid} ohne Restbrenndauer gemeldet, nicht übernommen ({Describe(fire)})");
                return ApplyResult.Done;
            }

            if (target == FireState.FullBurn && IsBurning(fire))
            {
                // Brennt schon: nur die Restbrenndauer angleichen, wenn sie zu weit abweicht (z. B. nach Zeitsprung)
                float own = fire.GetRemainingLifeTimeSeconds();
                if (Math.Abs(own - remaining) > Config.FireResyncToleranceSeconds)
                {
                    fire.m_MaxOnTODSeconds = fire.m_ElapsedOnTODSeconds + remaining;
                    Log.Info($"FireSync: Feuer {guid} Restbrenndauer angeglichen: {own / 60f:F0} → {remaining / 60f:F0} min");
                }
                _known[guid] = new Known { State = fire.GetFireState(), Remaining = fire.GetRemainingLifeTimeSeconds() }; // kein Echo
                return ApplyResult.Done;
            }

            FireState before = fire.GetFireState();
            if (isCampfire && fire.m_Campfire != null && campfireData.Length > 0) fire.m_Campfire.Deserialize(campfireData);
            Log.Info($"FireSync: Feuer {guid} übernehmen (Ziel {target}, Rest {remaining / 60f:F0} min), vorher: {Describe(fire)}");

            if (target == FireState.FullBurn)
            {
                // Mehrere Wege nacheinander, bis das Feuer brennt; nach jedem Schritt die inneren Werte ins Log (Diagnose, Test 2026-12-13)
                TryStep(fire, guid, "1 Deserialize (wie beim Laden)", () => { if (fireData.Length > 0) fire.Deserialize(fireData); });
                // Zustand, Wärme und Flammen direkt setzen (Ansatz wie SkyCoop)
                TryStep(fire, guid, "2 Brennen erzwingen (Zustand, Wärme, Flammen)", () => ForceBurning(fire, remaining));
                if (!IsBurning(fire)) TryStep(fire, guid, "3 TurnOn mit Brennstoff", () => LightWithFuel(fire));
                if (fire.GetFireState() == FireState.FullBurn && Math.Abs(fire.GetRemainingLifeTimeSeconds() - remaining) > 60f)
                    TryStep(fire, guid, "Brenndauer setzen", () => fire.m_MaxOnTODSeconds = fire.m_ElapsedOnTODSeconds + remaining);
            }
            else if (target == FireState.Blownout && fire.GetFireState() == FireState.FullBurn)
            {
                TryStep(fire, guid, "TurnOff", () => fire.TurnOff());
                if (fire.GetFireState() == FireState.FullBurn)
                    TryStep(fire, guid, "Ausgehen erzwingen", () => ForceOut(fire));
            }

            FireState after = fire.GetFireState();
            _known[guid] = new Known { State = after, Remaining = fire.GetRemainingLifeTimeSeconds() }; // kein Echo
            Log.Info($"FireSync: Feuer {guid} übernommen (Ziel {target}): {before} → {after}, Rest {fire.GetRemainingLifeTimeSeconds() / 60f:F0} min, brennt: {IsBurning(fire)}");
            return ApplyResult.Done;
        }
    }
}
