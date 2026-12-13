# Steam-Anbindung in TLD 2.61 (Roadmap 1.1)

Stand: 2026-12-13, TLD 2.61 (Build 191146 S), Unity 6000.0.60f1, MelonLoader 0.7.3.
Untersucht wurden die von MelonLoader erzeugten Il2Cpp-Assemblies (nur Metadaten gelesen) und die native `steam_api64.dll` des Spiels.

## 1. Wie das Spiel Steam nutzt

- **Klasse:** `Il2CppTLD.Platform.SteamPlatformProvider` (Assembly `Il2CppTLD.Platform.dll`), verwaltet von `Il2CppTLD.Platform.PlatformManager`.
  - `Initialize()` startet Steam (über Steamworks.NET `SteamAPI.Init`), `Update()` verarbeitet jeden Frame die Callbacks, `Shutdown()` beendet Steam.
  - Hat u. a. `IsInitialized`, `IsSteamRunning`, `GetLocalUserId`, `GetUsernameAsync`, `STEAM_APP_ID`.
- **Steamworks.NET im Spiel:** `Il2Cppcom.rlabrecque.steamworks.net.dll`, Namespace `Il2CppSteamworks`.
- **Native DLL:** `tld_Data\Plugins\x86_64\steam_api64.dll` (Dateiversion 7.40.51.27). Interface-Versionen: `SteamUser021`, `SteamFriends017`, `SteamUtils010`, `SteamMatchmaking009`, `SteamNetworkingMessages002`.

## 2. Wichtigster Befund: Steamworks.NET im Spiel ist gekürzt

IL2CPP hat beim Bauen des Spiels alles entfernt, was TLD selbst nicht benutzt (Code-Stripping). Übrig sind nur 54 Typen:

| Klasse | Was noch da ist |
|---|---|
| `SteamAPI` | Init, Shutdown, RunCallbacks, IsSteamRunning, … |
| `SteamUser` | nur `BLoggedOn` (kein `GetSteamID`!) |
| `SteamFriends` | GetPersonaName, Overlay-Aufrufe, SetRichPresence |
| `SteamUtils`, `SteamApps`, `SteamUserStats`, `SteamInput`, `SteamRemoteStorage` | Teile, die TLD für DLCs, Erfolge, Controller, Cloud braucht |
| `SteamMatchmaking` (Lobbys) | **fehlt komplett** |
| `SteamNetworking` / `SteamNetworkingMessages` / `SteamNetworkingSockets` (P2P) | **fehlen komplett** |
| Callback-Structs für Lobby/P2P (`LobbyCreated_t`, `LobbyEnter_t`, `GameLobbyJoinRequested_t`, `SteamNetworkingMessagesSessionRequest_t`, …) | **fehlen** |

**Folge:** Die Mod kann Lobbys und P2P **nicht** über das Steamworks.NET des Spiels nutzen.

## 3. Die native steam_api64.dll hat alles

Die Flat-API-Funktionen sind in der DLL des Spiels vorhanden, u. a.:
- Lobby: `SteamAPI_SteamMatchmaking_v009`, `SteamAPI_ISteamMatchmaking_CreateLobby`, `..._JoinLobby`
- P2P: `SteamAPI_SteamNetworkingMessages_SteamAPI_v002`, `SteamAPI_ISteamNetworkingMessages_SendMessageToUser`, `..._ReceiveMessagesOnChannel`, `..._AcceptSessionWithUser`
- Relay: `SteamAPI_ISteamNetworkingUtils_InitRelayNetworkAccess`
- Ergebnisse abfragen: `SteamAPI_ISteamUtils_IsAPICallCompleted`, `SteamAPI_ISteamUtils_GetAPICallResult`
- Identität: `SteamAPI_SteamUser_v021`, `SteamAPI_ISteamUser_GetSteamID`
- Overlay-Einladung: `SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialog`

Da das Spiel Steam bereits initialisiert, kann die Mod diese Funktionen per **P/Invoke** direkt aufrufen (eigene kleine Wrapper-Klasse, keine neue Abhängigkeit). Die Debug-Prüfung `Network\SteamProbe.cs` testet genau das (Ergebnis siehe Abschnitt 6).

## 4. Problem: Callbacks

Das Spiel verteilt Steam-Callbacks selbst (Steamworks.NET im „Manual Dispatch“-Modus über `CallbackDispatcher.RunFrame`, aufgerufen aus `SteamPlatformProvider.Update`). Dabei holt es **alle** Callbacks aus Steam ab und verwirft die, für die es keinen eigenen Empfänger hat. Lobby- und P2P-Callbacks würden also beim Spiel „verschluckt“, bevor die Mod sie sieht.

**Lösung ohne Callbacks (Polling)** – für 1.2 ausreichend:

| Bedarf | Ohne Callback lösbar über |
|---|---|
| Lobby erstellt / beigetreten | `SteamAPICall_t` aus CreateLobby/JoinLobby mit `IsAPICallCompleted` + `GetAPICallResult` abfragen |
| Mitglieder in der Lobby | regelmäßig `GetNumLobbyMembers` / `GetLobbyMemberByIndex` abfragen |
| Lobby eines Freundes finden (Beitreten) | `ISteamFriends::GetFriendGamePlayed` liefert die Lobby-ID eines Freundes, der in einer Lobby ist |
| P2P-Sitzungsanfrage annehmen | Beide Seiten schicken sich zuerst selbst eine Nachricht. Wer selbst an jemanden gesendet hat, nimmt dessen Sitzung automatisch an. Kein `SessionRequest`-Callback nötig. |
| Nachrichten empfangen | jeden Frame `ReceiveMessagesOnChannel` abfragen |

**Später, falls nötig** (z. B. Beitritt über „Spiel beitreten“ in der Steam-Freundesliste oder Overlay-Einladungen → `GameLobbyJoinRequested_t`): per Harmony-Patch in den `CallbackDispatcher` des Spiels einklinken, damit auch die Mod ihre Callbacks bekommt.

## 5. Optionen für 1.2 (zur Entscheidung)

| Option | Beschreibung | Bewertung |
|---|---|---|
| **A (Empfehlung)** | Eigene schlanke P/Invoke-Schicht gegen die `steam_api64.dll` des Spiels (`Network\Steam\…`), Lobby + `SteamNetworkingMessages`, Ergebnisse per Polling | Keine neue Abhängigkeit, passt exakt zur DLL-Version des Spiels, kein Konflikt mit dem Spiel. Etwas mehr eigener Code (nur die Funktionen, die wir brauchen). |
| B | Steamworks.NET als NuGet-Paket einbinden (eigene, ungekürzte Kopie) | Neue Abhängigkeit; Version muss zur `steam_api64.dll` des Spiels passen; Callback-Problem bleibt gleich; zwei Steamworks.NET-Varianten im Prozess. |
| C | Wie A, aber sofort mit Harmony-Patch in den Callback-Dispatcher des Spiels | Mehr Aufwand und Risiko am Anfang; erst nötig für Einladungen über die Freundesliste. |

**Entschieden (2026-12-13): Option A.** Für P2P `ISteamNetworkingMessages` (einfacher als `ISteamNetworkingSockets`, nutzt automatisch Steams Relay-Server, keine Portfreigaben nötig).

## 6. Ergebnis der Debug-Prüfung im Spiel

Test im Spiel am 2026-12-13, 09:08:
- `SteamProbe (Empty): Steam läuft, Name '…', SteamID <17-stellig>, Matchmaking verfügbar, NetworkingMessages verfügbar`
- Schon in der allerersten Szene (`Empty`, ca. 1,5 s nach dem Laden der Mod) ist Steam vom Spiel initialisiert.
- P/Invoke auf `steam_api64` funktioniert ohne eigenen DLL-Pfad: Die vom Spiel geladene DLL wird gefunden.
- Keine Fehler, kein Absturz.

**Fazit:** Option A ist technisch machbar.

## 7. Umsetzung in 1.2 (Stand 2026-12-13)

| Datei | Aufgabe |
|---|---|
| `Network\Steam\SteamNative.cs` | P/Invoke-Deklarationen und feste Steam-Konstanten (Callback-IDs, Struktur-Offsets) |
| `Network\Steam\SteamLobby.cs` | Lobby erstellen (nur Freunde), beitreten, verlassen; Ergebnisse über `IsAPICallCompleted`/`GetAPICallResult`; Mitgliederliste per Abgleich; hostende Freunde über `GetFriendGamePlayed` |
| `Network\Steam\SteamP2P.cs` | `ISteamNetworkingMessages`: reiner Transport (Bytes senden/empfangen, Sitzung schließen); seit 1.3 liegt der Verbindungsaufbau in `Network\PeerConnections.cs`, siehe `docs\Netzwerkprotokoll.md` |
| `Network\NetworkSession.cs` | Verbindet Lobby und P2P; Host verbindet sich mit jedem Client, Client nur mit dem Host |
| `Network\Messages\MessageId.cs` | Nachrichten-IDs (1 Byte am Anfang jeder Nachricht) |
| `UI\LobbyWindow.cs` | Fenster auf F6 (bis 2026-12-13 F8; Unity IMGUI) |

**Erkennung der Lobby:** Der Host setzt Lobby-Daten `tldmp_version = <Mod-Version>`. Ein Client verlässt eine Lobby ohne diesen Eintrag sofort wieder. Bei abweichender Version nur eine Warnung (genaue Prüfung in 1.3).

**Strukturgrößen (Windows, Packing 8):** `LobbyCreated_t` 16 Byte (EResult @0, Lobby-ID @8), `LobbyEnter_t` 24 Byte (Lobby-ID @0, Antwort @16), `FriendGameInfo_t` 24 Byte (GameID @0, Lobby-ID @16), `SteamNetworkingIdentity` 136 Byte, `SteamNetworkingMessage_t`: Daten-Zeiger @0, Größe @8, Absender-Identität @16.

**Bekannte Grenzen:**
- Ein Freund erscheint in „Freunde, die hosten“ erst, wenn Steam seinen Spielstatus mit Lobby meldet (kann ein paar Sekunden dauern).
- Beitritt über „Spiel beitreten“ in der Steam-Freundesliste oder über Overlay-Einladungen geht noch nicht (bräuchte Callbacks, siehe Abschnitt 4).
- Solange das Fenster offen ist, wird die Maus freigegeben; das Spiel reagiert im laufenden Spiel aber evtl. weiter auf Mausbewegungen.

## 8. Befund aus dem ersten Test von 1.2 (2026-12-13, 09:22)

- Lobby-Fenster funktioniert (öffnen/schließen auf F8).
- **„Hosten“ schlägt fehl:** `IsAPICallCompleted` meldet „fertig“, `GetAPICallResult` liefert danach aber nichts mehr („Steam meldet einen Fehler“).
- **Ursache:** Das Steamworks.NET des Spiels läuft im Manual-Dispatch-Modus. Sein `CallbackDispatcher.RunFrame` holt für **jeden** fertigen Steam-Aufruf sofort das Ergebnis ab (`SteamAPI_ManualDispatch_GetAPICallResult`, im Spiel vorhanden), auch für Aufrufe der Mod. Damit ist das Ergebnis verbraucht, bevor die Mod es abfragen kann. Polling von Call-Results über die Steam-Pipe des Spiels ist also **nicht möglich**. Gleiches gilt für den `LobbyEnter_t`-Callback.
- P2P über `ISteamNetworkingMessages` ist davon nicht betroffen (Nachrichten werden direkt abgeholt, keine Callbacks).

**Lösungsmöglichkeiten (entschieden 2026-12-13: eigene Steam-Pipe):**

| Option | Beschreibung | Bewertung |
|---|---|---|
| **Eigene Steam-Pipe (Empfehlung)** | Die Mod öffnet über `ISteamClient` (SteamClient020) eine eigene Verbindung zu Steam (`CreateSteamPipe` + `ConnectToGlobalUser`) und holt sich darüber eigene Matchmaking/Utils-Interfaces. Ergebnisse und Callbacks für die Aufrufe der Mod landen dann nur auf dieser Pipe; die Mod verarbeitet sie selbst per `ManualDispatch_RunFrame`/`GetNextCallback`. Das Spiel bleibt unberührt. Alle nötigen Funktionen sind in der DLL exportiert. | Kein Eingriff ins Spiel, saubere Trennung, bleibt bei P/Invoke (Option A). Bringt nebenbei Callbacks für die Mod (z. B. später Einladungen über die Freundesliste). |
| Eingriff in den Dispatcher des Spiels | Harmony-Patch auf `CallbackDispatcher.RunFrame` des Spiels (Option C aus Abschnitt 5) | Eingriff in Spielcode, muss die Callbacks des Spiels (Erfolge, Overlay) weiterreichen; anfälliger bei Updates. |

**Umsetzung (2026-12-13):** `Network\Steam\SteamPipe.cs`. Öffnet beim ersten Hosten/Beitreten über `SteamInternal_CreateInterface("SteamClient020")` eine eigene Pipe (`CreateSteamPipe`, `ConnectToGlobalUser`) und holt `SteamMatchmaking009` für diese Pipe. Jeden Frame: `ManualDispatch_RunFrame` + `GetNextCallback` auf der eigenen Pipe; bei `SteamAPICallCompleted_t` (703) wird das Ergebnis mit `ManualDispatch_GetAPICallResult` abgeholt und für `SteamLobby` bereitgelegt. Beim Beenden des Spiels `ReleaseUser` + `BReleaseSteamPipe`. Strukturen: `CallbackMsg_t` 24 Byte (Callback-ID @4, Daten-Zeiger @8, Größe @16), `SteamAPICallCompleted_t` (Aufruf @0, Callback-ID @8, Größe @12).

**Test 09:33:** Hosten über die eigene Pipe funktioniert (Pipe 2, User 1; Ergebnis 513 mit 16 Bytes; Lobby erstellt, verlassen, Pipe beim Beenden geschlossen). Auf der eigenen Pipe kommen zusätzlich normale Callbacks an, u. a. `LobbyEnter_t` (504), `LobbyChatUpdate_t` (505, Mitglied kommt/geht), `PersonaStateChange_t` (304). Die Mod nutzt sie bisher nicht; `LobbyChatUpdate_t` könnte später das Abfragen der Mitgliederliste ersetzen.
