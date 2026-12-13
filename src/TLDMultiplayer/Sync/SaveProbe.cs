using System;
using System.IO;
using System.Text;
using System.Text.Json;
using TLDMultiplayer.Core;
using PersistentDataPath = Il2Cpp.PersistentDataPath;
using SaveGameDataPC = Il2Cpp.SaveGameDataPC;
using SaveGameSlots = Il2Cpp.SaveGameSlots;
using SaveGameSystem = Il2Cpp.SaveGameSystem;
using SlotData = Il2Cpp.SlotData;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.10.1 (Erkundung, nur zur Fehlersuche, standardmäßig aus):
    /// 1. SaveProbe: Nach dem ersten Speichern einer Sitzung den Aufbau des Spielstands ins Log schreiben
    ///    (Pfade, Dateigröße, Abschnitte mit Größen). Liest nur, verändert nichts.
    /// 2. SaveProbeMultiplayerFolder: Lenkt den Survival-Ordner beim Start des Spiels auf den eigenen Ordner
    ///    %LOCALAPPDATA%\Hinterland\TheLongDark\Multiplayer um. Das Spiel listet, speichert und lädt dann nur dort;
    ///    normale Spielstände bleiben unberührt.
    /// </summary>
    public static class SaveProbe
    {
        public const string MultiplayerFolderName = "Multiplayer";

        private static bool _dumped;
        private static string _pendingSlot;

        /// <summary>Patch auf PersistentDataPath.Init (Postfix): Pfade loggen, bei Bedarf umlenken.</summary>
        internal static void AfterPathInit()
        {
            try
            {
                if (Config.SaveProbe || Config.SaveProbeMultiplayerFolder)
                    LogPaths("nach Init");
                if (!Config.SaveProbeMultiplayerFolder) return;

                string survival = PersistentDataPath.m_PathSurvival;
                if (string.IsNullOrEmpty(survival)) return;
                if (survival.TrimEnd('/', '\\').EndsWith(MultiplayerFolderName)) return; // schon umgelenkt
                string target = MultiplayerPath(survival);
                if (string.IsNullOrEmpty(target)) { Log.Warning("SaveProbe: Multiplayer-Ordner nicht bestimmbar, keine Umlenkung"); return; }
                Directory.CreateDirectory(target);
                // Gleiche Schreibweise wie das Spiel (abschließendes Trennzeichen beibehalten)
                if (survival.EndsWith("/") || survival.EndsWith("\\")) target += survival[survival.Length - 1];
                PersistentDataPath.m_PathSurvival = target;
                Log.Warning($"SaveProbe: Survival-Spielstände umgelenkt nach '{target}' (nur Test, SaveProbeMultiplayerFolder = true)");
                LogPaths("nach Umlenkung");
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: Pfade konnten nicht gelesen/umgelenkt werden", ex);
            }
        }

        /// <summary>
        /// Aus OnInitializeMelon nach Config.Init: Falls das Spiel seine Pfade schon vor der Mod gesetzt hat, jetzt
        /// umlenken; waren die Spielstände schon eingelesen, die Liste neu einlesen lassen.
        /// </summary>
        public static void ApplyEarly()
        {
            try
            {
                if (!Config.SaveProbe && !Config.SaveProbeMultiplayerFolder) return;
                bool loaded = SaveGameSlots.HasLoadedAllSavedGameFiles;
                Log.Info($"SaveProbe: Start der Mod, Pfad gesetzt: {!string.IsNullOrEmpty(PersistentDataPath.m_PathSurvival)}, Spielstände eingelesen: {loaded}");
                if (string.IsNullOrEmpty(PersistentDataPath.m_PathSurvival)) return; // Init kommt noch, der Patch greift dann
                string before = PersistentDataPath.m_PathSurvival;
                AfterPathInit();
                if (loaded && before != PersistentDataPath.m_PathSurvival)
                {
                    Log.Info("SaveProbe: Spielstände waren schon eingelesen, lese neu ein (SaveGameSlots.ReInit)");
                    SaveGameSlots.ReInit();
                }
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: frühes Umlenken fehlgeschlagen", ex);
            }
        }

        /// <summary>Patch auf SaveGameSlots.HandleOnSlotSaved (Postfix): Auswertung für den nächsten Frame vormerken.</summary>
        internal static void OnSlotSaved(string name, int compressedSize)
        {
            if (!Config.SaveProbe) return;
            Log.Debug($"SaveProbe: gespeichert '{name}' ({compressedSize} Bytes komprimiert)");
            if (!_dumped) _pendingSlot = name;
        }

        /// <summary>Jeden Frame aus OnUpdate.</summary>
        public static void Update()
        {
            if (_pendingSlot == null) return;
            string slot = _pendingSlot;
            _pendingSlot = null;
            _dumped = true;
            Dump(slot);
        }

        /// <summary>Ordner „Multiplayer“ neben dem Survival-Ordner.</summary>
        public static string MultiplayerPath(string survivalPath)
        {
            if (string.IsNullOrEmpty(survivalPath)) return null;
            string trimmed = survivalPath.TrimEnd('/', '\\');
            string parent = Path.GetDirectoryName(trimmed);
            return string.IsNullOrEmpty(parent) ? null : Path.Combine(parent, MultiplayerFolderName);
        }

        private static void LogPaths(string when)
        {
            Log.Info($"SaveProbe ({when}): m_Path='{PersistentDataPath.m_Path}', m_PathSurvival='{PersistentDataPath.m_PathSurvival}', " +
                     $"m_PathNoSync='{PersistentDataPath.m_PathNoSync}', m_PathNoSyncSurvival='{PersistentDataPath.m_PathNoSyncSurvival}', " +
                     $"SURVIVAL_PATH='{PersistentDataPath.SURVIVAL_PATH}'");
        }

        private static void Dump(string slot)
        {
            try
            {
                LogPaths("beim Speichern");
                string path = SaveGameDataPC.GetFullPath(slot);
                long fileSize = File.Exists(path) ? new FileInfo(path).Length : -1;
                Log.Info($"SaveProbe: Spielstand '{slot}', aktuell '{SaveGameSystem.GetCurrentSaveName()}', Datei '{path}' ({fileSize} Bytes)");

                string data;
                if (!SaveGameDataPC.LoadDataFromPath(path, out data, out int compressed) || string.IsNullOrEmpty(data))
                {
                    Log.Warning("SaveProbe: Datei konnte nicht gelesen werden");
                    return;
                }
                Log.Info($"SaveProbe: entpackt {data.Length} Zeichen, Anfang: {Preview(data, 60)}");
                Log.Info($"SaveProbe: Schlüssel laut Spiel: BOOT='{SlotData.BOOT_KEY}', GLOBAL='{SlotData.GLOBAL_KEY}', INFO='{SlotData.INFO_KEY}', SCREENSHOT='{SlotData.SCREENSHOT_KEY}'");

                using JsonDocument doc = JsonDocument.Parse(data);
                DumpElement(doc.RootElement, "", 0);
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: Auswertung fehlgeschlagen", ex);
            }
        }

        // Nur Namen und Größen ausgeben, keine Inhalte. Strings, die selbst JSON enthalten, eine Ebene tiefer zeigen.
        private static void DumpElement(JsonElement element, string prefix, int depth)
        {
            if (element.ValueKind != JsonValueKind.Object) { Log.Info($"SaveProbe: {prefix}<{element.ValueKind}>"); return; }
            var sb = new StringBuilder();
            int count = 0;
            foreach (JsonProperty p in element.EnumerateObject())
            {
                count++;
                string label = prefix + p.Name;
                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    string s = p.Value.GetString() ?? "";
                    if (depth < 2 && s.Length > 2 && (s[0] == '{'))
                    {
                        Log.Info($"SaveProbe: [{label}] JSON-Text, {s.Length} Zeichen");
                        try
                        {
                            using JsonDocument inner = JsonDocument.Parse(s);
                            DumpElement(inner.RootElement, label + ".", depth + 1);
                        }
                        catch (JsonException) { Log.Info($"SaveProbe: [{label}] kein gültiges JSON"); }
                        continue;
                    }
                    sb.Append($"{p.Name}={s.Length}; ");
                }
                else if (p.Value.ValueKind == JsonValueKind.Object || p.Value.ValueKind == JsonValueKind.Array)
                {
                    sb.Append($"{p.Name}={p.Value.ValueKind}({p.Value.GetRawText().Length}); ");
                }
                else
                {
                    sb.Append($"{p.Name}={p.Value.ValueKind}; ");
                }
                if (sb.Length > 900) { Log.Info($"SaveProbe: [{prefix}] {sb}"); sb.Clear(); }
            }
            if (sb.Length > 0) Log.Info($"SaveProbe: [{prefix}] {sb}");
            Log.Info($"SaveProbe: [{prefix}] {count} Einträge");
        }

        private static string Preview(string s, int max)
        {
            string p = s.Length > max ? s.Substring(0, max) : s;
            return p.Replace('\n', ' ').Replace('\r', ' ');
        }
    }
}
