namespace TLDMultiplayer.Core
{
    /// <summary>Feste Angaben zur Mod (eine Stelle für Name und Version).</summary>
    public static class ModInfo
    {
        public const string Name = "TLDMultiplayer";
        public const string Version = "0.0.1";
        public const string Author = "CyborneNyan";

        /// <summary>
        /// Version des Netzwerk-Protokolls. Erhöhen, wenn sich Nachrichten (IDs oder Inhalt) ändern.
        /// Host und Client müssen dieselbe Mod-Version und dieselbe Protokoll-Version haben.
        /// </summary>
        public const int ProtocolVersion = 12; // 2: Heartbeat (1.5), 3: PlayerState (2.1), 4: PlayerState „nicht im Spiel“ (2.4), 5: TimeState/WeatherState (2.5/2.6), 6: gemeinsames Schlafen (3.1), 7: durchsuchte Container (3.2), 8: Items, Feuer, Türen (3.3–3.5), 9: FireState mit Zielzustand und Restdauer, 10: ItemDropped mit Menge/Zustand statt Spielstand-Daten, 11: ItemPickedUp mit Name und Position, 12: WorldItems (3.6)
    }
}
