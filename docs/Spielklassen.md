# Spielklassen (Erkenntnisse)

Stand: TLD 2.61, Il2Cpp-Assemblies vom 2026-12-13. Namespace der Spielklassen: `Il2Cpp`.

Hinweis: Im Namespace `Il2Cpp` gibt es eine Klasse `Log`, die mit unserer `TLDMultiplayer.Core.Log` kollidiert.
Deshalb nicht `using Il2Cpp;` schreiben, sondern einzelne Klassen per Alias einbinden (`using GameManager = Il2Cpp.GameManager;`).

## GameManager (`Il2Cpp.GameManager`, Assembly-CSharp)

Zentrale Klasse des Spiels, fast alles ist über statische Methoden erreichbar.

| Zweck | Aufruf | Genutzt in |
|---|---|---|
| Transform des eigenen Spielers (Position) | `GameManager.GetPlayerTransform()` | `Sync\PlayerSync.cs` (2.1) |
| Hauptkamera (Blickrichtung: `eulerAngles.y` = Drehung, `eulerAngles.x` = Blick hoch/runter) | `GameManager.GetMainCamera()` | `Sync\PlayerSync.cs` (2.1) |
| Name der aktuellen Spielszene | `GameManager.m_ActiveScene` (statisch, string) | `Sync\PlayerSync.cs` (2.1) |
| Hauptmenü bzw. leere Ladeszene aktiv | `GameManager.IsMainMenuActive()`, `GameManager.IsEmptySceneActive()` | `Sync\PlayerSync.cs` (2.1) |

Weitere, noch nicht genutzt, aber für später interessant:
- `GetPlayerObject()`, `HasPlayerObject()`, `GetVpFPSPlayer()`, `GetVpFPSCamera()`, `GetPlayerManagerComponent()`, `GetPlayerMovementComponent()`
- `GetTimeOfDayComponent()` (für 2.5 Uhrzeit), `GetWeatherComponent()`, `GetWeatherTransitionComponent()`, `GetWindComponent()`, `GetUniStorm()` (für 2.6 Wetter)
- `GetInventoryComponent()`, `GetConditionComponent()`, `GetSpawnRegionManager()`
- `TryGetCurrentRegionName(...)`, `IsOutDoorsScene(...)`

## Eigene Objekte in der Spielwelt (2.2)

- Platzhalter-Figur: `GameObject.CreatePrimitive(PrimitiveType.Capsule)`, Collider entfernt. Unity zerstört sie bei einem Szenenwechsel, `Sync\RemotePlayers.cs` erzeugt sie dann neu.
- Noch im Spiel zu prüfen: welcher Shader das Standard-Material bekommt (wird beim Erzeugen geloggt) und ob die Kapsel richtig dargestellt wird (nicht pink/unsichtbar); ob `GetPlayerTransform().position` auf Höhe der Füße liegt (sonst schwebt oder versinkt die Figur).

Bestätigt im Test zu zweit (2026-12-13): `m_ActiveScene` wechselt beim Verlassen eines Gebäudes (z. B. `SafeHouseA` → Außenregion).

Noch im Spiel zu bestätigen (Test 2.1): ob `m_ActiveScene` beim Betreten von Gebäuden wechselt und ob die Kamera-Drehung der Blickrichtung des Spielers entspricht.
