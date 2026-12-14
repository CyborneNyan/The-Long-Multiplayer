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

## Uhrzeit (2.5)

- `GameManager.GetTimeOfDayComponent()` → `Il2Cpp.TimeOfDay`: `GetDayNumber()`, `GetNormalizedTime()` (0 … 1, 0,5 = Mittag), `SetNormalizedTime(float)`, außerdem `GetHour()`, `GetMinutes()`, `SetTODLocked(...)`, `Accelerate(...)`.
- `GameManager.GetUniStorm()` → `Il2Cpp.UniStormWeatherSystem`: `SetDayNumber(int)`, `SetNormalizedTime(float)`, `GetElapsedHours()`/`SetElapsedHours(...)`.
- Bestätigt (Test 2026-12-13): `TimeOfDay.SetNormalizedTime` passt Uhrzeit, Licht und Sonnenstand sofort an.

## Wetter (2.6)

- `GameManager.GetWeatherComponent()` → `Il2Cpp.Weather`: `GetWeatherStage()` (Enum `Il2Cpp.WeatherStage`, z. B. `Clear`, `LightSnow`, `Blizzard`, `Undefined`), `IsBlizzard()`, `GetCurrentTemperature()` usw.
- `GameManager.GetWeatherTransitionComponent()` → `Il2Cpp.WeatherTransition`: `ForceUnmanagedWeatherStage(WeatherStage, float)` (Stufe erzwingen, zweiter Wert vermutlich Übergangszeit), `ActivateWeatherSetImmediate(WeatherStage)`, `IsLocked()`.
- Region: `GameManager.m_LastOutdoorSceneSet` (Typ `Il2CppTLD.Scenes.SceneSet`), genutzt wird `.name`. Noch im Spiel zu bestätigen, welcher Name dort steht.
- Bestätigt (Test 2026-12-13): `ForceUnmanagedWeatherStage(LightFog, 10)` wird beim Client sichtbar übernommen. `m_LastOutdoorSceneSet.name` liefert z. B. `LakeRegion`.
- Noch zu bestätigen: ob `ForceUnmanagedWeatherStage(WeatherStage.Undefined, …)` das erzwungene Wetter wirklich aufhebt (Aufruf läuft ohne Fehler, Wirkung nicht beobachtet).

## Schlafen und Warten (3.1)

- `Il2Cpp.Panel_Rest` (Rast-Menü), Instanz über `InterfaceManager.GetPanel<Panel_Rest>()`:
  - `DoRest(int Stunden, bool wakeUpAtFullRest)` startet Schlafen, `DoPassTime(float sleepHours)` startet Warten, `OnCancel()` schließt das Menü. Gepatcht in `Patches\RestPatches.cs` (Prefix hält an, Postfix auf `OnCancel`).
  - Weitere: `GetAdjustedMaxSleep()` (int), `IsPassingTimeOnly()` (bool), `OnRest`, `OnPassTime`, `StartRest`.
- `GameManager.GetRestComponent()` → `Il2Cpp.Rest`: `AllowedToSleepAmount(int)` (bool, vermutlich „darf so lange schlafen“, im Test zu bestätigen), `IsFearOrAnxietyPreventingSleep()` (bool), `IsSleeping()`, `EndSleeping(bool interrupted)`, `BeginSleeping(...)` (mehrere Parameter), `AccelerateTimeOfDay`.
- `GameManager.GetPassTime()` → `Il2Cpp.PassTime`: `IsPassingTime()`, `Begin(float, Bed)`, `End()`.
- Bestätigt (Test 2026-12-13): verzögerter Aufruf von `DoRest` startet den Schlaf normal; `EndSleeping(false)` weckt auf. Das Spiel lehnt Schlafen bei zu wenig Müdigkeit erst innerhalb von `DoRest` ab.
- Befund (Test 2026-12-14): Nach „Schlafen“ ist das Rast-Menü schon geschlossen, auch wenn `DoRest` angehalten wird; Esc öffnet danach direkt das Pausenmenü, `OnCancel` wird nicht aufgerufen. Abbruch beim Warten auf den Mitspieler daher über Pausenmenü (`Panel_PauseMenu.ConfigureMenu`), Bewegung und Zeitlimit.
- `GetCancelAction()` (Action) existiert: Die Fortschrittsanzeige beim Schlafen/Warten bietet vermutlich einen Abbruch an (im Spiel prüfen).
- Noch im Spiel zu bestätigen: ob `DoPassTime` nach verzögertem Aufruf normal startet und ob `EndSleeping(false)` bzw. `PassTime.End()` sauber aufwecken.

## Container (3.2)

- Bestätigt (Test 2026-12-13, dritter Test): Container direkt nach dem Betreten geleert (Log „leer: True“) waren beim Öffnen trotzdem voll und nicht als durchsucht markiert – das Spiel stellt den Inhalt danach wieder her. Jetzt zusätzlich Leeren beim ersten Öffnen: Patches auf `Container.BeginContainerOpen`, `Container.ShowContainerContents(Action)`, `Panel_Container.SetContainer(Container, string)` (`Patches\ContainerPatches.cs`). Felder: `m_Items` (List<GearItemObject>), `m_GearToInstantiate`.
- `ContainerManager.m_Containers` (statische Liste). Bestätigt (Test 2026-12-13): `MarkAsInspected` + `DestroyAllGear` von außen zeigte keinen „durchsucht“-Zustand; jetzt zusätzlich Felder `m_Inspected`, `m_NotPopulated` (false), `m_RolledSpawnChance` (true), `m_GearToInstantiate` geleert. Bestätigt (Test 2026-12-13): Ein Patch auf `MarkAsInspected` greift nicht (vermutlich eingebettet); erkannt wird jetzt über das Feld `m_Inspected` im Takt.
- `Il2Cpp.Container`: `MarkAsInspected()`, `IsInspected()` (bool), Feld `m_Inspected` (bool), `DestroyAllGear()` (leert), `IsEmpty()`, `GetItems`, `BeginContainerOpen`/`BeginContainerClose`.
- `ContainerManager.FindContainerByGuid(string)` → `Container`; auch `FindContainerByPosition`.
- `ObjectGuid.GetGuidFromGameObject(GameObject)` → `string` (feste Kennung eines Objekts im Spielstand).
- Noch im Spiel zu bestätigen: ob die GUID eines Containers in verschiedenen Spielständen gleich ist und ob das Spiel `MarkAsInspected` auch beim Laden aufruft.

## Feuer: Brennen erzwingen (nach SkyCoop, 2026-12-13)

- Signaturen bestätigt (TLD 2.61): `Fire.m_FX` (`EffectsControllerFire`) mit `TriggerStage(FireState curState, bool shouldPlay, bool stopOtherStages)`, `Fire.m_HeatSource` (`HeatSource.TurnOn/TurnOff/IsTurnedOn`), `Fire.m_ApplyToHeatSource`, `Fire.m_StartedByPlayer`, `Fire.m_Campfire.SetState(CampfireState Placed/Lit/BurntOut)`.
- `GameManager.GetHeatSourceManagerComponent()`: `AddHeatSource/RemoveHeatSource(HeatSource)`, `m_HeatSources`.
- Ohne `m_FX.TriggerStage` bleibt ein per `FireStateSet` gesetztes Feuer unsichtbar (Vermutung aus den Tests, im Spiel zu bestätigen).

## Spielstände (Untersuchung 2026-12-13, für 3.10)

- Ordner: `%LOCALAPPDATA%\Hinterland\TheLongDark\Survival`: je Spielstand **eine Datei** `sandboxN` (230–350 KB, komprimiert), Profil `profile_survival.<Build>`; im Elternordner `steam_autocloud.vdf` (Steam Cloud).
- `PersistentDataPath` (statisch): `m_Path`, `m_PathSurvival`, `m_PathNoSync`, `m_PathNoSyncSurvival`, `SURVIVAL_PATH`, `GetPersistentDataPath()`, `CreatePersistentDataFolders()`.
- `SaveGameSystem` (statisch): `SaveGame(string name, string sceneSaveName)`, `RestoreGame(string name)`, `GetCurrentSaveName()`, `SetCurrentSaveInfo(Episode, SaveSlotType, uint saveId, string savename)`, `LoadSceneData(string name, string sceneSaveName)`, `SaveGlobalData/RestoreGlobalData`, `GetSortedSaveSlots(Episode, SaveSlotType)`.
- `SaveGameSlots` (statisch): `CopyData(string source, string dest, SaveSlotType)`, `CreateSlotFromData(string data, string filename, int compressedSize)`, `WriteSlotToDisk(string slotName)`, `TryLoadDataFromSlot<T>(string slot, string filename, ref T)`, `HasSaveSlot`, `GetUnusedGameId`, `ReInit`, `LoadAllSavedGameFiles`.
- `SaveGameDataPC` (statisch): `SaveData/LoadData/DeleteData(string name)`, `GetFullPath(string name)`, `LoadDataFromPath(string path, ref string data, ref int size)`, `CompressAndWriteString`.
- `Panel_MainMenu.OnLoadGame(SaveSlotType, int slotIndex)`, `OnLoadSaveSlot(...)`, `OnSandbox()`.

### Aufbau einer Spielstand-Datei (SaveProbe, Test 2026-12-13, 3.10.1)

- Die Datei `sandboxN` ist komprimiert (etwa 320 KB). `SaveGameDataPC.LoadDataFromPath` liefert sie entpackt als JSON (etwa 330.000 Zeichen).
- Oberste Ebene, Verwaltung: `m_InternalName` (`sandbox6`), `m_DisplayName` (Name im Spiel), `m_Timestamp`, `m_GameMode`, `m_GameId`, `m_InstalledOptionalContent`, `m_Version`, `m_Changelist`. Dazu `m_Dict` mit fast dem ganzen Inhalt.
- `m_Dict` enthält einen Eintrag je Abschnitt:
  - `boot`, `global` (etwa 19 KB, entpackt 53 KB), `info`, `sandbox_global`, `screenshot`;
  - **je besuchtem Gebiet bzw. Innenraum ein eigener Eintrag**, z. B. `LakeRegion` (281 KB) und `SafeHouseA` (19 KB).
- **Format jedes Eintrags:** Base64-Text, darin LZF-komprimiertes JSON (UTF-8). Erkennbar am ersten Byte `0x1F` (LZF: 32 Bytes unverändert), dahinter beginnt `{"m_…`. Ein eigener LZF-Entpacker steht in `Sync/SaveProbe.cs` (`LzfDecompress`).
- Im Speicher sind die Abschnitte Objekte. `SaveGameSlots.SaveDataToSlot(slot, key, data)` bekommt `BootSaveGameFormat`, `GlobalSaveGameFormat`, `SceneSaveGameFormat` (je Szene), `InfoSaveGameFormat`, `SandboxConfig.SandboxSaveGameFormat` und `ScreenshotSaveGameFormat`.
- **`global`** hat 90 Einträge. Die meisten sind JSON-Texte je System, sie mischen Charakter und Welt:
  - **Charakter:**
    - Inventar und Zustand: `m_Inventory_Serialized` (25 KB, `m_SerializedItems` 41 Gegenstände, `m_QuickSelectInstanceIDs`), `m_Condition_Serialized`, `m_Encumber_Serialized`, `m_Hunger_Serialized`, `m_Thirst_Serialized`, `m_Fatigue_Serialized`, `m_Freezing_Serialized`, `m_Rest_Serialized`, `m_WellFedSerialized`.
    - Krankheiten und Verletzungen: Frostbite, FoodPoisoning, SprainPain, SprainedAnkle/-Wrist, BloodLoss, BrokenRib, Infection, InfectionRisk, Hypothermia, Dysentery, Burns, CabinFever, IntestinalParasites, Headache, EmergencyStim, EnergyBoost, Willpower, Fear, Anxiety.
    - Position und Bewegung: `m_PlayerManagerSerialized` (`m_SaveGamePosition`, `m_SaveGameRotation`, Buffs), `m_PlayerMovementSerialized`, `m_PlayerClimbRopeSerialized`.
    - Fähigkeiten und Fortschritt: `m_PlayerSkillsSerialized`, `m_SkillsManagerSerialized` (je Fähigkeit `m_Points`), `m_PlayerGameStatsSerialized`, `m_PanelStatsSerialized`, `m_LogSerialized` (Tagebuch), `m_MapDataSerialized` (Karte), `m_CollectionManagerSerialized`, `m_KnowledgeManagerSerialized`, `m_UnlockedBlueprintsSerialized`.
  - **Welt:**
    - Zeit und Wetter: `m_TimeOfDay_Serialized` (Uhrzeit, gespielte Stunden, Tageszähler), `m_Wind_Serialized`, `m_Weather_Serialized`, `m_WeatherTransition_Serialized`, `m_AuroraManagerSerialized`.
    - Sonstiger Weltzustand: `m_SandboxManagerSerialized` (Missionen, Blackboard), `m_SnowPatchManagerSerialized`, `m_ChimneyDataSerialized`, `m_FlyOverSerialized`, `m_BearHuntReduxSerialized`, `m_RockCacheInfoSerialized`, `m_BeachcombingManagerSerialized` u. a.
  - **Gemischt:** `m_GameManagerSerialized.m_SceneTransitionDataSerialized`. Es enthält die Szene, in die beim Laden gesprungen wird (`m_SceneSaveFilenameCurrent`, `m_LastOutdoorScene`), und `m_PosBeforeInteriorLoad`. Diese Angaben gehören zum Spieler, der lädt.
- Einige Abschnitte, z. B. Condition, Hunger, Thirst, Fatigue und Encumber, lassen sich mit `System.Text.Json` nicht parsen. Vermutlich enthalten sie Werte wie `NaN` oder `Infinity`. Beim Austausch sollte man sie deshalb als unveränderten Text übernehmen und nicht neu erzeugen.
- Kleidung steht nicht als eigener Abschnitt in `global`. Vermutlich liegt sie im Inventar als getragene Gegenstände; das ist noch zu prüfen.
- Die Zustände von Containern, Gegenständen usw. liegen in den Szenen-Abschnitten (`LakeRegion`, `SafeHouseA` …), nicht in `global`.
- **Speichern erkennen:** `SaveGameSystem.OnSaveCompleted(name, compressedSizeBytes)` wird zuverlässig aufgerufen, auch für Profil (`profile_survival.<Build>`) und Einstellungen (`settings_survival.<Build>`). `SaveGameSlots.HandleOnSlotSaved` und `WriteSlotToDisk(string)` wurden **nicht** ausgelöst.
- Ablauf beim Szenenwechsel: zuerst das Profil, etwa 1 s später der Spielstand. Das Profil ist eine eigene Datei und gehört nicht zum Spielstand.

### Eigener Spielstand-Ordner (Test 2026-12-13, 3.10.1)

- `PersistentDataPath.Init` wird beim Start zweimal aufgerufen. Ein Postfix, der danach `PersistentDataPath.m_PathSurvival` auf `…\TheLongDark\Multiplayer` setzt, reicht aus: Laden-Liste, Speichern und Laden laufen komplett über diesen Ordner. Der normale Ordner `Survival` wird nicht berührt.
- Auch das Profil (`profile_survival.<Build>`) liegt in `m_PathSurvival`. Im umgelenkten Ordner entsteht deshalb ein eigenes, leeres Profil.
- Die Einstellungen (`settings_survival.<Build>`) wurden im Ordner `Multiplayer` nicht angelegt. Vermutlich liegen sie woanders.
- Im Elternordner `TheLongDark` liegen `steam_autocloud.vdf` und alte Spielstände (`sandbox12` usw.). Ob Steam Cloud `Multiplayer` mitsichert, ist ungeklärt.

## Hauptmenü (1.6)

- `Il2Cpp.Panel_MainMenu`: baut das Hauptmenü in `ConfigureMenu()` aus der Liste `m_MenuItems` (`List<Panel_MainMenu.MainMenuItem>`), einzeln über `AddMenuItem(MainMenuItem, int itemIndex)` in `m_BasicMenu` (`BasicMenu`).
- `Panel_MainMenu.MainMenuItem`: `m_Type` (`MainMenuItem.MainMenuItemType`: Sandbox, Story, TFTFTUpsell, IronRoadUpsell, Quit, Debug), `m_LabelLocalizationId`, `m_UseOverrideTint`, Farben.
- `Panel_MainMenu.GetActionFromType(MainMenuItemType)` liefert die Klick-Aktion (`Il2CppSystem.Action`).
- `BasicMenu.AddItem(string id, int value, int itemIndex, string labelText, string descriptionText, string secondaryText, Action onClickAction, Color tintNormal, Color tintHighlight)`, `Refresh()`, `HasActiveItemByID(string)`.
- Die Mod fügt vor `ConfigureMenu` einen Eintrag mit eigenem Typ-Wert (100) vor „Beenden“ ein und liefert dafür in `GetActionFromType` die Aktion (`UI\MainMenuEntry.cs`). Ob das Label (`m_LabelLocalizationId` = „Multiplayer“, kein Lokalisierungsschlüssel) und die Mausbedienung so funktionieren, ist im Spiel zu prüfen.

## Multiplayer-Untermenü (1.8)

- Aufbau über `BasicMenu.Reset()`, `AddItem(...)` je Eintrag, `SetBackAction(Action)` (Esc/Zurück), `Refresh()`, `SetItemSelectable(int, bool)`, `SetItemSelected(int)`, `GetSelectedItemIndex()`. Farben aus `m_ButtonTextColor_Normal`/`_Hover`.
- Label und Beschreibung werden als Klartext angezeigt (unbekannte Übersetzungs-IDs erscheinen unverändert, Test 1.6).
- Klick-Aktionen werden erst im nächsten Frame ausgeführt, damit das Menü nicht während der Klick-Verarbeitung umgebaut wird.
- Wiederherstellen: `Reset()`, dann `Panel_MainMenu.OnMainMenuTop()` (nur `ConfigureMenu()` ließ das Menü im Test unsichtbar). Weiter zur Spielstand-Auswahl: `Panel_MainMenu.OnSandbox()` (öffnet das Survival-Menü „Neu / Fortsetzen / Laden“, Test bestätigt).
- Nach einem Umbau verschieben sich die Einträge: Klicks kurz sperren (`MenuClickGuardSeconds`), sonst trifft ein Doppelklick einen anderen Eintrag.
- `BasicMenu`-Felder: `m_ItemModelList` (`List<BasicMenuItemModel>`), `m_OnClickBackAction`, `GetItemCount()`, `IsEnabled()`. `BasicMenuItemModel`: `m_Id`, `m_Value`, `m_ItemIndex`, `m_Action`, `m_LabelText`, `m_DescriptionText`, `m_SecondaryText`, `m_Selectable`.

## Pausenmenü (1.9)

- `Il2Cpp.Panel_PauseMenu`: `ConfigureMenu()` baut `m_BasicMenu` aus `m_MenuItems` (`List<Panel_PauseMenu.PauseMenuItemType>`: BackToGame, Badges, Options, Quit, Debug) über `AddMenuItem(int itemIndex)` und `GetActionFromType(PauseMenuItemType)`.
- Weitere: `Enable(bool)`, `OnDone()` (zurück ins Spiel), `OnOptions()`, `OnQuitGame()`/`DoQuitGame()`, `m_BasicMenuRoot`.
- Die Mod fügt während einer Sitzung den Typ-Wert 100 vor „Beenden“ ein und setzt nach dem Aufbau Label, Beschreibung und Aktion (`UI\PauseMenuEntry.cs`). Fehlt der Eintrag nach dem Aufbau, wird er direkt per `AddItem` eingefügt. Test 2026-12-13: Der Weg über `m_MenuItems` greift (das Spiel füllt die Liste nicht selbst neu), der Eintrag bekommt Id '100' und Index 4. Wiederherstellen über `Reset()` + `ConfigureMenu()` + `Refresh()` funktioniert im Pausenmenü (anders als im Hauptmenü).

## Fokus / Minimieren

- `GameManager.OnApplicationFocus(bool focusStatus)` und `GameManager.PauseWhenFocusLost(bool focusLost)` (statisch) halten das Spiel bei Fokusverlust an. Während einer Sitzung werden beide übersprungen (`Patches\FocusPatch.cs`).
- Weitere: `GameManager.m_IsPaused`, `m_PausedWhenFocusLost` (statisch), `InputManager.PauseGame()`. Das Pausenmenü (Esc) hält weiterhin an.

## Items (3.3)

- `PlayerManager.ProcessPickupItemInteraction(GearItem item, bool forceEquip, bool forceEquipImmediate, bool skipAudio)` liefert bool. Der Client fordert hier vor der Interaktion die Reservierung an und ruft die Methode nach Freigabe mit den ursprünglichen Argumenten erneut auf.
- `Inventory.AddGear(GearItem gi, bool enableNotificationFlag)` wird mit Prefix und Postfix abgefangen. Der Postfix meldet die Übernahme eines zugeordneten Weltgegenstands. Der Weltabgleich filtert anhand von `m_InPlayerInventory`, `m_InsideContainer` und `activeInHierarchy`.
- Die Signaturen sind in den lokalen IL2CPP-Assemblies für TLD 2.61 vorhanden. Welche Interaktionen diese Methoden im Spiel aufrufen, ist mit der Testversion zu prüfen.
- `GearItem.Drop(int numUnits, bool playSound, bool stickToFeet, bool force)` → abgelegter `GearItem` (gepatcht, Postfix).
- `GearItem.SerializeToString()`, `GearItem.InstantiateAndDeserializeGearItem(string prefabName, string serialized, Transform parent, bool applyPositioningFix, Action<GearItem>)` (statisch), `ForceGUIDSetup()`, `CurrentHP` (float).
- `GearManager.DestroyGearObject(GearItem)` (statisch), `PlayerManager.InstantiateItemAtLocation(string, int, Vector3, bool)` (jetzt zum Erzeugen benutzt), `GearItem.m_StackableItem.m_Units`.
- Bestätigt (Test 2026-12-13): `InstantiateAndDeserializeGearItem` meldet Erfolg, der Gegenstand war aber nicht sichtbar. Beim Platzieren (z. B. auf den Ofen) wird `Drop` an den Füßen aufgerufen, die endgültige Position kommt erst danach.
- Bestätigt (Test 2026-12-13): Herumliegende Gegenstände haben in jedem Spielstand eine **eigene GUID**; Container (fest in der Szene) dagegen dieselbe.
- GUID-Suche: `Il2CppTLD.PDID.PdidTable.GetGameObject(string)` (statisch). GUID setzen: `ObjectGuid.MaybeAttachObjectGuidAddOrReplace(GameObject, string)`; lesen: `ObjectGuid.MaybeGetGuidFromGameObject(GameObject)`.

## Feuer (3.4)

- `FireManager.m_Fires` (statische Liste aller Feuer), `FireManager.FindFireByGuid(string)` (statisch), `GameManager.GetFireManagerComponent().InstantiateCampFire()` → `Fire`.
- `Fire`: `GetFireState()` (`FireState`), `GetRemainingLifeTimeSeconds()`, `Serialize()`/`Deserialize(string)`, `m_Campfire`, `TurnOn(FuelSourceItem, bool)`, `TurnOff()`, `ForceBurnTimeInMinutes(float)`, `AddFuel(GearItem, bool)`, `StartFireLit()`.
- `Campfire`: `Serialize()`/`Deserialize(string)`, `ActiveCampfires` (statisch).
- `FireState`: Off, Starting_FireStarterUse, Starting_TinderSmolder, Starting_TinderSmallFlame, Starting_MediumBurn, Starting_FullBurn, FullBurn, Blownout. `LockState`: Locked, Unlocked, Broken.
- Bestätigt (Test 2026-12-13): `Fire.Deserialize` allein zündet nicht an; beim Anzünden durchläuft das Feuer die Starting_*-Zustände (nicht senden, sonst Pendeln).
- Bestätigt (Test 2026-12-13): `FireStateSet(FullBurn)` + `ForceBurnTimeInMinutes` ergibt kein sichtbares Feuer und Restdauer 0; das Feuer geht danach aus. Felder: `m_ElapsedOnTODSeconds`, `m_MaxOnTODSeconds` (Rest = Max − Elapsed), `m_FX`, `m_HeatSource`.
- Bestätigt (Test 2026-12-13, dritter Test): `Fire.TurnOn` mit kurz erzeugtem `GEAR_Softwood` lässt das Feuer aus (Off → Off).
- Jetzt Diagnose: nacheinander `Deserialize`, `TurnOn` mit Brennstoff, `FireStateSet(FullBurn)`; nach jedem Schritt Zustand, Elapsed/Max, `m_FX`, `m_HeatSource`, `m_StartHasBeenCalled` im Log.
- Noch zu bestätigen: ob das erzeugte Lagerfeuer richtig steht.

## Türen und Schlösser (3.5)

- `OpenClose`: `Open(bool isImmediate, bool fromLink)`, `Close(bool, bool)`, `IsOpen()`, Feld `m_IsOpen`, `PerformInteraction()`, `PlayAnimationsImmediate(bool)`.
- `Lock`: `SetLockState(LockState)`, `m_LockState`, `IsLocked()`.
- Bestätigt (Test 2026-12-13): Patches auf `OpenClose.Open/Close` (zwei Parameter) wurden nie aufgerufen; erkannt wird jetzt über `m_IsOpen`/`m_LockState` aller Objekte der Szene im Takt (`Object.FindObjectsByType`).

## Eigene Objekte in der Spielwelt (2.2)

- Platzhalter-Figur: `GameObject.CreatePrimitive(PrimitiveType.Capsule)`, Collider entfernt. Unity zerstört sie bei einem Szenenwechsel, `Sync\RemotePlayers.cs` erzeugt sie dann neu.
- Bestätigt (Test 2026-12-13): Das Standard-Material der Kapsel nutzt den Shader `Standard`, die Figur ist im Spiel sichtbar. Noch zu prüfen: ob `GetPlayerTransform().position` auf Höhe der Füße liegt (sonst schwebt oder versinkt die Figur).

Bestätigt im Test zu zweit (2026-12-13): `m_ActiveScene` wechselt beim Verlassen eines Gebäudes (z. B. `SafeHouseA` → Außenregion).

Noch im Spiel zu bestätigen (Test 2.1): ob `m_ActiveScene` beim Betreten von Gebäuden wechselt und ob die Kamera-Drehung der Blickrichtung des Spielers entspricht.
