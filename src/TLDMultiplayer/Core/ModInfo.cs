namespace TLDMultiplayer.Core
{
    /// <summary>Feste Angaben zur Mod (eine Stelle für Name und Version).</summary>
    public static class ModInfo
    {
        public const string Name = "TLDMultiplayer";
        public const string Version = "0.0.5";
        public const string Author = "CyborneNyan";

        /// <summary>
        /// Version des Netzwerk-Protokolls. Erhöhen, wenn sich Nachrichten (IDs oder Inhalt) ändern.
        /// Host und Client müssen dieselbe Mod-Version und dieselbe Protokoll-Version haben.
        /// </summary>
        public const int ProtocolVersion = 13; // Geordnete Item-Nachrichten, Reservierung und Fokusstatus
    }
}
