# OFS ModMenu

Trainer-Menü für **Ore Factory Squad** (Steam, threeW) als MelonLoader-Mod.
Unity 6000.3.13 IL2CPP · MelonLoader 0.7.3 · gebaut gegen Steam-Build `24304783` (Juli 2026).

Für Spieler: siehe [LIESMICH.txt](LIESMICH.txt). Der Rest hier richtet sich an Entwickler.

## Funktionen

| Bereich | Inhalt |
|---|---|
| Werkzeuge | Trainer an/aus, Grab-Tempo ×1–10, Grab-Größe ×1–4 |
| Geld & Level | Betrag 1.000–1.000.000, Geld/XP gutschreiben, Level +1, Kontostand live |
| Spieler | Tempo-Boost ×1–5, unendliche Ausdauer |
| Behälter | Kapazität ×1–10 für Rucksack, Sack, LKW, Bergbaufahrzeug |

Bedienung per F8, Pfeiltasten und Maus. Während das Menü offen ist, sind Kamera, Bewegung und Werkzeug blockiert.

## Aufbau

```
OFSModMenu/     Mod.cs   Cheat-Zustand, Menüzeilen, Harmony-Patches
                Menu.cs  uGUI-Menü (Aufbau, Eingabe, Darstellung)
dumper/         Hilfsprogramm: listet Typen/Methoden aus den Il2Cpp-Dummy-DLLs
build.ps1       bauen + ins Spiel installieren
package.ps1     Weitergabe-ZIP unter dist/ erzeugen
```

## Bauen

```powershell
.\build.ps1                                  # bauen + installieren
.\build.ps1 -NoDeploy                        # nur bauen
.\build.ps1 -GameDir "C:\...\Ore Factory Squad"
```

Voraussetzungen: .NET SDK 8, und das Spiel muss **einmal mit MelonLoader gestartet** worden sein — die Referenz-DLLs unter `MelonLoader\Il2CppAssemblies\` entstehen erst dabei und werden nach jedem Spiel-Update neu erzeugt.

Auf diesem Rechner liegt das SDK unter `%USERPROFILE%\.dotnet` und ist **nicht im PATH**; `build.ps1` findet es dort von selbst.

Das Spiel muss beim Installieren beendet sein, sonst ist die DLL gesperrt.

## Spielklassen erkunden

```powershell
$env:DOTNET_ROOT="$env:USERPROFILE\.dotnet"
$dll = "D:\Steam\steamapps\common\Ore Factory Squad\MelonLoader\Il2CppAssemblies\Assembly-CSharp.dll"
.\dumper\bin\Release\net8.0\dumper.exe $dll UpgradeManager      # Typen nach Namen
.\dumper\bin\Release\net8.0\dumper.exe $dll m:AddMoney          # Typen nach Methodenname
```

Die `NativeMethodInfoPtr_…`-Felder kodieren die vollständige Signatur (`AddMoney_Public_Void_Int32_EconomyType_0`) — der schnellste Weg an Parametertypen zu kommen, weil die Dummy-DLLs keine Methodenrümpfe enthalten.

## Fallstricke (teuer erkauft)

- **IMGUI ist aus dem Build gestrippt.** Jedes `GUI.` / `GUILayout.` / `Event.current` wirft `NotSupportedException: Method unstripping failed`, und zwar schon beim ersten Zugriff. Deshalb ist das Menü vollständig in uGUI gebaut, mit einem zur Laufzeit gesuchten TMP-Font.
- **Keine Harmony-Patches auf Methoden mit By-Ref-Enum-Parameter.** `DiggerController.GetCurrentToolParams(…, DigFailReason&)` zerlegt das Il2Cpp-Trampolin mit einer `NullReferenceException` und legt die gepatchte Methode komplett lahm. Gleiches Muster bei `ItemContainerBase.get_TotalCapacity` (virtuell, Basisklasse).
- **Eingaben nur über das neue Input System** (`Keyboard.current`, `Mouse.current`). `UnityEngine.Input` ist hier nicht benutzbar.
- **Nie stur jeden Frame einen Wert überschreiben, den das Spiel selbst umschaltet.** `Character.Motion.LinearSpeed` festzuklemmen killt den Sprint — die Ausdauer lief trotzdem leer. Stattdessen: fremde Änderungen als neue Basis übernehmen und nur skalieren.
- **Plausible Klassennamen lügen.** `UpgradeManager.GetShovelStats`, `SimplePlayerController`, `LocalDigAtPosition`, `ItemContainerBase.TotalCapacity` sahen alle richtig aus und waren alle tot. Was jedes Mal die Wahrheit lieferte, war das Log — deshalb schreibt jeder Patch beim ersten Auslösen einmal seine Vorher/Nachher-Werte hinaus. Eine fehlende Zeile in `MelonLoader\Latest.log` entlarvt einen Fehlgriff sofort.

## Funktionierende Hooks

| Zweck | Ziel |
|---|---|
| Grab-Größe | Prefix `DiggerController.ApplyOpLocally(ref DigOp o)` → `o.size` (`DigOp` ist verschachtelt: `DiggerController.DigOp`) |
| Grab-Tempo | Postfix `T_Tool.ComputeDelay` → Ergebnis teilen **und** `viewmodelAnimator.speed` mitziehen |
| Geld/XP/Level | `FactoryManager.Instance.AddMoney` / `AddXP` / `SetLevel`, Enum `EconomyType.EconomyType_Sale` |
| Kapazität | Postfix `T_Bag.get_MaxCapacity`, `T_Truck` / `T_Sack` / `T_MinerVehicle.get_TotalCapacity` |
| Ausdauer | Prefix `PlayerProgressManager.NotifyLocalToolUsed` + `GetLocalStaminaSpeedMultiplier` → 1 |
| Menü blockt Steuerung | Prefix `ShotSystemFirstPerson.OnUpdate` + `Character.Player.IsControllable` |

Der Spieler ist ein GameCreator-`Character` mit `IsPlayer` (Objektname `LocalGamePlayer`).

## Warum Grab-Tiefe fehlt

`DigOp.opacity` ist auf 0..1 begrenzt und liegt bereits bei `1.00` — pro Schlag wird an der Stelle ohnehin alles abgetragen. Ein Multiplikator wird zurückgeschnitten und bewirkt nichts. „Tiefer" geht nur über einen größeren Pinsel, und das ist der Größe-Regler. Der Regler wurde deshalb entfernt statt als Attrappe stehen zu lassen.
