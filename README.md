# The Long Multiplayer

Eine Online-Koop-Mod für **The Long Dark**. Zwei Spieler überleben gemeinsam in derselben Survival-Welt.

> **Status: frühe Testphase (Version 0.0.6).** Vieles ist gebaut, aber noch nicht im Spiel bestätigt. Rechnet mit Fehlern und nutzt **Test-Spielstände**, nicht euren Hauptspielstand.

Die Mod-Datei heißt `TLDMultiplayer.dll`.

## Was die Mod kann

| Funktion | Stand |
|---|---|
| Steam-Lobby: hosten und Freunden beitreten (Hauptmenü → *Multiplayer*) | ✅ getestet |
| Mitspieler sehen: Position, Blickrichtung, Namensschild | ✅ getestet |
| Uhrzeit und Wetter kommen vom Host | ✅ getestet |
| Gemeinsam schlafen bzw. Zeit vergehen lassen | ✅ getestet |
| Gegenstände ablegen, platzieren und aufheben | ✅ getestet |
| Feuer in Öfen und Lagerfeuern | ✅ getestet |
| Spiel läuft minimiert weiter, ohne Trennung | ✅ getestet |
| Weltabgleich: beim Mitspieler liegt, was beim Host liegt | 🧪 gebaut, Test ausstehend |
| Durchsuchte Container | 🧪 gebaut, Test ausstehend |
| Türen öffnen und schließen, Schlösser aufbrechen | 🧪 gebaut, Test ausstehend |
| Gemeinsamer Spielstand: der Partner spielt in der Welt des Hosts | ⏳ geplant |
| Bewusstlos statt tot, Wiederbeleben durch den Mitspieler | ⏳ geplant |
| Lichtquellen des Mitspielers (Fackel, Laterne, Taschenlampe …) | ⏳ geplant |
| Gegenstände an den Mitspieler übergeben | ⏳ geplant |
| Tiere und Kämpfe | ⏳ geplant |

## Grundsätze

- **Nur 2 Spieler** und nur der **Survival-Modus**. Der Story-Modus wird nicht unterstützt.
- **Steam P2P:** Kein eigener Server und keine IP-Adressen. Verbunden wird über eine Steam-Lobby unter Steam-Freunden.
- **Der Host bestimmt die Welt:** Zeit, Wetter und Weltzustand rechnet der Host. Jeder Spieler ist für seinen eigenen Charakter zuständig.
- Beide Spieler brauchen **dieselbe Spielversion** und **dieselbe Mod-Version**.

## Voraussetzungen

- Windows 10/11 (64 Bit), The Long Dark auf Steam, Version **2.61**
- [MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3)
- [.NET 6 Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/6.0)

## Installation

Die Schritt-für-Schritt-Anleitung steht in [docs/Installation-fuer-Freunde.md](docs/Installation-fuer-Freunde.md). Kurzfassung:

1. Spielstände sichern (`%LOCALAPPDATA%\Hinterland\TheLongDark`).
2. MelonLoader in den Spielordner entpacken und das Spiel einmal starten.
   - Unter Windows 11: Erscheint beim Start kein schwarzes Konsolenfenster, `version.dll` in `winhttp.dll` umbenennen.
3. `TLDMultiplayer.dll` in den Ordner `Mods` im Spielordner legen.
4. Im Hauptmenü auf **Multiplayer** gehen. Einer wählt *Hosten*, der andere *Beitreten* und dann den Host. Danach wählt jeder seinen Spielstand.
5. Im Spiel zeigt das Pausenmenü (Esc) unter **Multiplayer** Status und Spieler, dort kann man die Sitzung auch verlassen.

Das alte Lobby-Fenster (**F6**) gibt es nur noch zur Fehlersuche: in `UserData\MelonPreferences.cfg` unter `[TLDMultiplayer]` `DebugWindow = true` setzen.

**Tipp:** Stellt im Spiel *Randloses Fenster* statt Vollbild ein, wenn ihr zwischendurch das Fenster wechselt.

## Selbst bauen

Ihr braucht das .NET 8 SDK. Die Mod selbst zielt auf `net6.0`, wie MelonLoader es verlangt.

1. Das Spiel einmal mit MelonLoader starten, damit `MelonLoader\Il2CppAssemblies` erzeugt wird.
2. In `src/TLDMultiplayer/GamePath.props` den eigenen Spielordner eintragen.
3. Bauen:

```powershell
dotnet build src/TLDMultiplayer
```

Die DLL landet in `build/` und wird automatisch in den `Mods`-Ordner des Spiels kopiert. Mit `-p:DeployToGame=false` wird nur gebaut, ohne zu kopieren.

Tests der Gegenstands-Synchronisation laufen ohne Spiel:

```powershell
dotnet run --project tests/ItemSync
```

Die Mod referenziert die Spiel-Assemblies nur aus dem lokalen Spielordner. **Spieldateien liegen nicht in diesem Repository** und werden auch nicht weitergegeben.

## Aufbau

```
src/TLDMultiplayer/
├─ Core/      Einstieg (MelonMod), Konfiguration, Logging
├─ Network/   Steam-Lobby, P2P, Nachrichten (Network/Messages)
├─ Sync/      Synchronisation je Thema (Spieler, Zeit, Wetter, Schlaf, Container, Gegenstände, Feuer, Türen)
├─ Patches/   Harmony-Patches
└─ UI/        Menüs (Haupt- und Pausenmenü), Lobby-Fenster zur Fehlersuche
docs/         Netzwerkprotokoll, Erkenntnisse über Spielklassen, Anleitungen
tests/        Simulationstests ohne Spiel
```

- Technik: C#, MelonLoader, HarmonyX und Il2CppInterop. Die Steam-Anbindung ist eine eigene schlanke Schicht über P/Invoke auf die `steam_api64.dll` des Spiels.
- Beschreibung aller Nachrichten: [docs/Netzwerkprotokoll.md](docs/Netzwerkprotokoll.md)

## Fehler melden

Bitte schickt die Datei `MelonLoader\Latest.log` aus dem Spielordner. Mod-Zeilen beginnen mit `[TLDMP]`. Schreibt dazu, was ihr gemacht habt und wer Host war.

## Danksagung und Hinweise

- Ideen und Erkenntnisse aus [SkyCoop](https://github.com/Filigrani/SkyCoop) von Filigrani (MIT-Lizenz). Code wurde nicht übernommen.
- Fanprojekt, nicht verbunden mit Hinterland Studio. *The Long Dark* ist eine Marke von Hinterland Studio Inc.
- Nutzung auf eigene Gefahr. Sichert eure Spielstände.

Projekt von **CyborneNyan**.
