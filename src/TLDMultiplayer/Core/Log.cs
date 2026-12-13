using System;
using MelonLoader;

namespace TLDMultiplayer.Core
{
    /// <summary>
    /// Zentrale Log-Klasse. Alle Ausgaben der Mod laufen hierüber und tragen das Präfix [TLDMP],
    /// damit sie im MelonLoader-Log (MelonLoader\Latest.log) schnell zu finden sind.
    /// </summary>
    public static class Log
    {
        private const string Prefix = "[TLDMP]";

        // Wird beim Start der Mod gesetzt; vorher fällt die Ausgabe auf den globalen MelonLogger zurück.
        private static MelonLogger.Instance _logger;

        public static void Init(MelonLogger.Instance logger)
        {
            _logger = logger;
        }

        public static void Info(string message)
        {
            if (_logger != null) _logger.Msg($"{Prefix} {message}");
            else MelonLogger.Msg($"{Prefix} {message}");
        }

        /// <summary>Nur sichtbar, wenn in der Konfiguration DebugLogging aktiviert ist.</summary>
        public static void Debug(string message)
        {
            if (!Config.DebugLogging) return;
            Info($"[Debug] {message}");
        }

        public static void Warning(string message)
        {
            if (_logger != null) _logger.Warning($"{Prefix} {message}");
            else MelonLogger.Warning($"{Prefix} {message}");
        }

        public static void Error(string message)
        {
            if (_logger != null) _logger.Error($"{Prefix} {message}");
            else MelonLogger.Error($"{Prefix} {message}");
        }

        public static void Error(string message, Exception exception)
        {
            Error($"{message}: {exception}");
        }
    }
}
