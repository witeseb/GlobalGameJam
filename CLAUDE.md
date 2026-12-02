# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Global Game Jam Unity project: a first-person stealth game. You play a mouse who sneaks past cats to steal a "Big Cheese" and escape. The player can put on a **mask** (a disguise). Cats react differently depending on whether the mask is on, and the mask drains over time.

- Unity **6000.4.10f1** (Unity 6.4), URP 17.4, Input System 1.19 (`activeInputHandler: 1` means the new Input System only; legacy `Input.*` calls will not work).
- All gameplay code is in `Assets/Scripts/` and compiles into the default `Assembly-CSharp` assembly. There are no asmdefs, namespaces, or tests.
- Scripts are grouped by context: `Player/`, `AI/` (cats, vision, patrol), `Objects/` (pickups, interactables, extraction), `UI/` (HUD, menus, cutscene, billboards), `Level/Spawning/` (spawners that read point containers), `Level/Generation/` (procedural level), `Level/Generation/Furnishing/` and `Debug/` (runtime debug tools). Put new scripts in the matching folder, and move existing ones inside Unity (or together with their `.meta`) so the GUIDs survive.
- Generated files (`*.csproj`, `GlobalGameJam.sln`, `Library/`, `Temp/`, `obj/`) come from Unity. Don't edit them.

## Game design (intended)

This is the design the game is meant to have. Much of it isn't built yet (see "Design vs. current code" below). When code and this section disagree, build toward this section.

**Phase 1: Heist.** The player starts at a random spawn point. Regular cats patrol the level. The player sneaks around, can collect optional small cheeses, and must find the Big Cheese.

**Phase 2: Escape.** Picking up the Big Cheese starts this phase:
- An alarm moment (stinger sound, short screen shake, music change) signals that the rules changed.
- All regular cats leave the map. Cats the player can see **run away** (in fear of the boss) and are removed once out of sight. Cats the player can't see are removed immediately.
- The lives HUD is replaced by a boss warning, because lives don't apply to the boss.
- The **boss cat** spawns and roars. It's meant to raise the difficulty and the tension for the run to the exit.
- The player must bring the Big Cheese to the extraction point to win.

**Regular cats**
- They use the mask and detection rules described under Architecture → Cats.
- The player has **3 lives** against regular cats. When a cat reaches the player, it plays a catch animation and the player loses one life. Losing all 3 lives means game over.

**Boss cat**
- **Spawn:** it spawns near the player, not too close and not too far: inside a minimum-to-maximum band of **walking distance** (NavMesh path length, not straight-line distance) from the player. It never spawns where the player can see it, and never near the extraction point. It starts already hunting the player, so every escape phase opens with the player running from the boss and trying to break its line of sight.
- **Awareness:** it's bigger than a regular cat, so its vision cone is wider and longer.
- **Mask rules:** the same as the current `BossCatAI` logic. Being seen unmasked is an instant chase. Putting the mask on while in its view is an instant chase. Staying masked in view builds suspicion until the boss chases. Standing still while masked slows the suspicion.
- **Smell (scent trail):** the Big Cheese stinks, which is why only the boss can track the player. While carrying it, the player drops scent points along their path. Each point fades after a while, but the player's **current position always smells fresh**, even when standing still, so hiding in one spot never shakes the boss. The mask does **not** hide scent. Smell brings the boss to the player; the mask is the defense when it arrives.
- **States:**
  - **Chase:** it sees the player (per the mask rules) and runs at them. If it loses sight briefly, it goes to Sniff.
  - **Sniff:** it stops at the last place it saw the player and plays a sniff animation and sound, then goes to Patrol.
  - **Patrol:** it wanders nearby for a while. This is the player's breather. Then it goes to Track.
  - **Track:** it **follows the scent trail** along the player's path (not a straight line) toward the player's current position, slower than the player walks. It skips ahead to the freshest scent point within a short radius, so the player can't loop it around furniture. If it sees the player, the mask rules apply. If it reaches the player's position without seeing them, it goes to Sniff.
  - **Catch:** if the boss reaches the player, the game is lost instantly. There are no lives against the boss.
- **Feedback:** the player must always be able to tell the boss is tracking them: sniffing sounds that get louder as it gets closer, plus a nose icon above its head (via `Billboard`).
- **Tuning values** (spawn distance, scent lifetime, patrol time, track speed, skip radius) are untested starting values. Expose them in the Inspector and adjust them in playtests.

**Desks (TableA): hiding spots with HP**
- The player can hide under a TableA desk. Cats are too tall to follow, so a desk is a refuge, but never a permanent one: cats destroy it to get to the player. A cat whose job is catching an intruder doesn't give up when it knows where the intruder is.
- Each desk has **HP**. Damage is permanent (no regeneration) and should show visibly (cracks), so the player can see how much protection is left. A destroyed desk is gone for the rest of the run, including anything sitting on it.
- **Regular cats:** if a cat is chasing the player and the player hides under a desk, the cat attacks the desk (scratching) until it breaks. This is slow, so the player has time to slip out the far side. When the desk breaks with the player still under it, the cat catches them (they lose 1 life, as with any catch).
- **Boss:** when the boss's smell leads it to a desk the player is under, it destroys the desk in **one slam**, whatever the desk's HP. If the player is still under it, they're caught and the game is lost instantly. The slam always gets a warning first:
  1. **Suspicion:** the boss stops at the desk and sniffs hard. Its icon changes from the nose to "!" and a low growl plays. This is the cue to get out.
  2. **Wind-up:** it rears up and jumps, which is the last chance to slip out.
  3. **Slam:** camera shake, crack sound, dust, and the desk is destroyed.
  If the player escapes during the warning, the boss still slams and destroys the desk, then goes to Sniff and keeps tracking the scent.
- **Tuning values** (desk HP, regular cat damage rate, boss warning and wind-up durations) are untested starting values. Expose them in the Inspector.

**Design vs. current code** (as of 2026-12-02)
- The escape phase, boss spawn, boss states, scent trail and lives are built (see Architecture). Still missing:
  - No audio clips, music source or HUD objects are assigned yet: `EscapePhase` (stinger, escape music, `livesHud`/`bossWarningHud`) and `BossCatAI` (roar, sniff, catch clips) skip whatever is empty. There is no lives HUD yet.
  - The boss model is a static T-pose mesh without an Animator. `BossCatAI` tilts and bobs the `model` child as placeholder motion and fires the Animator triggers `Roar`, `Sniff`, `Catch` only if a controller has them. The arms stick out about 2 m each side, so they clip through walls.
  - The boss uses the `Cat` NavMesh agent type (the only one baked), so its paths are planned for a 0.3 m radius.
  - Game over and win are still a log plus a scene reload (`PlayerLives`) or a log (`ExtractionPoint`).
- Desks have no HP and can't be destroyed. Hiding under one is purely physical: nothing detects that the player is under a desk, and cats don't react to it. TableA is placed by `RoomFurnisher` (with chairs) and decorated by `IngredientDecorator`, so destroying one also has to clean up the props on top of it.

## Working with the project

- There is no CLI build or test workflow. Code compiles when the Unity Editor regains focus or refreshes.
- The **unity-mcp** server is connected. Use `Unity_GetConsoleLogs` to check compile errors after editing scripts, and `Unity_RunCommand` to inspect or modify scenes and objects in the Editor.
- Batch build, if ever needed: `"C:/Program Files/Unity/Hub/Editor/6000.4.10f1/Editor/Unity.exe" -batchmode -quit -projectPath . -buildWindows64Player <out.exe>`. This fails while the Editor has the project open.

## Scene flow

`Main Menu` → `Cutscene` → `Level` (the enabled scenes in Build Settings).

- `MainMenuManager` loads the hardcoded scene name `"Cutscene"`.
- `CutsceneManager` (in `CutsceneSlides.cs`) loads the scene named in its `nextSceneName` inspector field.
- `Level_Im.unity` is a working or alternate copy of the level and is disabled in the build.

Renaming a scene breaks these string references.

## Architecture

**Input**
- `InputHandler` reads the project-wide actions (`InputSystem.actions`, defined in `Assets/InputSystem_Actions.inputactions`) by name: `Move`, `Look`, `Jump`, `Sprint`, `Mask`.
- It forwards these to `PlayerController.Move/Look/Jump` and `PlayerMask.SetMaskActive`. The mask is held, not toggled: `started` puts it on and `canceled` takes it off.
- `PlayerInteractor` separately reads the `Interact` action.
- Adding a new action means adding it to the `.inputactions` asset with the exact name the code looks up.

**Player** (the `Player` child of `PlayerPrefab`, which has `PlayerController`, `CharacterController`, `PlayerMask`, `PlayerInventory`, `PlayerInteractor`, `PlayerLives`, and `ScentTrail`)
- `PlayerController` handles CharacterController movement, gravity, stamina for sprinting, sprint FOV, and head bob.
- It uses the `CharacterController` on its own GameObject and the `playerCamera` assigned in the prefab (falling back to a child camera), so extra cameras in the scene, such as a minimap or cutscene camera, don't affect it.
- `PlayerInteractor` raycasts from `Camera.main` along `interactableLayer` and calls `IInteractable.Interact(PlayerInventory)`. `BigCheese` and `SmallCheese` implement this interface. New pickups should implement `IInteractable` and sit on the interactable layer.
- `PlayerInventory` raises `OnInventoryChanged(int smallCount, bool hasBigCheese)`, and the UI subscribes to it.
- `PlayerMask.IsMasked` is the core stealth state. It swaps between the `unmaskedModel` and `maskedModel` GameObjects.
- `PlayerLives`: `TryCatch()` (regular cats) costs a life and respawns the player; `TryCatchFatal()` (boss) ends the run. Both raise `OnCaught`; 0 lives or a fatal catch raises `OnGameOver`.
- `ScentTrail` drops scent points while the player has the Big Cheese. `GetNextTarget` tells a tracker where to walk next; the player's own position always counts as fresh scent.
- `PlayerController.ShakeCamera(degrees, seconds)` shakes the view (used by the alarm).
- `PlayerSight` (static) answers "can the player see this point/object?" from the player camera, for despawning cats and placing the boss.

**Cats.** Each cat combines a `VisionSensor` with an AI script and a movement script.
- `VisionSensor.CanSeeTarget()` uses an overlap sphere on `targetMask`, then a view-angle check, then a raycast against `obstacleMask`. It runs every frame for each cat.
- `CatPatrol` moves a cat with a `NavMeshAgent` (`MoveTo`, `Stop`, `HasArrived`, `PathIsPartial`) and patrols when `IsPatrolling`: Territory mode wanders between nearby `PatrolNetwork` waypoints, Route mode walks `patrolPoints`. The walk animation (`IsWalking`) follows the agent's velocity.
- `RegularCatAI` works with `CatPatrol`. States: Idle (patrol), Confused, Chasing, Searching, Catching, Fleeing.
  - If the player is unmasked and in view for `unmaskedDetectionDelay` seconds, the cat chases.
  - Taking the mask off while in view causes an instant chase.
  - Being seen while masked adds a strike and makes the cat Confused, which pauses the patrol. Reaching `maxStrikes` triggers a chase.
  - Losing sight turns a chase into a search; reaching the player is a catch (`PlayerLives.TryCatch`).
  - `LeaveLevel(...)` (escape phase): removed at once if the player can't see it, otherwise it runs away and is removed once out of sight.
- `BossCatAI` uses `CatPatrol` only as a mover (its patrol stays off). States: Roar → Chase (hunts the player's real position for `huntDuration`) → Sniff → Patrol → Track, plus Catch.
  - Mask rules (in Sniff/Patrol/Track): seen unmasked or putting the mask on in view = instant chase. Masked in view = it stops and stares while suspicion builds (slower if the player is frozen), then chases.
  - Chase → lost sight → walks to the last seen spot → Sniff → Patrol (wander near that spot) → Track (follows `ScentTrail`, slower than the player) → reached the player's position unseen → Sniff.
  - Catch only happens from Chase and calls `PlayerLives.TryCatchFatal()`.
  - Icons: `chaseIcon` (Roar/Chase/Catch), `suspicionIcon` (suspicion > 0), `noseIcon` (Sniff/Track). All use `Billboard`.

**Level setup**
- `PlayerSpawnManager` (in `PlayerSpawner.cs`), `CheeseSpawner`, and `ExitSpawner` each pick random children of an assigned container Transform as spawn points.
- `PlayerSpawnManager` disables the CharacterController before teleporting the player and re-enables it afterwards.
- `ExtractionPoint` is a trigger: the player wins when they enter it while holding the Big Cheese (it also stops the boss).
- `EscapePhase` (on the `Spawner` object in all three level scenes) starts phase 2 from `PlayerInventory.OnInventoryChanged`: alarm, screen shake, music swap, regular cats leave, HUD swap, then `BossSpawner.Spawn` after `bossSpawnDelay`.
- `BossSpawner` picks the boss spot from `PatrolNetwork` waypoints plus random NavMesh points: inside the walking-distance band, out of the player's sight, at least `minExitDistance` from the exit. If nothing passes, it relaxes the band first, then the exit rule, then visibility. No boss is placed in the scenes; it only exists after the pickup.

**Procedural level** (`Level_Proc.unity`, `Level/Generation/`)
- `LevelGenerator` is the only MonoBehaviour in the pipeline. It holds the settings (grouped as `layoutSettings`, `geometrySettings`, `populationSettings`) and runs the steps in `Awake` with `[DefaultExecutionOrder(-100)]`, before the spawners read their containers.
- The steps are plain C# classes: `LayoutPlanner` (rooms, links, A* hallways and doorways into a `LevelLayout`) → `LevelGeometryBuilder` (tiles, `Hall_*` pieces, columns, lights) → `KeyRooms` (start / exit / cheese rooms) → `RoomFurnisher` (furniture per room, plus `IngredientDecorator`) → `LevelPopulator` (spawn points, patrol waypoints, cat spawns) → NavMesh bake.
- `LevelLayout` is pure data. Only `LayoutPlanner` writes it; every other step only reads it.
- `RoomFurnisher` is a separate component and never sees the grid: it gets one `Request` per room and returns that room's free, reachable floor spots.
- One `System.Random` from the seed drives everything except ingredients, which use their own stream. Changing ingredient settings never moves furniture, spawns or cats. Changing anything else reshuffles everything that is generated after it.

**Debug tools** (`Debug/`)
- `DebugOverlay` creates itself after the first scene loads, in the Editor and development builds only, and survives scene loads. Nothing is placed in a scene.
- Keys: **F1** (or backquote) opens the panel (status, cheats, game flow, teleports, cat/boss controls, time scale, scene loading), **F2** toggles the free camera (`DebugFreeCamera`), **F3** toggles the world overlay (vision cones, cat states, NavMesh paths, scent trail, Big Cheese/exit markers).
- While the panel or free camera is open, the player's control is disabled. The free camera takes the `MainCamera` tag and switches the player camera off until it's released.
- Cheats are static flags in `DebugCheats`, read by the gameplay code: `GodMode` (`PlayerLives.CanBeCaught`, `BossCatAI.TryCatchPlayer`), `Invisible` (`VisionSensor.CanSeeTarget`), `InfiniteMask` (`MaskMeterController`), `InfiniteStamina` (`PlayerController`). Debug-only entry points: `PlayerLives.DebugSetLives`, `BossCatAI.DebugForceState`, `RegularCatAI.DebugForceChase`.
- When adding a game state or mechanic, add its control to the overlay too.

**UI**
- `CheeseUIController` subscribes to `PlayerInventory.OnInventoryChanged`.
- `MaskMeterController` owns the mask durability. It drains the meter while masked, regenerates it otherwise, and calls `PlayerMask.RemoveMask()` when the meter is empty.
- `UIManager` is a thin facade that wraps these two controllers.
- `Billboard` (in `BillBoard.cs`) turns world-space icons, such as the cats' question-mark and chase icons, to face the camera.

## Gotchas

- Several class names don't match their file names: `CutsceneManager` is in `CutsceneSlides.cs`, `PlayerSpawnManager` is in `PlayerSpawner.cs`, and `Billboard` is in `BillBoard.cs`. Unity expects a MonoBehaviour's class name to match its file name. If you fix a mismatch, rename the file and the class together, keep the `.meta` file (it holds the GUID), and check in the Editor that the components in the scene still resolve.
- The following are still unimplemented and appear as `TODO`s or `Debug.Log` placeholders:
  - Game over screen (`PlayerLives` reloads the scene instead)
  - Win screen (`ExtractionPoint`)
  - Desk HP and the boss's desk slam (see "Game design (intended)")
- `CameraController.cs` is an empty stub.
- Mixed indentation: most files use tabs, and some (`CatPatrol`, `RegularCatAI`, the UI scripts) use 4 spaces. Match the file you're editing.
