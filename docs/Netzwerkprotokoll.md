# Netzwerkprotokoll (Roadmap 1.3)

Stand: 2026-12-13, Mod-Version 0.0.1, Protokoll-Version 12 (`Core\ModInfo.cs`).

## Aufbau einer Nachricht

```
[1 Byte MessageId][Inhalt …]
```

- Alle IDs stehen in `Network\Messages\MessageId.cs`, mit Beschreibung des Inhalts.
- Schreiben mit `MessageWriter`, lesen mit `MessageReader` in **derselben Reihenfolge**.
- Zahlen Little-Endian. `bool` = 1 Byte. `string` = `ushort` Länge in Bytes + UTF-8. `Vector3` = 3 × `float`, `Quaternion` = 4 × `float` (x, y, z, w).
- Höchstgröße: `MaxMessageBytes` in der Konfiguration (Standard 16384). Größere Nachrichten werden nicht gesendet bzw. beim Empfang verworfen.
- Ist eine Nachricht zu kurz oder kaputt, loggt der `MessageRouter` eine Warnung und verwirft sie (kein Absturz).

## Senden

`SteamP2P.Send(steamId, bytes, reliable)`:
- `reliable: true` → zuverlässig, in Reihenfolge (für Verbindung, Ereignisse, Zustandswechsel)
- `reliable: false` → schnell, darf verloren gehen (später für Position/Blickrichtung)

## Empfangen

Ein Thema meldet seine Empfänger einmal an:

```csharp
MessageRouter.Register(MessageId.Xyz, (sender, reader) => { … reader.ReadFloat() … });
```

## Verbindungsaufbau und Versionsprüfung (`Network\PeerConnections.cs`)

1. Client tritt der Lobby bei → nimmt den Host als Gegenstelle auf. Host sieht den Client in der Lobby → nimmt ihn auf.
2. **Beide** senden `Hello` (Protokoll-Version, Mod-Version) jede `HelloResendSeconds`, bis die Verbindung steht. Weil beide zuerst senden, nimmt jede Seite die Steam-Sitzung der anderen automatisch an (kein Steam-Callback nötig).
3. Host prüft das `Hello` des Clients:
   - Mod-Version **und** Protokoll-Version gleich → `Welcome`, Client gilt beim Host als verbunden.
   - sonst → `Reject` mit Grund (z. B. „Unterschiedliche Mod-Version: Host 0.0.2, du 0.0.1“).
4. Client: `Welcome` → verbunden. `Reject` → verlässt die Sitzung, Grund steht im Lobby-Fenster und im Log.
5. `Hello` vom Host beim Client öffnet nur die Sitzung, entschieden wird per `Welcome`/`Reject`.
6. `Goodbye` beim Verlassen. Geht der Host, verlässt der Client die Sitzung.

## Spielerzustand (Roadmap 2.1)

`PlayerState` (ID 6), schnell gesendet, `PlayerSendRate` mal pro Sekunde (Standard 10) an alle verbundenen Spieler, nur wenn man im Spiel ist (nicht Hauptmenü/Laden).
Inhalt: `uint` laufende Nummer, `string` Szene, `Vector3` Position, `float` Drehung (Grad), `float` Blick hoch/runter (Grad, −90 … 90).
Empfänger verwerfen Pakete mit älterer laufender Nummer.
Seit Protokoll 4 (Roadmap 2.4): Im Hauptmenü oder beim Laden wird alle `NotInGameSendSeconds` (1 s) ein `PlayerState` mit **leerer Szene** gesendet (= „nicht im Spiel“, übrige Werte 0). Die Figur wird dann ausgeblendet. Etwa 40 Bytes + Szenenname pro Paket.

## Uhrzeit und Wetter (Roadmap 2.5/2.6)

- `TimeState` (ID 7), Host → Client, schnell, alle `TimeSyncSeconds` (5 s): `int` Tag, `float` Tageszeit (0 … 1). Der Client übernimmt sie, wenn seine Zeit um mehr als `TimeSyncToleranceMinutes` (2 Spielminuten) abweicht.
- `WeatherState` (ID 8), Host → Client, schnell, bei Änderung sofort, sonst alle `WeatherSyncSeconds` (5 s): `string` Region, `int` Wetterstufe. Der Client erzwingt die Stufe nur, wenn er in derselben Region ist (Übergang `WeatherTransitionSeconds`, 10 s); beim Trennen oder in einer anderen Region wird das aufgehoben.
- Beide nur, wenn der jeweilige Spieler im Spiel ist (nicht Hauptmenü/Laden).

## Gemeinsam schlafen/warten (Roadmap 3.1)

Alle zuverlässig gesendet.
1. Spieler wählt im Rast-Menü Schlafen oder Warten → `RestRequest` (`float` Stunden, `bool` nur warten) an den Mitspieler; das Spiel startet noch nicht.
2. Menü geschlossen, bevor es losging → `RestCancel`.
3. Host hat eigenen und fremden Wunsch → `RestStart` (`float` Stunden = kürzere Dauer) an den Client, beide starten gleichzeitig.
4. Wer aufwacht bzw. fertig ist (auch geweckt oder abgebrochen) → `RestEnd`, der andere beendet sein Schlafen/Warten ebenfalls.
Während des gemeinsamen Schlafens/Wartens wendet der Client keine Uhrzeit-Korrektur an; danach gleicht `TimeState` die Uhren wieder an.

## Durchsuchte Container (Roadmap 3.2)

`ContainerSearched` (13, zuverlässig): `string` Szene, `string` Container-GUID, `ulong` SteamID dessen, der durchsucht hat.
- Wer einen Container durchsucht, schickt die Nachricht an den Mitspieler. Der leert ihn (sofort, wenn er in der Szene ist, sonst beim nächsten Betreten).
- Beide merken sich die Einträge der Sitzung, jeder Eintrag wird nur einmal angewendet und nie beim Spieler, der selbst durchsucht hat.
- Der Host schickt beim Verbinden eines Clients alle gemerkten Einträge; der Client vergisst seine Liste beim Trennen.

## Items, Feuer, Türen (Roadmap 3.3–3.5)

Alle zuverlässig, beide Richtungen. Je Objekt gilt der letzte Stand; beide merken sich die Stände der Sitzung (`Sync\SessionRecords.cs`), angewendet wird in der eigenen Szene, sobald sie geladen ist. Der Host schickt beim Verbinden alles Gemerkte, der Client vergisst es beim Trennen.
- `ItemPickedUp` (14): Szene, GUID, Prefab-Name, Position → Gegenstand beim anderen entfernen (nicht aus dessen Inventar); ohne passende GUID der nächste gleichen Namens im Umkreis `ItemMatchRadius`.
- `ItemDropped` (15): Szene, GUID, Prefab-Name, Position, Drehung, `int` Menge, `float` Zustand → Gegenstand mit derselben GUID erzeugen bzw. verschieben. Nach dem Platzieren erneut gesendet.
- `FireState` (16): Szene, GUID, Lagerfeuer ja/nein, Position, Drehung, `int` FireState (FullBurn/Blownout; Off nur bei neuen Lagerfeuern), `float` Restbrenndauer (s), `Fire.Serialize`, `Campfire.Serialize` → übernehmen, fehlendes Lagerfeuer erzeugen.
- `DoorState` (17): Szene, Kennung, offen → öffnen/schließen. `LockState` (18): Szene, Kennung, `LockState` als int.
- `FireState` wird auch beim Verbinden bzw. beim ersten Erfassen einer Szene für jedes schon brennende Feuer gesendet.
- `WorldItems` (19, Host → Client, Roadmap 3.6): Szene, Teil, Teile gesamt, Anzahl, je Gegenstand Prefab-Name, Position, Drehung, Menge, Zustand. Gesendet, wenn beide `WorldItemsDelaySeconds` in derselben Szene sind; der Client entfernt Übriges und ergänzt Fehlendes (Abgleich über Name und Umkreis `ItemMatchRadius`).
- Kennung (`Sync\WorldIds.cs`): GUID des Spiels oder `path:Szene|Wurzel#i/Kind#i/…`.

## Verbindungsabbrüche (Roadmap 1.5)

| Fall | Erkennung | Host | Client |
|---|---|---|---|
| Spieler meldet sich ab | `Goodbye` | entfernt den Spieler | Host weg → Sitzung beendet |
| Absturz, Internet weg, Steam-Problem | `Heartbeat` jede `HeartbeatSeconds` (1 s, schnell gesendet); nach `ConnectionTimeoutSeconds` (10 s) ohne **irgendeine** Nachricht gilt die Verbindung als verloren | entfernt den Spieler: „Verbindung zu <Name> verloren“ | verlässt die Sitzung: „Verbindung zum Host verloren“ |
| Verbindung kommt nicht zustande | nach `ConnectTimeoutSeconds` (20 s) noch kein `Welcome` bzw. gültiges `Hello` | entfernt den Spieler | verlässt die Sitzung: „Verbindung zum Host kam nicht zustande“ |
| Spieler verlässt die Steam-Lobby | Mitgliederliste | entfernt den Spieler | Host weg → Sitzung beendet |
| Lobby bei Steam weg | Mitgliederzahl 0 | Sitzung beendet | Sitzung beendet |

Seit Roadmap 2.8: Während einer Sitzung läuft das Spiel auch minimiert weiter (`Application.runInBackground = true`, danach alter Wert). Stand das eigene Spiel trotzdem länger als `StallSeconds` (2 s) still, werden danach die eigenen Zeitlimits für alle Mitspieler neu gestartet (man trennt nicht wegen der eigenen Pause). Die Gegenseite kann bei einer eigenen Pause über 10 s weiterhin trennen.

Hinweis: Hat der Host einen Spieler wegen Zeitüberschreitung entfernt, verbindet er sich mit ihm erst wieder, wenn dieser die Lobby verlässt und neu beitritt. Der Client verlässt nach eigener Zeitüberschreitung die Lobby ohnehin selbst.

## Regeln für Änderungen

- Neue Nachricht: neue ID in `MessageId.cs` (nie eine bestehende ID umnutzen), Inhalt dort beschreiben.
- Aufbau einer bestehenden Nachricht geändert → `ModInfo.ProtocolVersion` erhöhen.
- Für Testversionen an Freunde zusätzlich `ModInfo.Version` erhöhen.
