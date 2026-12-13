# The Long Dark Multiplayer – Installation für Tester

Dauert etwa 10 Minuten. Gespielt wird nur im **Survival-Modus**, zu zweit.

> **Testphase (Mod-Version 0.0.2):** Bitte einen **eigenen Test-Spielstand** anlegen, nicht den Hauptspielstand. Beim Abgleich entfernt die Mod beim Mitspieler herumliegende Gegenstände, die beim Host nicht liegen, und das Spiel speichert das.

## Voraussetzungen

- Windows 10/11 (64 Bit), The Long Dark auf Steam
- **Gleiche Spielversion** wie der Host (aktuell **2.61**, steht unten links im Hauptmenü)
- **Gleiche Mod-Version** wie der Host
- Auf Steam mit dem Host befreundet

## Downloads

| Was | Download |
|---|---|
| .NET 6 Runtime (x64) | [Herunterladen](https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-x64-installer) (Download startet automatisch) |
| MelonLoader 0.7.3 (x64) | [MelonLoader.x64.zip](https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip) |
| Die Mod | `TLDMultiplayer.dll` – **Link folgt** (bis dahin von mir per Discord) |

## Installation

1. **Spielstände sichern:** `Windows + R` → `%LOCALAPPDATA%\Hinterland\TheLongDark` → den Ordner irgendwo hin kopieren.
2. **.NET 6 Runtime** installieren (Datei aus der Tabelle ausführen).
3. **Spielordner öffnen:** Steam → Rechtsklick auf The Long Dark → *Verwalten* → *Lokale Dateien durchsuchen*.
4. **MelonLoader** entpacken, und zwar direkt in den Spielordner. Danach liegen neben `tld.exe` die Datei `version.dll` und der Ordner `MelonLoader`.
5. **Spiel einmal starten.** Ein schwarzes Konsolenfenster erscheint, der erste Start dauert 1–5 Minuten. **Nicht abbrechen.** Danach das Spiel beenden.
   - **Kein schwarzes Fenster?** (Windows 11) Dann `version.dll` in **`winhttp.dll`** umbenennen und das Spiel erneut starten. Tipp: Im Explorer unter *Ansicht → Einblenden → Dateinamenerweiterungen* aktivieren, sonst entsteht `winhttp.dll.dll`.
6. **Mod einfügen:** `TLDMultiplayer.dll` in den Ordner **`Mods`** im Spielordner kopieren.
   - Falls Windows die Datei blockiert: Rechtsklick → *Eigenschaften* → Haken bei *Zulassen* setzen.

So sieht es fertig aus:

```
TheLongDark\
├─ tld.exe
├─ version.dll   (oder winhttp.dll)
├─ MelonLoader\
└─ Mods\
   └─ TLDMultiplayer.dll
```

## Prüfen

Spiel starten. Im schwarzen Fenster bzw. in `MelonLoader\Latest.log` muss stehen: `TLDMultiplayer` mit Versionsnummer und `[TLDMP] geladen`.

## Zusammen spielen

1. Beide starten das Spiel bis ins Hauptmenü.
2. **F6** öffnet bzw. schließt das Multiplayer-Fenster.
3. **Host:** Auf *Hosten* klicken.
4. **Mitspieler:** Nach ein paar Sekunden erscheint der Host unter *Freunde, die hosten*. Dort auf *Beitreten* klicken.
5. Bei beiden erscheint *verbunden*. Mit *Verlassen* wird die Verbindung getrennt.
6. Beide laden ihren Survival-Spielstand (Test-Spielstand). Ihr seht euch, sobald ihr in derselben Region seid.

**Was synchron ist:**

| Funktion | Hinweis |
|---|---|
| Mitspieler sehen (Position, Name) | Namensschild über dem Kopf |
| Uhrzeit und Wetter | kommen vom Host |
| Schlafen und Zeit vergehen lassen | Die Zeit läuft erst weiter, wenn **beide** schlafen bzw. warten. Wer zuerst liegt, wartet auf den anderen. Wer aufwacht, weckt den anderen. |
| Herumliegende Gegenstände | Beim Mitspieler liegt, was beim Host liegt. Aufheben und Ablegen sieht der andere. Hebt ihr gleichzeitig dasselbe auf, bekommt es nur einer. |
| Durchsuchte Container | Durchsucht der eine einen Schrank, ist er beim anderen leer und als durchsucht markiert |
| Feuer | Ein angezündeter Ofen oder ein Lagerfeuer brennt auch beim anderen |
| Türen und Schlösser | Öffnen, Schließen, Aufbrechen |

**Noch nicht synchron:** Tiere, Kämpfe, Kadaver, eigenes Inventar und Kleidung, Inhalt von Containern (nur „durchsucht“), Ernten und Herstellen. Der Mitspieler ist vorerst nur eine einfache Figur.

**Gut zu wissen:**
- Minimieren und Fensterwechsel sind während einer Sitzung erlaubt, das Spiel läuft weiter. Das Pausenmenü (Esc) hält das eigene Spiel aber an.
- Nach dem Spielen bitte die Datei `MelonLoader\Latest.log` schicken, bei Problemen von **beiden** Spielern.

## Neue Mod-Version

Spiel beenden, die alte `TLDMultiplayer.dll` in `Mods` durch die neue ersetzen. Beide müssen dieselbe Version haben.

## Probleme

| Problem | Lösung |
|---|---|
| Kein schwarzes Fenster | Schritt 5: in `winhttp.dll` umbenennen. Liegen die Dateien direkt neben `tld.exe`? |
| Fenster geht kurz auf und wieder zu | .NET 6 Runtime fehlt (Schritt 2) |
| `0 Mods loaded` | DLL liegt nicht in `Mods` oder ist blockiert (Schritt 6) |
| Fehler oder Absturz | `MelonLoader\Latest.log` schicken. Nach einem TLD-Update die Mod vorerst aus `Mods` entfernen. |
| Mitspieler wird getrennt, wenn einer das Spiel minimiert | Sollte seit 0.0.2 nicht mehr passieren. Falls doch: im Spiel unter Grafik/Anzeige **Randloses Fenster** statt Vollbild wählen und das Log schicken |
| „Version passt nicht“ / Verbindung wird abgelehnt | Beide brauchen exakt dieselbe `TLDMultiplayer.dll` |
| Mitspieler unsichtbar | Seid ihr in derselben Region? Beide müssen einen Spielstand geladen haben (nicht im Hauptmenü). |
| Virenscanner löscht `version.dll`/`winhttp.dll` | Datei wiederherstellen, Ausnahme für den Spielordner setzen |

## Entfernen

- **Nur die Mod:** `TLDMultiplayer.dll` aus `Mods` löschen.
- **Alles:** Im Spielordner `version.dll`/`winhttp.dll` und die Ordner `MelonLoader`, `Mods`, `Plugins`, `UserData`, `UserLibs` löschen. Spielstände bleiben erhalten.
