# XR Horror Escape Room

A first-person **VR horror escape room** for **Meta Quest**, built with **Unity 6** and the **XR Interaction Toolkit**.

You wake inside an otherworldly concert hall, sign a contract with an "eternal symphony orchestra", and are dragged into the backrooms. The only way to fight back is music: pick up an instrument and **play it to banish the monster that fears it**, clear the arena, and face the conductor.

---

## Contents

- [Game flow](#game-flow)
- [Tech stack & requirements](#tech-stack--requirements)
- [Getting started](#getting-started)
- [Controls](#controls)
- [Scenes](#scenes)
- [Project structure](#project-structure)
- [Key gameplay systems](#key-gameplay-systems)
- [Building for Quest](#building-for-quest)
- [Editor tooling & test menus](#editor-tooling--test-menus)
- [Troubleshooting](#troubleshooting)
- [Repository housekeeping](#repository-housekeeping)
- [Credits & license](#credits--license)

---

## Game flow

The whole game runs as a three-leg loop, driven in code by `GameSession` + `GameFlowManager`:

1. **Act 1 — The Concerthall.** A "Welcome" card grows and fades, background music (`shipOfFools`) starts, and a rules board appears: *"This is the eternal symphony orchestra — 1) do not make noise 2) have fun."* The player scribbles a signature; a white flash covers the moment the boss and the player are teleported together, the boss is revealed as a jumpscare, and the scene loads the backrooms.
2. **Act 2 — The Backrooms.** The mechanic-learning arena. Each monster can only be banished by playing the matching instrument (drums / trumpet / violin / flute). Walking, running and the wheel inventory are always available; attacking is enabled only from here on.
3. **Act 3 — Return to the Concerthall.** The player is placed back where they started, now fighting the conductor boss (`BossAI`): survive the spawned waves, then hit the boss with the instrument he is currently afraid of.

`conductor.unity` is a **separate, self-contained boss arena** with its own intro (`BossIntroCutscene`) — it is not part of the wired concert-hall loop and is the scene enabled for the default build.

---

## Tech stack & requirements

| | |
| --- | --- |
| **Engine** | Unity **6000.6.2f1** (Unity 6) |
| **Build target** | Android → Meta Quest (also runs in the Editor via the XR Interaction Simulator) |
| **Render pipeline** | Universal Render Pipeline (URP) **17.6.0**, Linear colour space |
| **XR** | XR Interaction Toolkit **3.6.0**, XR Management **4.7.0**, OpenXR **1.18.0**, Meta OpenXR **2.6.1**, Meta XR SDK Interaction (OVR) **207.0.0** |
| **Input** | Input System **1.20.0** (new input system) |
| **Other packages** | Timeline **6.6.0**, AI Navigation **2.0.14**, glTFast **6.20.0**, Visual Scripting **1.9.12**, uGUI **2.6.0** |

Full dependency list: [`Packages/manifest.json`](Packages/manifest.json).

---

## Getting started

1. **Install the editor.** Install **Unity 6000.6.2f1** through Unity Hub with the **Android Build Support** module (including *OpenJDK*, *Android SDK & NDK Tools*). A Quest headset is only needed to test on device.
2. **Clone the repository.**

   ```bash
   git clone https://github.com/LuckyMcLucks/xr-game-dev.git
   ```

3. **Open the project.** Add the folder in Unity Hub and open it with 6000.6.2f1. The first import and package resolution take a while.
4. **Open a scene and press Play.** Start with `Assets/Scenes/backrooms.unity` (the arena) or `concerthall.unity`. In the Editor, use the **XR Interaction Simulator** to drive the rig without a headset.

---

## Controls

Built on the XR Interaction Toolkit Starter Assets defaults, plus the project's own actions:

| Action | Input |
| --- | --- |
| Walk | Left thumbstick |
| Turn | Right thumbstick |
| Sprint | Click **left** thumbstick (or `Left Shift` in the Editor) — drains the shared stamina pool |
| Grab / hold an object | Grip |
| Trumpet / Flute | Hold the instrument and **pull the trigger** to play (valves animate; `Space` also plays in the Editor) |
| Violin | Hold the bow and rub it across the violin |
| Drums | Strike a drum pad with a drumstick |
| **Summon the inventory wheel** | **Hold left controller primary button (`A`/`X`)** |
| Choose a wheel slot | **Right thumbstick**, while the wheel is open |
| Summon the highlighted item | Release the wheel-open button |
| Sign the contract (Act 1) | **Hold `Space` + left mouse** in the Editor; in a headset draw with the controller tip |

The wheel bindings live on [`Assets/Prefabs/UI/InstrumentWheel.prefab`](Assets/Prefabs/UI/InstrumentWheel.prefab) (`WheelInventory.openAction` / `selectStickAction`).

---

## Scenes

| Scene | Role | Player rig |
| --- | --- | --- |
| [`SampleScene.unity`](Assets/Scenes/SampleScene.unity) | Package test scene (no `Player` tag) | – |
| [`concerthall.unity`](Assets/Scenes/concerthall.unity) | Act 1 intro **and** the Act 3 boss fight; baked lightmaps | `XR Origin (XR Rig)` |
| [`backrooms.unity`](Assets/Scenes/backrooms.unity) | Act 2 arena: 4 instrument zones, 4 monsters, nav mesh, exit | `VR Player Sim` (`Player`) |
| [`conductor.unity`](Assets/Scenes/conductor.unity) | Standalone boss arena (`BossIntroCutscene` + `BossAI`) | `VR Player Sim` (`Player`) |

**Build scene list** (`ProjectSettings/EditorBuildSettings.asset`) lists concerthall, backrooms, conductor and SampleScene — **only `conductor` is currently enabled**, so a default build ships just the arena. Enable the others (keeping concerthall → backrooms order) to build the full loop.

---

## Project structure

```text
xr-game-dev/
├── Assets/
│   ├── Editor/                  Build + utility editor scripts (QuestBuild, PlayerSceneSetup, GameNameSetup, SummonSelfTestMenu)
│   ├── Scripts/                 All gameplay code — see below
│   ├── Scenes/                  SampleScene, concerthall, backrooms, conductor (+ baked lightmaps & NavMesh assets)
│   ├── Prefabs/                 Instruments · Monsters · Particles · Props · UI · backrooms
│   ├── Timeline/                IntroCinematic.playable, BossReveal.playable
│   ├── Settings/                URP assets + Build Profiles/Meta Quest.asset
│   ├── Audio/                   Music + sound effects (mp3/wav)
│   ├── 2d/ · Texture/ · Materials/   UI sprites, textures and materials
│   ├── Imports/                 Imported 3D models (chair, conductor, piano, trumpet, violin, mini-monsters, …)
│   ├── Player stuff/            XR Origin (XR Rig) Variant.prefab (the rig) + legacy wheel prefab
│   ├── XR/ · XRI/ · Oculus/ · Plugins/   XR / OpenXR / Meta configuration
│   ├── Samples/                 XR Interaction Toolkit starter assets
│   ├── TextMesh Pro/            Fonts, resources and shaders
│   └── InputSystem_Actions.inputactions
├── Packages/                    manifest.json, packages-lock.json
├── ProjectSettings/             Unity project + player settings
├── build_BackUpThisFolder_ButDontShipItWithYourGame/   ⚠ committed IL2CPP build output — see Housekeeping
└── README.md
```

`Assets/Scripts` is grouped by role:

| Folder | Scripts |
| --- | --- |
| `Instruments/` | `DrumPad`, `DrumPlacer`, `DrumStick`, `InstrumentStamina`, `SimpleBow`, `SimpleViolin`, `TrumpetValves` |
| `Inventory/` | `InstrumentPickup`, `ItemData`, `ItemInstance`, `SummonSelfTest`, `WheelInventory` |
| `Monsters/` | `BossAI`, `BossArenaPenaltyManager`, `BossIntroCutscene`, `FinaleMonsterTrigger`, `MonsterAI`, `MonsterZoneTrigger`, `PassiveRoamer`, `SonicWaveProjectile` |
| `Player/` | `ConcertHallIntro`, `CutsceneDirector`, `ExitDoor`, `GameFlowManager`, `GameSession`, `GrabAssist`, `HandModelSwitcher`, `HeadAttachedUI`, `MonsterClearWatcher`, `PlayerRigLock`, `PlayerSprint`, `ProximityInteractor`, `SceneBootstrapper`, `SignaturePanel`, `StartCameraPose`, `VRPlayerController`, `WhiteFlash` |
| `Editor/` | `ConcerthallCutsceneFloor`, `ConcerthallDiag`, `ConcerthallLightSetup`, `ConcerthallMaterialSetup` |

---

## Key gameplay systems

- **Instrument ↔ monster pairing.** Every monster declares a `requiredInstrument` (`Trumpet`, `Drums`, `Violin`, `Flute`). Playing that instrument while the monster is in range banishes it. Instruments notify monsters through `MonsterAI.NotifyInstrument(type)` / `BossAI.NotifyInstrument(type)`.
- **Inventory wheel.** `WheelInventory` is a thumbstick-driven radial menu (no UI raycasting needed). Slots stay locked until the matching instrument is found and grabbed in the world (`InstrumentPickup` → `ItemData`, with optional second prefab for two-handed items like the violin + bow).
- **Stamina.** `InstrumentStamina` is one shared pool for playing instruments **and** sprinting; exhausting it drops you back to a walk until it recovers.
- **Flow & persistence.** `GameSession` holds the run state (contract signed, current act, progress); `GameFlowManager` fades and loads scenes; `SceneBootstrapper` wires each scene on load (which pieces of UI/locomotion/attack are enabled on which visit).
- **Cutscenes.** `ConcertHallIntro` is a coroutine-driven, head-tracking-friendly intro; `CutsceneDirector` plays a Timeline while freezing/restoring the player; `WhiteFlash` covers hidden teleports; `Assets/Timeline/*.playable` hold the music and the boss reveal.
- **Enemies.** `MonsterAI` (patrol → stalk → sprint → jumpscare) with a NavMesh agent; `BossAI` (wave spawning → vulnerable → strike with the weakness instrument → death) drives a 3-wave finale.

---

## Building for Quest

A one-click builder lives in [`Assets/Editor/QuestBuild.cs`](Assets/Editor/QuestBuild.cs):

- **Build ▸ Build And Run on Quest** — builds, installs and launches on the connected headset.
- **Build ▸ Build Quest APK** — builds the APK only.
- **Command line:**

  ```bash
  Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod QuestBuild.BuildBatch
  ```

The APK is written to `Builds/Quest/Game.apk` (the `Builds/` folder is git-ignored). Only scenes ticked in the **Build Profiles ▸ Scene List** are included, in list order. The builder also strips the desktop-only XR Interaction Simulator from the shipped build (`StripXRSimulatorFromBuild`).

---

## Editor tooling & test menus

| Menu | What it does |
| --- | --- |
| **Build ▸ Build And Run on Quest** / **Build Quest APK** | Quest build (see above) |
| **Tests ▸ Set Up Open Scene Like Backrooms** | Gives the open scene the backrooms player setup: a working `InstrumentWheel`, `InstrumentPickup` on every loose instrument, and a `PlayerSprint` object. Safe to re-run. |
| **Tests ▸ Run Summon Self-Test** | Enters Play mode with the `SummonSelfTest` flag set to exercise the inventory-summon path. |

`Assets/Scripts/Editor/` also contains concert-hall helpers (`ConcerthallLightSetup`, `ConcerthallMaterialSetup`, `ConcerthallCutsceneFloor`, `ConcerthallDiag`).

---

## Troubleshooting

- **Console spam: `Screen position out of view frustum (Camera rect 0 0 …)`.** `Prefabs/UI/InstrumentWheel.prefab` is a World-Space `Canvas` that carries a `GraphicRaycaster` but no `worldCamera`, so it falls back to the XR camera and warns when wheel graphics project off-screen. The wheel is driven purely by the right thumbstick, so the raycaster is unused — **disable it** to silence the warnings.
- **Black screen / nothing responds in the Editor.** You are likely missing an XR simulator or headset connection. Enable the XR Interaction Simulator for headset-less testing; it is automatically removed from player builds.
- **`RuntimeNavMeshBuilder … invalid vertex data`.** The `NavMeshSurface` was baked against geometry that has since changed — re-bake the surface (`Window ▸ AI ▸ Navigation`) after editing the arena.
- **`CS0618` warning in `ProximityInteractor.cs`.** It calls the obsolete parameterless `FindObjectsByType<T>()`; use `FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)`.
- **First open looks broken / empty.** Package resolution and asset import are still running — wait for the bottom-right progress bar to finish.

---

## Repository housekeeping

- `build_BackUpThisFolder_ButDontShipItWithYourGame/` and `.utmp/` are **committed build artifacts** (IL2CPP output / Unity temp). They are not needed to open the project and can be deleted; add them to `.gitignore` if you want a clean tree.
- `/Documentation/` is listed in `.gitignore` (kept local only).
- No `LICENSE` file is present in the repository, so no license is granted by default — add one if you intend to distribute.

---