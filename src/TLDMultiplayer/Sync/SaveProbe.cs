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
        private static bool _sectionsDone;
        private static DateTime _pendingAt;
        // Nur Erkundung: Wartezeit nach dem Speichern, bevor die Datei gelesen wird
        private const double DumpDelaySeconds = 2.0;
        // Nur Erkundung: wie tief verschachtelte Abschnitte aufgelistet werden
        private const int MaxDepth = 3;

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

        /// <summary>
        /// Patches auf den Speicherablauf (Postfix): Auswertung vormerken. Mehrere Haken, weil
        /// SaveGameSlots.HandleOnSlotSaved im Test vom 2026-12-13 nicht ausgelöst wurde.
        /// Kann aus einem anderen Thread kommen, darum hier keine Unity-Aufrufe.
        /// </summary>
        internal static void OnSlotSaved(string source, string name, int compressedSize)
        {
            if (!Config.SaveProbe) return;
            Log.Debug($"SaveProbe: {source} '{name}'" + (compressedSize >= 0 ? $" ({compressedSize} Bytes komprimiert)" : ""));
            if (_dumped || string.IsNullOrEmpty(name)) return;
            // Profil wird mitten im Spiel ebenfalls gespeichert und darf den Spielstand nicht verdrängen
            if (name.StartsWith("profile", StringComparison.OrdinalIgnoreCase)) return;
            _pendingSlot = name;
            // Etwas warten, damit die Datei sicher fertig geschrieben ist
            _pendingAt = DateTime.UtcNow.AddSeconds(DumpDelaySeconds);
        }

        /// <summary>
        /// Patch auf SaveGameSlots.SaveDataToSlot (Prefix): Das Spiel übergibt hier jeden Abschnitt
        /// (boot, global, Gebiete …) noch unverpackt. Nur beim ersten Speichern Namen, Typ und Größe loggen.
        /// </summary>
        internal static void OnSaveDataToSlot(string key, Il2CppSystem.Object data)
        {
            if (!Config.SaveProbe || _sectionsDone || _dumped) return;
            try
            {
                string type = data == null ? "null" : data.GetIl2CppType().FullName;
                Log.Info($"SaveProbe: Abschnitt '{key}' wird gespeichert: Typ {type}");
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: Abschnitt konnte nicht gelesen werden", ex);
            }
        }

        /// <summary>Jeden Frame aus OnUpdate.</summary>
        public static void Update()
        {
            if (_pendingSlot == null || DateTime.UtcNow < _pendingAt) return;
            string slot = _pendingSlot;
            _pendingSlot = null;
            // Nur den gerade gespielten Spielstand auswerten, nicht Profil oder Einstellungen
            string current = SaveGameSystem.GetCurrentSaveName();
            if (slot != current)
            {
                Log.Debug($"SaveProbe: '{slot}' ist nicht der aktuelle Spielstand ('{current}'), übersprungen");
                return;
            }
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
                DumpGlobal(doc.RootElement);
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: Auswertung fehlgeschlagen", ex);
            }
        }

        // Abschnitt „global“ aus m_Dict entpacken: Base64 → LZF → JSON (Erkenntnis aus dem Test vom 2026-12-13)
        private static void DumpGlobal(JsonElement root)
        {
            _sectionsDone = true;
            try
            {
                if (!root.TryGetProperty("m_Dict", out JsonElement dict) || !dict.TryGetProperty(SlotData.GLOBAL_KEY, out JsonElement packed))
                {
                    Log.Warning("SaveProbe: m_Dict.global nicht gefunden");
                    return;
                }
                byte[] compressed = Convert.FromBase64String(packed.GetString() ?? "");
                byte[] raw = LzfDecompress(compressed);
                string global = Encoding.UTF8.GetString(raw);
                Log.Info($"SaveProbe: Abschnitt 'global' entpackt: {compressed.Length} → {raw.Length} Bytes, beginnt mit '{(global.Length > 0 ? global[0] : ' ')}'");
                using JsonDocument doc = JsonDocument.Parse(global);
                DumpElement(doc.RootElement, "global.", 1);
            }
            catch (Exception ex)
            {
                Log.Error("SaveProbe: Auswertung von 'global' fehlgeschlagen", ex);
            }
        }

        /// <summary>LZF-Entpacker (Format wie liblzf / CLZF2), eigene Umsetzung.</summary>
        internal static byte[] LzfDecompress(byte[] input)
        {
            var output = new System.Collections.Generic.List<byte>(input.Length * 4);
            int ip = 0;
            while (ip < input.Length)
            {
                int ctrl = input[ip++];
                if (ctrl < 32)
                {
                    // Wörtlich: ctrl + 1 Bytes übernehmen
                    int len = ctrl + 1;
                    if (ip + len > input.Length) throw new InvalidDataException("LZF: wörtlicher Block zu lang");
                    for (int i = 0; i < len; i++) output.Add(input[ip++]);
                }
                else
                {
                    // Rückverweis: Länge und Abstand in ctrl und Folgebytes
                    int len = ctrl >> 5;
                    int back = (ctrl & 0x1F) << 8;
                    if (len == 7) len += input[ip++];
                    back += input[ip++];
                    int from = output.Count - back - 1;
                    if (from < 0) throw new InvalidDataException("LZF: Rückverweis außerhalb");
                    len += 2;
                    for (int i = 0; i < len; i++) output.Add(output[from + i]);
                }
            }
            return output.ToArray();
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
                    if (depth < MaxDepth && s.Length > 2 && (s[0] == '{'))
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
                    // In tieferen Ebenen die ersten 8 Zeichen als Formatkennung (z. B. Base64)
                    sb.Append(depth >= 1 && s.Length >= 8 ? $"{p.Name}={s.Length} '{s.Substring(0, 8)}'; " : $"{p.Name}={s.Length}; ");
                }
                else if (p.Value.ValueKind == JsonValueKind.Object && depth < MaxDepth)
                {
                    Log.Info($"SaveProbe: [{label}] Objekt, {p.Value.GetRawText().Length} Zeichen");
                    DumpElement(p.Value, label + ".", depth + 1);
                    continue;
                }
                else if (p.Value.ValueKind == JsonValueKind.Array)
                {
                    sb.Append($"{p.Name}=Array({p.Value.GetArrayLength()} {DescribeArray(p.Value)}, {p.Value.GetRawText().Length} Zeichen); ");
                }
                else if (p.Value.ValueKind == JsonValueKind.Object)
                {
                    sb.Append($"{p.Name}=Object({p.Value.GetRawText().Length}); ");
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

        // Art der Listeneinträge. Bei Zahlenlisten (vermutlich Bytes) nur die ersten 4 Werte als Formatkennung.
        private static string DescribeArray(JsonElement array)
        {
            if (array.GetArrayLength() == 0) return "leer";
            JsonElement first = array[0];
            if (first.ValueKind != JsonValueKind.Number) return first.ValueKind.ToString();
            var head = new StringBuilder("Zahlen, Anfang");
            int n = 0;
            foreach (JsonElement e in array.EnumerateArray())
            {
                if (n++ >= 4) break;
                head.Append(e.TryGetInt32(out int v) ? $" {v:X2}" : " ?");
            }
            return head.ToString();
        }

        private static string Preview(string s, int max)
        {
            string p = s.Length > max ? s.Substring(0, max) : s;
            return p.Replace('\n', ' ').Replace('\r', ' ');
        }
    }
}
