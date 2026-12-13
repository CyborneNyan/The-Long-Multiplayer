namespace TLDMultiplayer.Network.Messages
{
    /// <summary>
    /// Alle Netzwerk-Nachrichten der Mod mit eindeutiger ID (erstes Byte jeder Nachricht).
    /// Neue Nachrichten nur hier ergänzen und den Inhalt im Kommentar beschreiben.
    /// Wird der Aufbau einer bestehenden Nachricht geändert, ModInfo.ProtocolVersion erhöhen.
    /// </summary>
    public enum MessageId : byte
    {
        /// <summary>
        /// Verbindungsaufbau, beide Seiten senden es wiederholt, bis die Verbindung steht.
        /// Inhalt: int Protokoll-Version, string Mod-Version.
        /// </summary>
        Hello = 1,

        /// <summary>Host → Client: Versionen passen, Verbindung angenommen. Kein Inhalt.</summary>
        Welcome = 2,

        /// <summary>Sauberes Trennen: „Ich verlasse die Sitzung“. Kein Inhalt.</summary>
        Goodbye = 3,

        /// <summary>Host → Client: Verbindung abgelehnt. Inhalt: string Grund (für Anzeige und Log).</summary>
        Reject = 4,

        /// <summary>Lebenszeichen zwischen verbundenen Spielern (siehe Config.HeartbeatSeconds). Kein Inhalt.</summary>
        Heartbeat = 5,

        /// <summary>
        /// Zustand des eigenen Spielers, schnell gesendet (Config.PlayerSendRate).
        /// Inhalt: uint laufende Nummer, string Szene, Vector3 Position, float Drehung links/rechts (Grad), float Blick hoch/runter (Grad).
        /// Leere Szene = „nicht im Spiel“ (Hauptmenü, Laden), dann alle Config.NotInGameSendSeconds gesendet; übrige Werte 0.
        /// </summary>
        PlayerState = 6,

        /// <summary>Host → Client: Uhrzeit, alle Config.TimeSyncSeconds. Inhalt: int Tag, float Tageszeit (0 … 1, 0,5 = Mittag).</summary>
        TimeState = 7,

        /// <summary>
        /// Host → Client: Wetter, bei Änderung sofort, sonst alle Config.WeatherSyncSeconds.
        /// Inhalt: string Region (Außenregion des Hosts), int Wetterstufe (Il2Cpp.WeatherStage).
        /// </summary>
        WeatherState = 8,

        /// <summary>Beide Richtungen: „Ich möchte schlafen/warten“ (Roadmap 3.1). Inhalt: float Stunden, bool nur warten (nicht schlafen).</summary>
        RestRequest = 9,

        /// <summary>Beide Richtungen: Schlaf-/Wartewunsch zurückgezogen. Kein Inhalt.</summary>
        RestCancel = 10,

        /// <summary>Host → Client: Beide wollen, jetzt gemeinsam starten. Inhalt: float Stunden (die kürzere Dauer).</summary>
        RestStart = 11,

        /// <summary>Beide Richtungen: Ich bin aufgewacht bzw. fertig mit Warten, der andere beendet auch. Kein Inhalt.</summary>
        RestEnd = 12,

        /// <summary>
        /// Beide Richtungen: Container wurde durchsucht (Roadmap 3.2). Inhalt: string Szene, string Container-GUID,
        /// ulong SteamID dessen, der durchsucht hat. Der Host schickt beim Verbinden auch alle gemerkten Einträge der Sitzung.
        /// </summary>
        ContainerSearched = 13,

        // Item-Nachrichten (außer ItemAck) beginnen mit Lobby-ID, Sequenz, Szene und Besuchsnummer.
        /// <summary>Host → Client: Item endgültig entfernen (Netzwerk-ID).</summary>
        ItemPickedUp = 14,
        /// <summary>Beide Richtungen: Item-Daten für Ablegen oder Platzieren.</summary>
        ItemDropped = 15,
        /// <summary>
        /// Beide Richtungen: Zustand einer Feuerstelle (Roadmap 3.4). Inhalt: string Szene, string GUID, bool Lagerfeuer,
        /// Vector3 Position, Quaternion Drehung, int FireState (nur Off/FullBurn/Blownout), float Restbrenndauer (s),
        /// string Feuer-Daten (Fire.Serialize), string Lagerfeuer-Daten (Campfire.Serialize, sonst leer).
        /// </summary>
        FireState = 16,

        /// <summary>Beide Richtungen: Tür/Schrank/Schublade geöffnet oder geschlossen (Roadmap 3.5). Inhalt: string Szene, string Kennung, bool offen.</summary>
        DoorState = 17,

        /// <summary>Beide Richtungen: Schloss-Zustand geändert, z. B. aufgebrochen (Roadmap 3.5). Inhalt: string Szene, string Kennung, int LockState.</summary>
        LockState = 18,

        /// <summary>Host → Client: Teilindex, Teilezahl, Anzahl und Item-Daten (ID, Name, Ort, Drehung, Menge, HP).</summary>
        WorldItems = 19,
        /// <summary>Lobby-ID und letzte lückenlos verarbeitete Sequenznummer.</summary>
        ItemAck = 20,
        /// <summary>Client → Host: neue Szene oder erneuter Abgleich angefordert.</summary>
        ItemScene = 21,
        /// <summary>Client → Host: Item reservieren (ID).</summary>
        ItemRequest = 22,
        /// <summary>Host → Client: Reservierung (ID, erlaubt).</summary>
        ItemDecision = 23,
        /// <summary>Client → Host: Reservierung beenden (ID, genommen).</summary>
        ItemFinish = 24,
        /// <summary>Beide Richtungen: Fenster im Hintergrund (bool).</summary>
        Background = 25,
    }
}
