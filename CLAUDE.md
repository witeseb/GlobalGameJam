# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Global Game Jam Unity project: a first-person stealth game. You play a mouse who sneaks past cats to steal a "Big Cheese" and escape. The player can put on a **mask** (a disguise). Cats react differently depending on whether the mask is on, and the mask drains over time.

- Unity **6000.4.10f1** (Unity 6.4), URP 17.4, Input System 1.19 (`activeInputHandler: 1` means the new Input System only; legacy `Input.*` calls will not work).
- All gameplay code is in `Assets/Scripts/` and compiles into the default `Assembly-CSharp` assembly. There are no asmdefs, namespaces, or tests.
- Scripts are grouped by context: `Player/`, `AI/` (cats, vision, patrol), `AI/Animation/` (code-driven cat motion), `Objects/` (pickups, interactables, extraction), `UI/` (HUD, menus, cutscene, billboards), `Level/Spawning/` (spawners that read point containers), `Level/Generation/` (procedural level), `Level/Generation/Furnishing/`, `Level/Generation/Editor/` (its Inspector and preview) `Debug/` (runtime debug tools), `Showcase/` (the showcase scene) and `Showcase/Editor/` (its builder). Put new scripts in the matching folder, and move existing ones inside Unity (or together with their `.meta`) so the GUIDs survive.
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
- **Regular cats:** if a cat is chasing the player and the player hides under a desk, the cat attacks the desk (scratching) until it breaks. This is slow, so the player has time to slip out the far side. When the desk breaks with the player still under it, the player **survives**: the cat is startled for a moment (`breakRecoverTime`), then chases, so the player gets a head start to run. (Decided 2026-12-07: a break is not a catch for regular cats.)
- **Boss:** when the boss's smell leads it to a desk the player is under, it destroys the desk in **one slam**, whatever the desk's HP. If the player is still under it, they're caught and the game is lost instantly. The slam always gets a warning first:
  1. **Suspicion:** the boss stops at the desk and sniffs hard. Its icon changes from the nose to "!" and a low growl plays. This is the cue to get out.
  2. **Wind-up:** it rears up and jumps, which is the last chance to slip out.
  3. **Slam:** camera shake, crack sound, dust, and the desk is destroyed.
  If the player escapes during the warning, the boss still slams and destroys the desk, then goes to Sniff and keeps tracking the scent.
- **Tuning values** (desk HP, regular cat damage rate, boss warning and wind-up durations) are untested starting values. Expose them in the Inspector.

**Design vs. current code** (as of 2026-12-07)
- The escape phase, boss spawn, boss states, scent trail, lives and desks (HP, scratching, boss slam) are built (see Architecture). Still missing:
  - No audio clips, music source or HUD objects are assigned yet: `EscapePhase` (stinger, escape music, `livesHud`/`bossWarningHud`), `BossCatAI` (roar, sniff, catch, growl, slam clips) and `Desk` (hit, break clips) skip whatever is empty. There is no lives HUD yet.
  - Desk damage art is procedural: generated crack textures on the top and underside, a darker tint, and built-in splinters and dust on break. `Desk.damageStages` and `breakEffectPrefab` take authored art when it exists.
  - Cat animation is procedural except the regular cat's walk clip (see Cat animation). The boss's bones and skin weights are generated by a tool, because its model has none.
  - The boss uses the `Cat` NavMesh agent type (the only one baked), so its paths are planned for a 0.3 m radius. Its body is about 0.9 m to each side, so it still clips into walls and corners.
  - The pause, win and game over screens (`GameMenus` prefab) are working mock-ups: their art slots hold placeholders until real art is dropped in (see UI).

## Working with the project

- There is no CLI build or test workflow. Code compiles when the Unity Editor regains focus or refreshes.
- The **unity-mcp** server is connected. Use `Unity_GetConsoleLogs` to check compile errors after editing scripts, and `Unity_RunCommand` to inspect or modify scenes and objects in the Editor.
- Batch build, if ever needed: `"C:/Program Files/Unity/Hub/Editor/6000.4.10f1/Editor/Unity.exe" -batchmode -quit -projectPath . -buildWindows64Player <out.exe>`. This fails while the Editor has the project open.

## Scene flow

`Main Menu` → `Cutscene` → `Level` (the enabled scenes in Build Settings).

- `MainMenuManager` loads the hardcoded scene name `"Cutscene"`.
- `CutsceneManager` (in `CutsceneSlides.cs`) loads the scene named in its `nextSceneName` inspector field.
- `Level_Im.unity` is a working or alternate copy of the level and is disabled in the build.
- `Showcase.unity` is a development scene (see Showcase scene) and is not in Build Settings.

Renaming a scene breaks these string references.

## Architecture

**Input**
- `InputHandler` reads the project-wide actions (`InputSystem.actions`, defined in `Assets/InputSystem_Actions.inputactions`) by name: `Move`, `Look`, `Jump`, `Sprint`, `Mask`.
- It forwards these to `PlayerController.Move/Look/Jump` and `PlayerMask.SetMaskActive`. The mask is held, not toggled: `started` begins putting it on and `canceled` takes it off. The wear delay is `PlayerMask.wearTime`, not the binding's Hold interaction.
- `PlayerInteractor` separately reads the `Interact` action.
- Adding a new action means adding it to the `.inputactions` asset with the exact name the code looks up.

**Player** (the `Player` child of `PlayerPrefab`, which has `PlayerController`, `CharacterController`, `PlayerMask`, `PlayerInventory`, `PlayerInteractor`, `PlayerLives`, `ScentTrail`, and `MaskFilter`)
- `PlayerController` handles CharacterController movement, gravity, stamina for sprinting, sprint FOV, and head bob.
- It uses the `CharacterController` on its own GameObject and the `playerCamera` assigned in the prefab (falling back to a child camera), so extra cameras in the scene, such as a minimap or cutscene camera, don't affect it.
- `PlayerInteractor` raycasts from `Camera.main` along `interactableLayer` and calls `IInteractable.Interact(PlayerInventory)`. `BigCheese` and `SmallCheese` implement this interface. New pickups should implement `IInteractable` and sit on the interactable layer.
- `PickupHighlight` (on the `SmallCheese` and `BigCheese` prefabs; the Big Cheese's values are scaled up for its 2x size) makes a pickup easy to spot: it spins, floats and glows.
  - **Glow:** pulsing emission through a MaterialPropertyBlock, on `Cheese_Glow`, a copy of the shared ingredients material with Emission on, used by both cheeses. Plus a camera-facing additive halo (`PickupGlowHalo`) and a small shadowless point light, both created at runtime.
  - **Motion:** it moves the whole root, collider included (it adds a kinematic Rigidbody), as an offset on top of the current position. Anything that moves a pickup and then measures it should call `ClearOffset()` first.
- `PlayerInventory` raises `OnInventoryChanged(int smallCount, bool hasBigCheese)`, and the UI subscribes to it.
- `PlayerMask.IsMasked` is the core stealth state. It swaps between the `unmaskedModel` and `maskedModel` GameObjects. `SetMaskActive(true)` only starts putting the mask on: `WearProgress` runs 0 to 1 over `wearTime` (0.4 s) and `IsMasked` turns true at 1, so cats still see an unmasked player until then. Taking it off ends `IsMasked` at once; `removeTime` is only the sack sliding away.
- `PlayerLives`: `TryCatch()` (regular cats) costs a life and respawns the player; `TryCatchFatal()` (boss) ends the run. Both raise `OnCaught`; 0 lives or a fatal catch raises `OnGameOver` (`CaughtByBoss` tells which). It reloads the scene on game over only while `AutoReloadOnGameOver` is on; `GameMenuController` turns it off.
- `ScentTrail` drops scent points while the player has the Big Cheese. `GetNextTarget` tells a tracker where to walk next; the player's own position always counts as fresh scent.
- `PlayerController.ShakeCamera(degrees, seconds)` shakes the view (used by the alarm).
- Player input works only while `ControlEnabled`: `SetControlEnabled` is the gameplay switch (catches, win), and screens that take input (menus, the debug overlay) call `SetControlBlocked(this, bool)` instead, so each lifts only its own block. Don't save and restore `ControlEnabled` from a screen.
- `PlayerSight` (static) answers "can the player see this point/object?" from the player camera, for despawning cats and placing the boss.

**Cats.** Each cat combines a `VisionSensor` with an AI script and a movement script.
- `VisionSensor.CanSeeTarget()` uses an overlap sphere on `targetMask`, then a view-angle check, then a raycast against `obstacleMask`. It runs every frame for each cat. It also notices a target within `awarenessRadius` on any side except a blind arc behind the cat (`awarenessBlindAngle`); walls block this, and so does hiding under a desk. `TargetIsClose` says the target is in that circle. The radius is 2.5 m on the regular cat and 0 (off) on the boss.
- `CatPatrol` moves a cat with a `NavMeshAgent` (`MoveTo`, `Stop`, `HasArrived`, `PathIsPartial`) and patrols when `IsPatrolling`: Territory mode wanders between nearby `PatrolNetwork` waypoints, Route mode walks `patrolPoints`. `IsWalking` follows the agent's velocity.
- `RegularCatAI` works with `CatPatrol`. States: Idle (patrol), Confused, Chasing, Searching, Catching, Fleeing, AttackingDesk.
  - If the player is unmasked and in view for `unmaskedDetectionDelay` seconds, the cat chases. The awareness circle counts as in view for every rule here, and detection there is `closeDetectionMultiplier` times faster.
  - Taking the mask off while in view causes an instant chase.
  - Being seen while masked adds a strike and makes the cat Confused, which pauses the patrol. Reaching `maxStrikes` triggers a chase.
  - Losing sight turns a chase into a search; reaching the player is a catch (`PlayerLives.TryCatch`).
  - Seeing the player duck under a desk during a chase starts AttackingDesk: walk to the desk side nearest the player and `Desk.Damage(scratchDamage)` every `scratchInterval`. When the desk breaks (whoever broke it), the cat stands startled for `breakRecoverTime`, then chases if it sees the player or searches; the break itself never costs a life. Seeing the player slip out resumes the chase; if the cat didn't see them leave, it keeps scratching, then searches.
  - `LeaveLevel(...)` (escape phase): removed at once if the player can't see it, otherwise it runs away and is removed once out of sight.
- `BossCatAI` uses `CatPatrol` only as a mover (its patrol stays off). States: Roar → Chase (hunts the player's real position for `huntDuration`) → Sniff → Patrol → Track, plus Catch.
  - Mask rules (in Sniff/Patrol/Track): seen unmasked or putting the mask on in view = instant chase. Masked in view = it stops and stares while suspicion builds (slower if the player is frozen), then chases.
  - Chase → lost sight → walks to the last seen spot → Sniff → Patrol (wander near that spot) → Track (follows `ScentTrail`, slower than the player) → reached the player's position unseen → Sniff.
  - Catch happens from Chase, or from a desk slam with the player still under the desk, and calls `PlayerLives.TryCatchFatal()`.
  - Desk slam: in Chase (knows where the player is) or Track, a player under a desk within `slamRange` starts DeskGrowl (`slamWarningDuration`) → DeskWindUp (`slamWindUpDuration`) → DeskSlam (`Desk.Break()`, camera shake) → Sniff. It commits once started: no detection during the warning.
  - Icons: `chaseIcon` (Roar/Chase/Catch and the desk slam states), `suspicionIcon` (suspicion > 0), `noseIcon` (Sniff/Track). All use `Billboard`.
- Neither cat can catch a player who is under a desk directly (`TryCatchPlayer` checks `Desk.Under`); they have to break it.

**Cat animation** (`AI/Animation/`)
- `RegularCatAnimator` and `BossCatAnimator` (on the prefab roots, base class `CatAnimator`) only read the AI. In `LateUpdate`, after the Animator, they pick a motion for the current state, blend into it and pose the bones.
- The motions are static functions of time in `RegularCatPoses` and `BossCatPoses`. Each returns a `CatPose` (plain numbers; its header documents the conventions). To change how something looks, edit the pose function.
- `CatRig` puts a `CatPose` on the bones: leg IK with planted feet, arm directions, spine, head, tail, squash. It finds bones by Mixamo name (`mixamorig:Hips`...), always starts from the rest pose, and skips bones that don't exist (the regular cat has no tail bones, so its tail only follows the hips).
- Steps follow the distance covered (`runStride`, `walkStride`), so feet don't slide when speeds change.
- The regular cat's walk is the authored clip: `CatPose.clipWeight` lets the Animator through, and the `WalkSpeed` parameter matches the clip to the ground speed. The controller's Idle state is that same clip held still. Because the bones are overwritten every frame, a new clip only shows if its motion returns a pose with `clipWeight` 1.
- Hits line up with the AI: a scratch lands when `RegularCatAI.ScratchProgress` wraps to 0, and the boss lands from its wind-up on the frame the desk breaks. The poses read the AI's own durations.
- `CatAnimator.Paused` holds the pose (the debug overlay's freeze).
- `CatAnimator.PreviewMode` plays motions without a running AI (the showcase): the state comes from `RegularCatAnimator.PreviewMotion` or `BossCatAnimator.PreviewState`/`PreviewStaring`/`PreviewSuspicion`, the ground speed from `PreviewSpeed`, the look-at from `PreviewLookTarget`. `RestartMotion()` replays the current motion. A new motion or boss state also needs an entry in `ShowcaseAnimation.MotionsFor`.
- **Boss rig:** `Tools > Cats > Rebuild Boss Rig` (`BossRigBuilder`) computes skin weights for `CatBoss_001_SM.fbx`, saves `CatBoss_001_Rigged.asset` and swaps it into `Boss.prefab`. Rerun it after the boss model is re-exported.

**Desks** (`Objects/Desk.cs`, on the `TableA_001_SM` prefab, so every TableA in all three level scenes has it)
- In `Start` it measures its footprint from its colliders in a yaw-only frame (the model is imported rotated -90 on X and scaled x100), then creates an unscaled sibling `<name> (Desk FX)` holding a carving `NavMeshObstacle` and the crack overlay quads. The carve keeps every cat out from under the desk (the baked NavMesh does run under it: the Cat agent is only 0.9 m tall).
- `Desk.Under(position)` returns the intact desk a position (the player's feet) is under, with the footprint shrunk by `hideInset`. `Break()` records in `BrokeOnPlayer` whether the player was under it, using the more generous `Covers` (footprint grown by `crushMargin`). Only the boss slam uses it (a slam on the player is a fatal catch). `FlatDistanceTo`, `ClosestEdgePoint` and `FloorCenter` help the cats approach it.
- `Damage(amount)`: permanent HP loss, cracks (`crackMaterial`, a Sprites/Default material, with a generated texture), a darker tint, a small shake, and a camera shake for a player under it. `Break()`: removes the props resting on its top (pickups such as cheese drop to the floor instead, measured by their colliders after `PickupHighlight.ClearOffset`), spawns splinters and dust, and destroys the desk and its FX sibling. The carve goes with it, so the floor opens up for cats.
- Debug teleports must not use `DebugOverlay.TeleportPlayerNear` to get under a desk: with the NavMesh carved out, its floor search lands on the desk top. Use `DebugOverlay.HidePlayerUnder`. The Game flow section also opens the pause, win and game over screens directly (`GameMenuController.Instance`).

**Level setup**
- `PlayerSpawnManager` (in `PlayerSpawner.cs`), `CheeseSpawner`, and `ExitSpawner` each pick random children of an assigned container Transform as spawn points.
- `PlayerSpawnManager` disables the CharacterController before teleporting the player and re-enables it afterwards.
- `ExtractionPoint` is a trigger: the player wins when they enter it while holding the Big Cheese. It stops the boss and raises the static `ExtractionPoint.OnEscaped` once.
- `EscapePhase` (on the `Spawner` object in all three level scenes) starts phase 2 from `PlayerInventory.OnInventoryChanged`: alarm, screen shake, music swap, regular cats leave, HUD swap, then `BossSpawner.Spawn` after `bossSpawnDelay`.
- `BossSpawner` picks the boss spot from `PatrolNetwork` waypoints plus random NavMesh points: inside the walking-distance band, out of the player's sight, at least `minExitDistance` from the exit. If nothing passes, it relaxes the band first, then the exit rule, then visibility. No boss is placed in the scenes; it only exists after the pickup.

**Procedural level** (`Level_Proc.unity`, `Level/Generation/`)
- `LevelGenerator` is the only MonoBehaviour in the pipeline. It holds the settings (grouped as `layoutSettings`, `geometrySettings`, `populationSettings`) and runs the steps in `Awake` with `[DefaultExecutionOrder(-100)]`, before the spawners read their containers.
- The steps are plain C# classes: `LayoutPlanner` (rooms, links, A* hallways and doorways into a `LevelLayout`) → `LevelGeometryBuilder` (tiles, `Hall_*` pieces, columns, lights) → `KeyRooms` (start / exit / cheese rooms) → `RoomFurnisher` (furniture per room, plus `IngredientDecorator`) → `LevelPopulator` (spawn points, patrol waypoints, cat spawns) → NavMesh bake.
- `LevelLayout` is pure data. Only `LayoutPlanner` writes it; every other step only reads it.
- `LevelGenerator.PlanLayout(seed)` returns the layout and key rooms without building anything. `Generate()` builds exactly that layout, and the editor preview draws it, so keep both on this one function.
- `Level/Generation/Editor/` is the designer Inspector (UI Toolkit): live map (`LevelMapElement`), Scene view overlay with grid resize handles (`LevelSceneOverlay`), setting checks, and a 100-seed test (`LevelSeedTest`). `LevelPreview` holds the shown seed and replans when a layout setting changes. New `LevelGenerator` fields show up in its foldout by themselves.
- `cellSize` must match the 2.5 m tile and `Hall_*` prefabs. Resize a level with the grid or room sizes, not the cell size.
- Clear a level built in the Editor before saving `Level_Proc`, or it is saved into the scene file.
- `RoomFurnisher` is a separate component and never sees the grid: it gets one `Request` per room and returns that room's free, reachable floor spots.
- One `System.Random` from the seed drives everything except ingredients, which use their own stream. Changing ingredient settings never moves furniture, spawns or cats. Changing anything else reshuffles everything that is generated after it.

**Debug tools** (`Debug/`)
- `DebugOverlay` creates itself after the first scene loads, in the Editor and development builds only, and survives scene loads. Nothing is placed in a scene.
- Keys: **F1** (or backquote) opens the panel (status, cheats, game flow, teleports, cat/boss controls, desks, time scale, scene loading), **F2** toggles the free camera (`DebugFreeCamera`), **F3** toggles the world overlay (vision cones and awareness circles, cat states, NavMesh paths, scent trail, Big Cheese/exit markers).
- While the panel or free camera is open, the player's control is blocked (`SetControlBlocked`). Actions that move the player (Go to, Hide under it) close the panel so the player can move right away. The free camera takes the `MainCamera` tag and switches the player camera off until it's released.
- Cheats are static flags in `DebugCheats`, read by the gameplay code: `GodMode` (`PlayerLives.CanBeCaught`, `BossCatAI.TryCatchPlayer`), `Invisible` (`VisionSensor.CanSeeTarget`), `InfiniteMask` (`MaskMeterController`), `InfiniteStamina` (`PlayerController`). Debug-only entry points: `PlayerLives.DebugSetLives`, `BossCatAI.DebugForceState`, `BossCatAI.DebugSlamDesk`, `RegularCatAI.DebugForceChase`, `RegularCatAI.DebugAttackDesk`, `DebugOverlay.HidePlayerUnder`. The Game flow section also opens the pause, win and game over screens directly (`GameMenuController.Instance`).
- Testing from the unity-mcp server: with the Editor in the background, play mode doesn't advance (the project's Run In Background is off). Set `Application.runInBackground = true` at runtime in the play session (it doesn't touch Project Settings), then drive and log the test from an `EditorApplication.update` callback and read the result with `Unity_GetConsoleLogs`.
- When adding a game state or mechanic, add its control to the overlay too.

**Showcase scene** (`Assets/Scenes/Showcase.unity`, `Showcase/`)
- One room with every prefab on display, plus a material gallery and a shadow test set, for checking animation, models, lighting and shaders. Open it and press Play.
- **The scene is generated.** `Tools > Showcase > Build Showcase Scene` (`ShowcaseSceneBuilder`) rebuilds it from `Assets/Prefab` and overwrites hand edits. Rerun it after adding a prefab; `Categorize` picks its zone. `ShowcaseSceneBuilder.BuildInBackground()` does the same without touching the open scenes. Generated materials go in `Assets/Scenes/Showcase Assets/`.
- `ShowcaseController` runs it and builds the panel in code with `ShowcaseUI` (uGUI): Inspect, Animation, Lighting & shadows, Rendering & materials, Scene & help. Keys: H panel, F focus, O overview, Left/Right previous/next.
- Each item is a `ShowcaseExhibit`. `MakeInert` switches off AI, patrol, agent and vision, so cats only animate; `ShowcaseAnimation` drives them and shows the icon the AI would. Any new cat component that needs a level has to be switched off there too.
- `ShowcaseGraphics` edits the real URP assets, so it snapshots them first and restores them in `OnDestroy`. Add any new render setting to both the snapshot and `Restore()`, or play mode will change the project.
- `ShowcaseCamera` pulls in front of obstacles, except the focused exhibit (`FocusRoot`) and the ceiling (`ignoreColliders`). The controller hides the roof, but keeps its shadow, while the camera is above it.

**UI**
- `CheeseUIController` subscribes to `PlayerInventory.OnInventoryChanged`.
- `MaskMeterController` owns the mask durability. It drains the meter from the moment the mask starts going on (`PlayerMask.IsWanted`, in step with the wearing animation) until it is let go, regenerates it otherwise, and calls `PlayerMask.RemoveMask()` when the meter is empty.
- `MaskFilter` (on the `Player` object) is the first-person view from inside the mask: a burlap cat-face sack with two small eye holes and stitches, after the mask in the main menu art. It builds its own overlay canvas at runtime (sorting order -10, behind the HUD), follows `PlayerMask.WearProgress`, and adds sway, a settle bounce and breathing. It hides while the player camera is off (debug free camera). The look (eye size, gap and tilt, cloth and stitch colours, optional cloth texture) is the `MaskSack` material and shader in `Assets/Material/Mask/`.
- `UIManager` is a thin facade that wraps these two controllers.
- `Billboard` (in `BillBoard.cs`) turns world-space icons, such as the cats' question-mark and chase icons, to face the camera.
- `GameMenuController` is on the `GameMenus` prefab (`Assets/Prefab/UI/`, its own overlay canvas, sorting order 50, 1920 x 1080 reference), placed in all three level scenes.
  - **Pause:** Esc, P or gamepad Start. Resume, Restart, Main Menu, Quit.
  - **Win:** opens on `ExtractionPoint.OnEscaped`. Shows cheese, time and lives.
  - **Game over:** opens on `PlayerLives.OnGameOver` after `gameOverDelay`. Shows the reason, cheese and time.
  - Every screen sets `timeScale` to 0, takes player control, shows the cursor and runs on unscaled time. Restart uses `PlayerLives.ReloadScene`; Main Menu loads `mainMenuScene` ("Main Menu").
  - The three screens are inactive in the prefab: turn one on to edit it. The controller hides them at runtime.
- `UIAssetSlot` marks an Image as a place for real art. While its sprite is empty (or the built-in placeholder), it shows `placeholderColor` and turns on `showWhenEmpty` (a size label, or fallback title text). Once a sprite is assigned it draws the art in `artColor` (9-sliced if `nineSlice`). Slots are named `... (slot)` in the hierarchy.
- `UIButtonPop` scales a button on hover, select and press, on unscaled time.
- The CuteRoti TMP font has a static atlas with no `/` glyph: counts are written "3 of 6".

## Gotchas

- Several class names don't match their file names: `CutsceneManager` is in `CutsceneSlides.cs`, `PlayerSpawnManager` is in `PlayerSpawner.cs`, and `Billboard` is in `BillBoard.cs`. Unity expects a MonoBehaviour's class name to match its file name. If you fix a mismatch, rename the file and the class together, keep the `.meta` file (it holds the GUID), and check in the Editor that the components in the scene still resolve.
- `CameraController.cs` is an empty stub.
- Mixed indentation: most files use tabs, and some (`CatPatrol`, `RegularCatAI`, the UI scripts) use 4 spaces. Match the file you're editing.
