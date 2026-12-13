using System;
using System.IO;
using TLDMultiplayer.Core;
using TLDMultiplayer.Network;
using GameManager = Il2Cpp.GameManager;
using PersistentDataPath = Il2Cpp.PersistentDataPath;
using SaveGameDataPC = Il2Cpp.SaveGameDataPC;
using SaveGameSlots = Il2Cpp.SaveGameSlots;
using SaveGameSystem = Il2Cpp.SaveGameSystem;

namespace TLDMultiplayer.Sync
{
    /// <summary>
    /// Roadmap 3.10.2: Multiplayer-Ordner beim Host.
    /// Sobald der Host mit mindestens einem verbundenen Partner im Spiel ist (oder die Debug-Einstellung
    /// MultiplayerSaveDebugTrigger an ist), wird der laufende Spielstand in den Ordner „Multiplayer“ kopiert und das
    /// Spiel speichert ab dann nur noch dorthin. Das Original bleibt auf dem Stand des letzten Speicherns vor dem
    /// Beitritt. Beim ersten Mal wird auch das Profil kopiert (entschieden 2026-12-13).
    /// Zurückgestellt wird erst im Hauptmenü, auch wenn die Sitzung vorher endet (entschieden 2026-12-13).
    /// Normale Spielstände werden nur gelesen.
    /// </summary>
    public static class MultiplayerSaves
    {
        public const string FolderName = "Multiplayer";
        private const string BackupFolderName = "Backups";
        private const string ProfilePrefix = "profile_survival";
        // Wartezeit nach dem Speichern, bevor die Dateizeiten geprüft werden (nur Prüfung)
        private const double CheckDelaySeconds = 3.0;

        /// <summary>true, solange das Spiel in den Multiplayer-Ordner speichert (von der Mod umgestellt).</summary>
        public static bool Active { get; private set; }

        private static string _originalPath;
        private static string _activeSave;
        private static bool _failedThisGame;
        private static bool _waitLogged;
        private static DateTime _originalWriteTime;
        private static DateTime _checkAt = DateTime.MaxValue;

        /// <summary>Ordner „Multiplayer“ neben dem Survival-Ordner (ohne abschließendes Trennzeichen).</summary>
        public static string FolderFor(string survivalPath)
        {
            if (string.IsNullOrEmpty(survivalPath)) return null;
            string trimmed = survivalPath.TrimEnd('/', '\\');
            string parent = Path.GetDirectoryName(trimmed);
            return string.IsNullOrEmpty(parent) ? null : Path.Combine(parent, FolderName);
        }

        /// <summary>true, wenn der Pfad schon auf den Multiplayer-Ordner zeigt.</summary>
        public static bool IsMultiplayerPath(string path) =>
            !string.IsNullOrEmpty(path) && path.TrimEnd('/', '\\').EndsWith(FolderName, StringComparison.OrdinalIgnoreCase);

        /// <summary>Jeden Frame aus OnUpdate.</summary>
        public static void Update(float now)
        {
            try
            {
                bool inMainMenu = GameManager.IsMainMenuActive();
                if (inMainMenu)
                {
                    if (Active) Deactivate();
                    _failedThisGame = false;
                    _waitLogged = false;
                    return;
                }
                if (Active && DateTime.UtcNow >= _checkAt) CheckWrite();
                if (Active || _failedThisGame) return;

                bool wanted = Config.MultiplayerSaveDebugTrigger ||
                              (PeerConnections.IsHost && PeerConnections.GetConnected().Count > 0);
                if (!wanted) return;

                // Erst wenn der Spieler sicher in einer Szene steht (nicht während des Ladens)
                if (PlayerSync.LocalScene == null || now - PlayerSync.LocalSceneChangedAt < Config.SceneSettleSeconds) return;
                if (SaveGameSystem.IsAsyncSaveRunning())
                {
                    if (!_waitLogged) Log.Debug("Multiplayer-Spielstand: warte, bis das Spiel fertig gespeichert hat");
                    _waitLogged = true;
                    return;
                }
                Activate(Config.MultiplayerSaveDebugTrigger ? "Debug-Einstellung" : "Partner verbunden");
            }
            catch (Exception ex)
            {
                _failedThisGame = true;
                Log.Error("Multiplayer-Spielstand: Fehler im Update", ex);
            }
        }

        private static void Activate(string reason)
        {
            string current = PersistentDataPath.m_PathSurvival;
            string save = SaveGameSystem.GetCurrentSaveName();
            if (IsMultiplayerPath(current))
            {
                // z. B. SaveProbeMultiplayerFolder oder später Fortsetzen einer Koop-Welt: schon im richtigen Ordner
                Log.Info($"Multiplayer-Spielstand: '{save}' liegt schon im Ordner {FolderName}, nichts zu kopieren");
                _failedThisGame = true; // nicht jeden Frame erneut prüfen
                return;
            }
            if (string.IsNullOrEmpty(save) || string.IsNullOrEmpty(current))
            {
                Log.Warning($"Multiplayer-Spielstand: kein aktueller Spielstand ('{save}') oder Pfad ('{current}'), keine Kopie");
                _failedThisGame = true;
                return;
            }

            string source = Path.Combine(current, save);
            string targetDir = FolderFor(current);
            if (!File.Exists(source) || targetDir == null)
            {
                Log.Warning($"Multiplayer-Spielstand: Datei '{source}' nicht gefunden, keine Kopie");
                _failedThisGame = true;
                return;
            }

            Directory.CreateDirectory(targetDir);
            string target = Path.Combine(targetDir, save);
            if (File.Exists(target))
            {
                // Vor dem Ersetzen sichern
                string backupDir = Path.Combine(targetDir, BackupFolderName);
                Directory.CreateDirectory(backupDir);
                string backup = Path.Combine(backupDir, $"{save}.{DateTime.Now:yyyyMMdd-HHmmss}");
                File.Copy(target, backup, overwrite: false);
                Log.Info($"Multiplayer-Spielstand: vorhandene Kopie gesichert nach '{backup}'");
            }
            File.Copy(source, target, overwrite: true);
            Log.Info($"Multiplayer-Spielstand: '{save}' kopiert ({new FileInfo(target).Length} Bytes) nach '{targetDir}' ({reason})");

            CopyProfileOnce(current, targetDir);

            // Gleiche Schreibweise wie das Spiel (abschließendes Trennzeichen beibehalten)
            string newPath = targetDir;
            char last = current[current.Length - 1];
            if (last == '/' || last == '\\') newPath += last;

            _originalPath = current;
            _activeSave = save;
            PersistentDataPath.m_PathSurvival = newPath;
            Active = true;
            Log.Info($"Multiplayer-Spielstand: Spiel speichert jetzt nach '{newPath}' (Original '{source}' bleibt unverändert)");
            try
            {
                var slot = SaveGameSlots.GetSaveSlotFromName(save);
                Log.Debug($"Multiplayer-Spielstand: Slot '{save}': m_Filename='{slot?.m_Filename}', GetFullPath='{SaveGameDataPC.GetFullPath(save)}'");
            }
            catch (Exception ex) { Log.Debug($"Multiplayer-Spielstand: Slot nicht lesbar ({ex.Message})"); }
            _originalWriteTime = File.GetLastWriteTimeUtc(source);
        }

        // Profil nur beim ersten Mal kopieren; danach behält der Multiplayer-Ordner sein eigenes Profil
        private static void CopyProfileOnce(string survivalDir, string targetDir)
        {
            if (Directory.GetFiles(targetDir, ProfilePrefix + "*").Length > 0)
            {
                Log.Debug("Multiplayer-Spielstand: Profil im Multiplayer-Ordner vorhanden, nicht kopiert");
                return;
            }
            foreach (string file in Directory.GetFiles(survivalDir, ProfilePrefix + "*"))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, dest, overwrite: false);
                Log.Info($"Multiplayer-Spielstand: Profil '{Path.GetFileName(file)}' kopiert");
            }
        }

        /// <summary>
        /// Aus dem Patch auf SaveGameSystem.OnSaveCompleted: Nach dem nächsten Speichern prüfen, ob wirklich in den
        /// Multiplayer-Ordner geschrieben wurde und das Original unverändert ist. Kann aus einem anderen Thread kommen.
        /// </summary>
        internal static void OnSaveCompleted(string name)
        {
            if (Active && name == _activeSave) _checkAt = DateTime.UtcNow.AddSeconds(CheckDelaySeconds);
        }

        private static void CheckWrite()
        {
            _checkAt = DateTime.MaxValue;
            if (!Active) return;
            string original = Path.Combine(_originalPath, _activeSave);
            string copy = Path.Combine(FolderFor(_originalPath), _activeSave);
            bool originalChanged = File.GetLastWriteTimeUtc(original) != _originalWriteTime;
            DateTime copyTime = File.GetLastWriteTimeUtc(copy);
            if (originalChanged)
                Log.Warning($"Multiplayer-Spielstand: Original '{original}' wurde trotz Umlenkung geändert!");
            else
                Log.Info($"Multiplayer-Spielstand: gespeichert in die Kopie (zuletzt {copyTime.ToLocalTime():HH:mm:ss}), Original unverändert");
        }

        private static void Deactivate()
        {
            try
            {
                PersistentDataPath.m_PathSurvival = _originalPath;
                Log.Info($"Multiplayer-Spielstand: Hauptmenü, Spiel speichert wieder nach '{_originalPath}' ('{_activeSave}' bleibt im Ordner {FolderName})");
                // Liste der Spielstände für die Laden-Auswahl neu einlesen (sonst stammt sie aus dem Multiplayer-Ordner)
                // ReInit leert die Liste nur; neu befüllt wird sie erst durch LoadAllSavedGameFiles
                // (Test 2026-12-13: nur ReInit → Laden-Liste im Hauptmenü leer, nur „Neu“ wählbar)
                int before = SaveGameSlots.GetNumSaveSlotsInUse();
                SaveGameSlots.ReInit();
                SaveGameSlots.LoadAllSavedGameFiles();
                Log.Info($"Multiplayer-Spielstand: Spielstand-Liste neu eingelesen ({before} → {SaveGameSlots.GetNumSaveSlotsInUse()} Spielstände)");
            }
            catch (Exception ex)
            {
                Log.Error("Multiplayer-Spielstand: Zurückstellen fehlgeschlagen", ex);
            }
            finally
            {
                Active = false;
                _originalPath = null;
                _activeSave = null;
            }
        }
    }
}
