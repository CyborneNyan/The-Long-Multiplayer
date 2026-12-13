# The Long Dark Multiplayer – Installation für Tester

Dauert etwa 10 Minuten. Gespielt wird nur im **Survival-Modus**.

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

> Aktueller Stand: Getestet wird nur die Verbindung, im Spiel sieht man sich noch nicht. Nach dem Test bitte `MelonLoader\Latest.log` schicken.

## Neue Mod-Version

Spiel beenden, die alte `TLDMultiplayer.dll` in `Mods` durch die neue ersetzen. Beide müssen dieselbe Version haben.

## Probleme

| Problem | Lösung |
|---|---|
| Kein schwarzes Fenster | Schritt 5: in `winhttp.dll` umbenennen. Liegen die Dateien direkt neben `tld.exe`? |
| Fenster geht kurz auf und wieder zu | .NET 6 Runtime fehlt (Schritt 2) |
| `0 Mods loaded` | DLL liegt nicht in `Mods` oder ist blockiert (Schritt 6) |
| Fehler oder Absturz | `MelonLoader\Latest.log` schicken. Nach einem TLD-Update die Mod vorerst aus `Mods` entfernen. |
| Mitspieler wird getrennt, wenn einer das Spiel minimiert | Im Spiel unter Grafik/Anzeige den Modus **Randloses Fenster** statt Vollbild wählen (im Vollbild hält das Spiel beim Minimieren an) |
| Virenscanner löscht `version.dll`/`winhttp.dll` | Datei wiederherstellen, Ausnahme für den Spielordner setzen |

## Entfernen

- **Nur die Mod:** `TLDMultiplayer.dll` aus `Mods` löschen.
- **Alles:** Im Spielordner `version.dll`/`winhttp.dll` und die Ordner `MelonLoader`, `Mods`, `Plugins`, `UserData`, `UserLibs` löschen. Spielstände bleiben erhalten.
