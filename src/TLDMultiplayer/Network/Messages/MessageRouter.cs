using System;
using System.Collections.Generic;
using TLDMultiplayer.Core;

namespace TLDMultiplayer.Network.Messages
{
    /// <summary>
    /// Verteilt empfangene Nachrichten an den Empfänger, der für ihre MessageId angemeldet ist.
    /// Jedes Thema (Verbindung, Position, Zeit, Wetter, …) meldet seine Empfänger einmal an.
    /// </summary>
    public static class MessageRouter
    {
        /// <summary>Empfänger: Absender (SteamID) und Leser für den Inhalt.</summary>
        public delegate void Handler(ulong sender, MessageReader reader);

        private static readonly Dictionary<MessageId, Handler> _handlers = new Dictionary<MessageId, Handler>();

        /// <summary>Empfänger für eine Nachricht anmelden (pro ID genau einer).</summary>
        public static void Register(MessageId id, Handler handler)
        {
            if (_handlers.ContainsKey(id))
                Log.Warning($"MessageRouter: Empfänger für {id} wird ersetzt");
            _handlers[id] = handler;
        }

        /// <summary>Empfangene Bytes lesen und weiterreichen. Fehler werden geloggt, nicht weitergeworfen.</summary>
        public static void Dispatch(ulong sender, byte[] data)
        {
            MessageReader reader;
            try
            {
                reader = new MessageReader(data);
            }
            catch (MessageFormatException ex)
            {
                Log.Warning($"Ungültige Nachricht von {sender}: {ex.Message}");
                return;
            }

            if (!_handlers.TryGetValue(reader.Id, out Handler handler))
            {
                Log.Debug($"Keine Verarbeitung für Nachricht {(byte)reader.Id} von {sender}");
                return;
            }

            try
            {
                handler(sender, reader);
            }
            catch (MessageFormatException ex)
            {
                Log.Warning($"Ungültige Nachricht {reader.Id} von {sender}: {ex.Message}");
            }
            catch (Exception ex)
            {
                Log.Error($"Fehler beim Verarbeiten von {reader.Id} von {sender}", ex);
            }
        }
    }
}
