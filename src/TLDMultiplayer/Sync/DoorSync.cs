using System;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using TLDMultiplayer.Network.Messages;
using UnityEngine;
using Lock = Il2Cpp.Lock;
using LockState = Il2Cpp.LockState;
using OpenClose = Il2Cpp.OpenClose;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.5: Türen und Interaktionen (entschieden 2026-12-13: Öffnen/Schließen und Aufbrechen).
    /// Schränke, Schubladen und Türen (OpenClose) gehen beim Mitspieler mit auf und zu;
    /// Schloss-Änderungen (Lock.SetLockState, z. B. aufgebrochen) werden übernommen.
    /// Kennung über WorldIds (GUID oder Pfad in der Szene); je Objekt gilt der letzte Stand, gemerkt für die Sitzung.
    /// Spielklassen siehe docs\Spielklassen.md.
    /// </summary>
    public static class DoorSync
    {
        private static SessionRecords _records;
        private static bool _registered;

        public static void Init()
        {
            if (_registered) return;
            _registered = true;
            _records = new SessionRecords("DoorSync", Apply);
            MessageRouter.Register(MessageId.DoorState, OnReceived);
            MessageRouter.Register(MessageId.LockState, OnReceived);
        }

        public static void Update(float now) => _records?.Update(now);

        /// <summary>Aus dem Patch: eigener Spieler hat etwas geöffnet oder geschlossen.</summary>
        public static void OnLocalOpenClose(OpenClose openClose, bool open)
        {
            if (!ShouldReport() || openClose == null) return;
            try
            {
                string scene = PlayerSync.LocalScene;
                string id = WorldIds.GetId(openClose.gameObject);
                byte[] data = new MessageWriter(MessageId.DoorState).WriteString(scene).WriteString(id).WriteBool(open).ToArray();
                _records.RememberAndSend("door|" + id, scene, data);
                Log.Info($"DoorSync: '{openClose.name}' in {scene} {(open ? "geöffnet" : "geschlossen")} ({id}), an Mitspieler gemeldet");
            }
            catch (Exception ex)
            {
                Log.Error("DoorSync: Öffnen/Schließen konnte nicht gemeldet werden", ex);
            }
        }

        /// <summary>Aus dem Patch: Schloss-Zustand hat sich geändert.</summary>
        public static void OnLocalLockState(Lock lockObject, LockState state)
        {
            if (!ShouldReport() || lockObject == null) return;
            try
            {
                string scene = PlayerSync.LocalScene;
                string id = WorldIds.GetId(lockObject.gameObject);
                byte[] data = new MessageWriter(MessageId.LockState).WriteString(scene).WriteString(id).WriteInt((int)state).ToArray();
                _records.RememberAndSend("lock|" + id, scene, data);
                Log.Info($"DoorSync: Schloss '{lockObject.name}' in {scene} jetzt {state} ({id}), an Mitspieler gemeldet");
            }
            catch (Exception ex)
            {
                Log.Error("DoorSync: Schloss-Zustand konnte nicht gemeldet werden", ex);
            }
        }

        // ---- Empfang und Anwenden ----

        private static void OnReceived(ulong sender, MessageReader reader)
        {
            if (!PeerConnections.IsConnected(sender)) return;
            string scene = reader.ReadString();
            string id = reader.ReadString();
            var writer = new MessageWriter(reader.Id).WriteString(scene).WriteString(id);
            string text;
            string key;
            if (reader.Id == MessageId.DoorState)
            {
                bool open = reader.ReadBool();
                writer.WriteBool(open);
                text = open ? "geöffnet" : "geschlossen";
                key = "door|" + id;
            }
            else
            {
                int state = reader.ReadInt();
                writer.WriteInt(state);
                text = $"Schloss jetzt {(LockState)state}";
                key = "lock|" + id;
            }
            _records.Remember(key, scene, writer.ToArray(), applied: false);
            Log.Info($"DoorSync: {NetworkSession.GetName(sender)}: {text} in {scene} ({id})");
        }

        private static ApplyResult Apply(MessageReader reader)
        {
            string scene = reader.ReadString();
            string id = reader.ReadString();
            GameObject go = WorldIds.FindById(id);

            if (reader.Id == MessageId.DoorState)
            {
                bool open = reader.ReadBool();
                OpenClose openClose = go != null ? go.GetComponent<OpenClose>() : null;
                if (openClose == null) return ApplyResult.NotFound;
                if (openClose.IsOpen() == open) return ApplyResult.Done;
                if (open) openClose.Open(false, false);
                else openClose.Close(false, false);
                Log.Info($"DoorSync: '{openClose.name}' {(open ? "geöffnet" : "geschlossen")} (vom Mitspieler)");
                return ApplyResult.Done;
            }

            var state = (LockState)reader.ReadInt();
            Lock lockObject = go != null ? go.GetComponent<Lock>() : null;
            if (lockObject == null) return ApplyResult.NotFound;
            if (lockObject.m_LockState == state) return ApplyResult.Done;
            lockObject.SetLockState(state);
            Log.Info($"DoorSync: Schloss '{lockObject.name}' jetzt {state} (vom Mitspieler)");
            return ApplyResult.Done;
        }

        private static bool ShouldReport() =>
            !WorldIds.Applying && PeerConnections.GetConnected().Count > 0 && WorldIds.LocalReady(Time.unscaledTime);
    }
}
