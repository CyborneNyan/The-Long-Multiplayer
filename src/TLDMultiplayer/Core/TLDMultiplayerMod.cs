using MelonLoader;
using TLDMultiplayer.Network;
using TLDMultiplayer.Sync;
using TLDMultiplayer.UI;
using UnityEngine;

[assembly: MelonInfo(typeof(TLDMultiplayer.Core.TLDMultiplayerMod), TLDMultiplayer.Core.ModInfo.Name, TLDMultiplayer.Core.ModInfo.Version, TLDMultiplayer.Core.ModInfo.Author)]
[assembly: MelonGame("Hinterland", "TheLongDark")]

namespace TLDMultiplayer.Core
{
    /// <summary>
    /// Einstiegspunkt der Mod. Wird von MelonLoader geladen.
    /// </summary>
    public class TLDMultiplayerMod : MelonMod
    {
        // Wird von MelonLoader einmal beim Laden der Mod aufgerufen
        public override void OnInitializeMelon()
        {
            Log.Init(LoggerInstance);
            Config.Init();
            SaveProbe.ApplyEarly();
            Log.Info($"geladen (Version {Info.Version})");
            Log.Info($"DebugLogging: {(Config.DebugLogging ? "an" : "aus")}");
            Log.Debug("Debug-Ausgaben sind aktiv");
            PlayerSync.Init();
            RemotePlayers.Init();
            TimeSync.Init();
            WeatherSync.Init();
            RestSync.Init();
            ContainerSync.Init();
            ItemSync.Init();
            FireSync.Init();
            DoorSync.Init();
        }

        // Wird von MelonLoader nach jedem Szenenwechsel aufgerufen
        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            SteamProbe.TryRun(sceneName);
        }

        // Jeden Frame
        public override void OnUpdate()
        {
            LobbyWindow.Update();
            NetworkSession.Update(Time.unscaledTime);
            PlayerSync.Update(Time.unscaledTime);
            RemotePlayers.Update();
            TimeSync.Update(Time.unscaledTime);
            WeatherSync.Update(Time.unscaledTime);
            RestSync.Update(Time.unscaledTime);
            ContainerSync.Update(Time.unscaledTime);
            ItemSync.Update(Time.unscaledTime);
            FireSync.Update(Time.unscaledTime);
            DoorSync.Update(Time.unscaledTime);
            UI.MultiplayerMenu.Update(Time.unscaledTime);
            UI.PauseMenuEntry.Update(Time.unscaledTime);
            SaveProbe.Update();
            MultiplayerSaves.Update(Time.unscaledTime);
        }

        // Für IMGUI-Zeichnungen
        public override void OnGUI()
        {
            RemotePlayers.DrawNameTags();
            RestSync.DrawOverlay();
            LobbyWindow.Draw();
        }

        // Beim Beenden des Spiels sauber trennen
        public override void OnApplicationQuit()
        {
            NetworkSession.Shutdown();
        }
    }
}
