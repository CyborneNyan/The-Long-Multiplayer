using MelonLoader;

namespace TLDMultiplayer.Core
{
    /// <summary>
    /// Zentrale Konfiguration der Mod über MelonPreferences.
    /// MelonLoader speichert die Werte automatisch in UserData\MelonPreferences.cfg (Spielordner),
    /// dort können sie von Hand geändert werden. Neue Einstellungen (Sync-Raten, Timeouts, …) hier ergänzen.
    /// </summary>
    public static class Config
    {
        private const string CategoryId = "TLDMultiplayer";

        private static MelonPreferences_Category _category;
        private static MelonPreferences_Entry<bool> _debugLogging;
        private static MelonPreferences_Entry<string> _lobbyWindowKey;
        private static MelonPreferences_Entry<bool> _debugWindow;
        private static MelonPreferences_Entry<bool> _saveProbe;
        private static MelonPreferences_Entry<bool> _saveProbeMultiplayerFolder;
        private static MelonPreferences_Entry<bool> _multiplayerSaveDebugTrigger;
        private static MelonPreferences_Entry<int> _maxPlayers;
        private static MelonPreferences_Entry<int> _p2pChannel;
        private static MelonPreferences_Entry<float> _lobbyPollSeconds;
        private static MelonPreferences_Entry<float> _friendListRefreshSeconds;
        private static MelonPreferences_Entry<float> _menuClickGuardSeconds;
        private static MelonPreferences_Entry<float> _helloResendSeconds;
        private static MelonPreferences_Entry<int> _maxMessagesPerFrame;
        private static MelonPreferences_Entry<int> _maxMessageBytes;
        private static MelonPreferences_Entry<float> _heartbeatSeconds;
        private static MelonPreferences_Entry<float> _connectionTimeoutSeconds;
        private static MelonPreferences_Entry<float> _backgroundTimeoutSeconds;
        private static MelonPreferences_Entry<float> _itemRetrySeconds;
        private static MelonPreferences_Entry<float> _connectTimeoutSeconds;
        private static MelonPreferences_Entry<float> _playerSendRate;
        private static MelonPreferences_Entry<float> _playerDebugLogSeconds;
        private static MelonPreferences_Entry<bool> _showNameTags;
        private static MelonPreferences_Entry<float> _interpolationDelay;
        private static MelonPreferences_Entry<float> _teleportDistance;
        private static MelonPreferences_Entry<float> _notInGameSendSeconds;
        private static MelonPreferences_Entry<float> _remoteHideAfterSeconds;
        private static MelonPreferences_Entry<float> _sceneSettleSeconds;
        private static MelonPreferences_Entry<float> _timeSyncSeconds;
        private static MelonPreferences_Entry<float> _timeSyncToleranceMinutes;
        private static MelonPreferences_Entry<float> _timeSceneSettleSeconds;
        private static MelonPreferences_Entry<float> _weatherSceneSettleSeconds;
        private static MelonPreferences_Entry<float> _weatherSyncSeconds;
        private static MelonPreferences_Entry<float> _weatherTransitionSeconds;
        private static MelonPreferences_Entry<float> _stallSeconds;
        private static MelonPreferences_Entry<float> _restStartTimeoutSeconds;
        private static MelonPreferences_Entry<float> _restRequestTimeoutSeconds;
        private static MelonPreferences_Entry<float> _restCancelMoveDistance;
        private static MelonPreferences_Entry<float> _containerCheckSeconds;
        private static MelonPreferences_Entry<float> _fireSyncSeconds;
        private static MelonPreferences_Entry<float> _itemPlacementWatchSeconds;
        private static MelonPreferences_Entry<float> _itemMatchRadius;
        private static MelonPreferences_Entry<float> _worldItemsDelaySeconds;
        private static MelonPreferences_Entry<int> _worldItemsPerMessage;
        private static MelonPreferences_Entry<string> _fireLightFuelPrefab;
        private static MelonPreferences_Entry<float> _fireFuelThresholdSeconds;
        private static MelonPreferences_Entry<float> _fireResyncSeconds;
        private static MelonPreferences_Entry<float> _fireResyncToleranceSeconds;

        /// <summary>Zusätzliche Debug-Ausgaben im Log (Log.Debug). Standard: aus.</summary>
        public static bool DebugLogging => _debugLogging != null && _debugLogging.Value;

        /// <summary>Taste zum Öffnen/Schließen des Lobby-Fensters (Name aus UnityEngine.KeyCode, z. B. F6).</summary>
        public static string LobbyWindowKey => _lobbyWindowKey?.Value ?? "F6";

        /// <summary>Roadmap 1.10: Lobby-Fenster (F6) nur zur Fehlersuche. Standard: aus, die Taste tut dann nichts.</summary>
        public static bool DebugWindow => _debugWindow != null && _debugWindow.Value;

        /// <summary>Roadmap 3.10.1: Aufbau des Spielstands beim ersten Speichern ins Log schreiben (nur lesen). Standard: aus.</summary>
        public static bool SaveProbe => _saveProbe != null && _saveProbe.Value;

        /// <summary>Roadmap 3.10.1: Survival-Spielstände beim Start in den Ordner „Multiplayer“ umlenken (nur Test). Standard: aus.</summary>
        public static bool SaveProbeMultiplayerFolder => _saveProbeMultiplayerFolder != null && _saveProbeMultiplayerFolder.Value;

        /// <summary>Roadmap 3.10.2: Spielstand auch ohne Partner in den Multiplayer-Ordner kopieren und dorthin speichern (nur Test). Standard: aus.</summary>
        public static bool MultiplayerSaveDebugTrigger => _multiplayerSaveDebugTrigger != null && _multiplayerSaveDebugTrigger.Value;

        /// <summary>Maximale Spielerzahl einer Lobby (inklusive Host).</summary>
        public static int MaxPlayers => _maxPlayers?.Value ?? 2;

        /// <summary>Steam-P2P-Kanal, auf dem die Mod sendet und empfängt.</summary>
        public static int P2PChannel => _p2pChannel?.Value ?? 0;

        /// <summary>Wie oft (Sekunden) Lobby-Ergebnisse und Mitgliederliste abgefragt werden.</summary>
        public static float LobbyPollSeconds => _lobbyPollSeconds?.Value ?? 0.5f;

        /// <summary>Wie oft (Sekunden) die Liste „Freunde, die hosten“ neu aufgebaut wird, solange das Fenster offen ist.</summary>
        public static float FriendListRefreshSeconds => _friendListRefreshSeconds?.Value ?? 3f;

        /// <summary>Sperrzeit (Sekunden) für Klicks nach jedem Umbau des Multiplayer-Menüs (gegen Doppelklicks auf verschobene Einträge).</summary>
        public static float MenuClickGuardSeconds => _menuClickGuardSeconds?.Value ?? 0.4f;

        /// <summary>Abstand (Sekunden), in dem Hello wiederholt wird, bis die Gegenseite antwortet.</summary>
        public static float HelloResendSeconds => _helloResendSeconds?.Value ?? 1f;

        /// <summary>Höchstzahl der P2P-Nachrichten, die pro Frame abgeholt werden.</summary>
        public static int MaxMessagesPerFrame => _maxMessagesPerFrame?.Value ?? 32;

        /// <summary>Höchstgröße einer Nachricht in Bytes (größere werden nicht gesendet bzw. verworfen).</summary>
        public static int MaxMessageBytes => _maxMessageBytes?.Value ?? 16384;

        /// <summary>Abstand (Sekunden), in dem verbundene Spieler sich ein Lebenszeichen (Heartbeat) schicken.</summary>
        public static float HeartbeatSeconds => _heartbeatSeconds?.Value ?? 1f;

        /// <summary>Kommt so lange (Sekunden) nichts von einem verbundenen Spieler, gilt die Verbindung als verloren.</summary>
        public static float ConnectionTimeoutSeconds => _connectionTimeoutSeconds?.Value ?? 10f;
        public static float BackgroundTimeoutSeconds => _backgroundTimeoutSeconds?.Value ?? 180f;
        public static float ItemRetrySeconds => _itemRetrySeconds?.Value ?? 2f;

        /// <summary>Steht die Verbindung nach so vielen Sekunden noch nicht, wird der Aufbau abgebrochen.</summary>
        public static float ConnectTimeoutSeconds => _connectTimeoutSeconds?.Value ?? 20f;

        /// <summary>Wie oft pro Sekunde der eigene Spielerzustand (Position, Blickrichtung) gesendet wird.</summary>
        public static float PlayerSendRate => _playerSendRate?.Value ?? 10f;

        /// <summary>Abstand (Sekunden) der Debug-Logzeilen zu empfangenen Spielerzuständen.</summary>
        public static float PlayerDebugLogSeconds => _playerDebugLogSeconds?.Value ?? 2f;

        /// <summary>Namen und Entfernung über den Mitspielern anzeigen.</summary>
        public static bool ShowNameTags => _showNameTags?.Value ?? true;

        /// <summary>Mitspieler werden um so viele Sekunden verzögert angezeigt, damit zwischen zwei Positionen geglättet werden kann.</summary>
        public static float InterpolationDelay => _interpolationDelay?.Value ?? 0.15f;

        /// <summary>Springt ein Mitspieler weiter als so viele Meter, wird die Figur direkt umgesetzt statt zu gleiten.</summary>
        public static float TeleportDistance => _teleportDistance?.Value ?? 10f;

        /// <summary>Abstand (Sekunden), in dem „nicht im Spiel“ gesendet wird (Hauptmenü, Laden).</summary>
        public static float NotInGameSendSeconds => _notInGameSendSeconds?.Value ?? 1f;

        /// <summary>Kommt so lange (Sekunden) keine Position eines Mitspielers, wird seine Figur ausgeblendet.</summary>
        public static float RemoteHideAfterSeconds => _remoteHideAfterSeconds?.Value ?? 2f;

        /// <summary>Wartezeit (Sekunden) nach dem eigenen Szenenwechsel, bevor Mitspieler-Figuren erzeugt werden.</summary>
        public static float SceneSettleSeconds => _sceneSettleSeconds?.Value ?? 1f;

        /// <summary>Abstand (Sekunden), in dem der Host die Uhrzeit sendet.</summary>
        public static float TimeSyncSeconds => _timeSyncSeconds?.Value ?? 5f;

        /// <summary>Weicht die Uhrzeit des Clients um mehr als so viele Spielminuten ab, wird sie übernommen.</summary>
        public static float TimeSyncToleranceMinutes => _timeSyncToleranceMinutes?.Value ?? 2f;

        /// <summary>So lange nach einem eigenen Szenenwechsel wird keine Uhrzeit gesendet bzw. übernommen (Spiel liefert kurz einen alten Wert).</summary>
        public static float TimeSceneSettleSeconds => _timeSceneSettleSeconds?.Value ?? 3f;

        /// <summary>So lange nach einem eigenen Szenenwechsel sendet der Host kein Wetter (Spiel liefert kurz eine alte Wetterstufe).</summary>
        public static float WeatherSceneSettleSeconds => _weatherSceneSettleSeconds?.Value ?? 3f;

        /// <summary>Abstand (Sekunden), in dem der Host das Wetter sendet (bei Änderung sofort).</summary>
        public static float WeatherSyncSeconds => _weatherSyncSeconds?.Value ?? 5f;

        /// <summary>Übergangszeit (Sekunden), wenn der Client das Wetter des Hosts übernimmt.</summary>
        public static float WeatherTransitionSeconds => _weatherTransitionSeconds?.Value ?? 10f;

        /// <summary>Stand das eigene Spiel länger als so viele Sekunden still (kein Frame), werden die Zeitlimits neu gestartet.</summary>
        public static float StallSeconds => _stallSeconds?.Value ?? 2f;

        /// <summary>Hat das gemeinsame Schlafen/Warten nach so vielen Sekunden nicht begonnen, gilt der Start als gescheitert.</summary>
        public static float RestStartTimeoutSeconds => _restStartTimeoutSeconds?.Value ?? 5f;

        /// <summary>Wartet man so viele Sekunden vergeblich auf den Mitspieler, wird der eigene Schlaf-/Warte-Wunsch zurückgezogen.</summary>
        public static float RestRequestTimeoutSeconds => _restRequestTimeoutSeconds?.Value ?? 120f;

        /// <summary>Bewegt man sich beim Warten auf den Mitspieler weiter als so viele Meter, wird der Wunsch zurückgezogen.</summary>
        public static float RestCancelMoveDistance => _restCancelMoveDistance?.Value ?? 1f;

        /// <summary>Abstand, in dem noch nicht angewendete durchsuchte Container der eigenen Szene gesucht werden.</summary>
        public static float ContainerCheckSeconds => _containerCheckSeconds?.Value ?? 1f;

        /// <summary>Suchradius (m) beim ersten Zuordnen eines Weltgegenstands.</summary>
        public static float ItemMatchRadius => _itemMatchRadius?.Value ?? 0.5f;

        /// <summary>So lange müssen Host und Client in derselben Szene sein, bevor der Host seine Gegenstandsliste schickt (3.6).</summary>
        public static float WorldItemsDelaySeconds => _worldItemsDelaySeconds?.Value ?? 3f;

        /// <summary>Höchstens so viele Gegenstände je WorldItems-Nachricht (Rest in weiteren Teilen).</summary>
        public static int WorldItemsPerMessage => _worldItemsPerMessage?.Value ?? 150;

        /// <summary>So lange nach dem Ablegen wird geprüft, ob der Gegenstand noch platziert (verschoben) wird.</summary>
        public static float ItemPlacementWatchSeconds => _itemPlacementWatchSeconds?.Value ?? 15f;

        /// <summary>Brennstoff, mit dem die Mod ein Feuer des Mitspielers bei sich anzündet (wird sofort wieder entfernt).</summary>
        public static string FireLightFuelPrefab => _fireLightFuelPrefab?.Value ?? "GEAR_Softwood";

        /// <summary>Abstand, in dem die Feuerstellen der eigenen Szene auf Änderungen geprüft werden.</summary>
        public static float FireSyncSeconds => _fireSyncSeconds?.Value ?? 1f;

        /// <summary>Steigt die Restbrenndauer um mehr als so viele (Spiel-)Sekunden, wurde nachgelegt und der Stand wird gesendet.</summary>
        public static float FireFuelThresholdSeconds => _fireFuelThresholdSeconds?.Value ?? 300f;

        /// <summary>Abstand (Echtzeit-s), in dem der Host die Restbrenndauer seiner brennenden Feuer zum Abgleich sendet.</summary>
        public static float FireResyncSeconds => _fireResyncSeconds?.Value ?? 30f;

        /// <summary>Weicht die eigene Restbrenndauer um mehr als so viele Spiel-Sekunden vom Host ab, wird sie angeglichen.</summary>
        public static float FireResyncToleranceSeconds => _fireResyncToleranceSeconds?.Value ?? 120f;

        /// <summary>Einmal beim Start der Mod aufrufen, bevor Einstellungen gelesen werden.</summary>
        public static void Init()
        {
            _category = MelonPreferences.CreateCategory(CategoryId, "TLD Multiplayer");

            _debugLogging = _category.CreateEntry("DebugLogging", false, "Debug-Logging",
                "Zusätzliche Debug-Ausgaben im MelonLoader-Log (true = an, false = aus)");
            _lobbyWindowKey = _category.CreateEntry("LobbyWindowKey", "F6", "Taste Lobby-Fenster",
                "Taste zum Öffnen/Schließen des Lobby-Fensters (Unity-KeyCode-Name, z. B. F6)");
            _debugWindow = _category.CreateEntry("DebugWindow", false, "Lobby-Fenster (Fehlersuche)",
                "Lobby-Fenster per Taste (LobbyWindowKey) öffnen, nur zur Fehlersuche (true = an, false = aus). Normal: Multiplayer im Haupt- und Pausenmenü");
            _saveProbe = _category.CreateEntry("SaveProbe", false, "Spielstand-Erkundung",
                "Test 3.10.1: Aufbau des Spielstands beim ersten Speichern ins Log schreiben, nur lesen (true = an)");
            _saveProbeMultiplayerFolder = _category.CreateEntry("SaveProbeMultiplayerFolder", false, "Test: Multiplayer-Ordner",
                "Test 3.10.1: Survival-Spielstände ab Spielstart nur im Ordner Multiplayer lesen und speichern, normale bleiben unberührt (true = an)");
            _multiplayerSaveDebugTrigger = _category.CreateEntry("MultiplayerSaveDebugTrigger", false, "Test: Multiplayer-Spielstand",
                "Test 3.10.2: Spielstand auch ohne Partner beim Betreten des Spiels in den Ordner Multiplayer kopieren und dorthin speichern (true = an)");
            _maxPlayers = _category.CreateEntry("MaxPlayers", 2, "Maximale Spieler",
                "Maximale Spielerzahl einer Lobby inklusive Host");
            _p2pChannel = _category.CreateEntry("P2PChannel", 0, "P2P-Kanal",
                "Steam-P2P-Kanal der Mod (bei allen Spielern gleich lassen)");
            _lobbyPollSeconds = _category.CreateEntry("LobbyPollSeconds", 0.5f, "Lobby-Abfrage (s)",
                "Abstand in Sekunden, in dem Lobby-Ergebnisse und Mitglieder abgefragt werden");
            _friendListRefreshSeconds = _category.CreateEntry("FriendListRefreshSeconds", 3f, "Freundesliste (s)",
                "Abstand in Sekunden, in dem die Liste der hostenden Freunde aktualisiert wird");
            _menuClickGuardSeconds = _category.CreateEntry("MenuClickGuardSeconds", 0.4f, "Menü-Klicksperre (s)",
                "Sekunden nach einem Umbau des Multiplayer-Menüs, in denen Klicks ignoriert werden");
            _helloResendSeconds = _category.CreateEntry("HelloResendSeconds", 1f, "Hello-Wiederholung (s)",
                "Abstand in Sekunden, in dem der Verbindungsaufbau wiederholt wird");
            _maxMessagesPerFrame = _category.CreateEntry("MaxMessagesPerFrame", 32, "Nachrichten pro Frame",
                "Höchstzahl der P2P-Nachrichten, die pro Frame verarbeitet werden");
            _maxMessageBytes = _category.CreateEntry("MaxMessageBytes", 16384, "Max. Nachrichtengröße",
                "Höchstgröße einer Netzwerk-Nachricht in Bytes");
            _heartbeatSeconds = _category.CreateEntry("HeartbeatSeconds", 1f, "Lebenszeichen (s)",
                "Abstand in Sekunden, in dem verbundene Spieler ein Lebenszeichen senden");
            _connectionTimeoutSeconds = _category.CreateEntry("ConnectionTimeoutSeconds", 10f, "Verbindung verloren nach (s)",
                "Sekunden ohne Nachricht, nach denen eine Verbindung als verloren gilt");
            _backgroundTimeoutSeconds = _category.CreateEntry("BackgroundTimeoutSeconds", 180f, "Zeitlimit im Hintergrund (s)",
                "Verlängertes Zeitlimit, wenn der Mitspieler einen Fokusverlust gemeldet hat");
            _itemRetrySeconds = _category.CreateEntry("ItemRetrySeconds", 2f, "Item-Nachrichten wiederholen (s)",
                "Abstand bis zur Wiederholung von nicht bestätigten Item-Nachrichten");
            _connectTimeoutSeconds = _category.CreateEntry("ConnectTimeoutSeconds", 20f, "Verbindungsaufbau max. (s)",
                "Sekunden, nach denen ein nicht abgeschlossener Verbindungsaufbau abgebrochen wird");
            _playerSendRate = _category.CreateEntry("PlayerSendRate", 10f, "Spielerzustand pro Sekunde",
                "Wie oft pro Sekunde Position und Blickrichtung gesendet werden");
            _playerDebugLogSeconds = _category.CreateEntry("PlayerDebugLogSeconds", 2f, "Debug-Log Spielerzustand (s)",
                "Abstand in Sekunden der Debug-Logzeilen zu empfangenen Spielerzuständen");
            _showNameTags = _category.CreateEntry("ShowNameTags", true, "Namen anzeigen",
                "Namen und Entfernung über den Mitspielern anzeigen");
            _interpolationDelay = _category.CreateEntry("InterpolationDelay", 0.15f, "Glättung Verzögerung (s)",
                "Verzögerung in Sekunden, mit der Mitspieler geglättet angezeigt werden");
            _teleportDistance = _category.CreateEntry("TeleportDistance", 10f, "Teleport ab (m)",
                "Ab dieser Sprungweite in Metern wird die Figur direkt umgesetzt");
            _notInGameSendSeconds = _category.CreateEntry("NotInGameSendSeconds", 1f, "„Nicht im Spiel“ senden (s)",
                "Abstand in Sekunden, in dem im Hauptmenü oder beim Laden „nicht im Spiel“ gesendet wird");
            _remoteHideAfterSeconds = _category.CreateEntry("RemoteHideAfterSeconds", 2f, "Figur ausblenden nach (s)",
                "Sekunden ohne Position, nach denen die Figur eines Mitspielers ausgeblendet wird");
            _sceneSettleSeconds = _category.CreateEntry("SceneSettleSeconds", 1f, "Wartezeit nach Szenenwechsel (s)",
                "Sekunden nach dem eigenen Szenenwechsel, bevor Mitspieler-Figuren erzeugt werden");
            _timeSyncSeconds = _category.CreateEntry("TimeSyncSeconds", 5f, "Uhrzeit senden (s)",
                "Abstand in Sekunden, in dem der Host die Uhrzeit sendet");
            _timeSyncToleranceMinutes = _category.CreateEntry("TimeSyncToleranceMinutes", 2f, "Uhrzeit-Toleranz (Spielminuten)",
                "Ab dieser Abweichung in Spielminuten übernimmt der Client die Uhrzeit des Hosts");
            _timeSceneSettleSeconds = _category.CreateEntry("TimeSceneSettleSeconds", 3f, "Uhrzeit nach Szenenwechsel ab (s)",
                "Sekunden nach einem eigenen Szenenwechsel, in denen keine Uhrzeit gesendet bzw. übernommen wird");
            _weatherSceneSettleSeconds = _category.CreateEntry("WeatherSceneSettleSeconds", 3f, "Wetter nach Szenenwechsel ab (s)",
                "Sekunden nach einem Szenenwechsel des Hosts, in denen er kein Wetter sendet");
            _weatherSyncSeconds = _category.CreateEntry("WeatherSyncSeconds", 5f, "Wetter senden (s)",
                "Abstand in Sekunden, in dem der Host das Wetter sendet (bei Änderung sofort)");
            _weatherTransitionSeconds = _category.CreateEntry("WeatherTransitionSeconds", 10f, "Wetter-Übergang (s)",
                "Übergangszeit in Sekunden, wenn der Client das Wetter des Hosts übernimmt");
            _stallSeconds = _category.CreateEntry("StallSeconds", 2f, "Eigene Pause ab (s)",
                "Stand das eigene Spiel länger still, werden die Verbindungs-Zeitlimits danach neu gestartet");
            _restStartTimeoutSeconds = _category.CreateEntry("RestStartTimeoutSeconds", 5f, "Schlaf-Start max. (s)",
                "Sekunden, nach denen ein nicht begonnenes gemeinsames Schlafen/Warten als gescheitert gilt");
            _restRequestTimeoutSeconds = _category.CreateEntry("RestRequestTimeoutSeconds", 120f, "Warten auf Mitspieler max. (s)",
                "Sekunden, nach denen der eigene Schlaf-/Warte-Wunsch zurückgezogen wird, wenn der Mitspieler nicht mitmacht");
            _restCancelMoveDistance = _category.CreateEntry("RestCancelMoveDistance", 1f, "Abbruch ab Bewegung (m)",
                "Bewegt man sich beim Warten auf den Mitspieler weiter als so viele Meter, wird der Wunsch zurückgezogen");
            _containerCheckSeconds = _category.CreateEntry("ContainerCheckSeconds", 1f, "Container-Prüfung (s)",
                "Abstand, in dem vom Mitspieler durchsuchte Container in der eigenen Szene gesucht und geleert werden");
            _itemMatchRadius = _category.CreateEntry("ItemMatchRadius", 0.5f, "Item-Suchradius (m)",
                "Suchradius für gleichnamige Gegenstände beim ersten Abgleich");
            _worldItemsDelaySeconds = _category.CreateEntry("WorldItemsDelaySeconds", 3f, "Host-Welt nach (s)",
                "So lange müssen Host und Client in derselben Szene sein, bevor der Host seine Gegenstandsliste schickt");
            _worldItemsPerMessage = _category.CreateEntry("WorldItemsPerMessage", 150, "Gegenstände je Nachricht",
                "Höchstens so viele Gegenstände je Nachricht der Host-Welt, der Rest folgt in weiteren Teilen");
            _itemPlacementWatchSeconds = _category.CreateEntry("ItemPlacementWatchSeconds", 15f, "Platzieren beobachten (s)",
                "So lange nach dem Ablegen wird die Position des Gegenstands beobachtet und bei Änderung erneut gesendet");
            _fireLightFuelPrefab = _category.CreateEntry("FireLightFuelPrefab", "GEAR_Softwood", "Brennstoff zum Anzünden",
                "Gegenstand, mit dem ein Feuer des Mitspielers bei dir angezündet wird (nur kurz erzeugt)");
            _fireSyncSeconds = _category.CreateEntry("FireSyncSeconds", 1f, "Feuer-Prüfung (s)",
                "Abstand, in dem die Feuerstellen der eigenen Szene auf Änderungen geprüft werden");
            _fireFuelThresholdSeconds = _category.CreateEntry("FireFuelThresholdSeconds", 300f, "Nachlegen ab (Spiel-s)",
                "Steigt die Restbrenndauer um mehr als so viele Spiel-Sekunden, gilt das als Nachlegen und wird gesendet");
            _fireResyncSeconds = _category.CreateEntry("FireResyncSeconds", 30f, "Feuer-Abgleich (s)",
                "Abstand in Sekunden, in dem der Host die Restbrenndauer seiner brennenden Feuer zum Abgleich sendet");
            _fireResyncToleranceSeconds = _category.CreateEntry("FireResyncToleranceSeconds", 120f, "Feuer-Abweichung ab (Spiel-s)",
                "Ab dieser Abweichung der Restbrenndauer in Spiel-Sekunden wird das eigene Feuer an den Host angeglichen");

            // Datei sofort schreiben, damit die Einträge in MelonPreferences.cfg sichtbar sind
            _category.SaveToFile(false);
        }
    }
}
