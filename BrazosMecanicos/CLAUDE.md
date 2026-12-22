# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Unity 6 (`6000.4.9f1`, URP, new Input System) university assignment for *Simulació Física* (ENTI-UB): animate Dr. Octopus's mechanical arms with **inverse kinematics solved by gradient descent** so that they track, reach and grab a randomly moving Spider-Man. The brief is `AA2_Enunciado.pdf` (in Catalan). Deliverables include written documentation describing every method and the design decisions, so code comments and docs are written in Spanish (some older files are in Catalan). Keep that language when editing comments.

The git repo root is the parent folder; the Unity project is `BrazosMecanicos/`. Branch flow: `feature/*` → `develop` → `main`.

## Building / checking compilation

There are no tests or linters. Unity compiles on focus; to check compilation from the CLI without opening the editor, call Unity's bundled Roslyn against the references in the generated `Assembly-CSharp.csproj`. Compile `Assets/**/*.cs` (excluding `Editor` folders) rather than the csproj's `<Compile>` list, which goes stale when files are added or removed outside Unity:

```powershell
$ed = "C:\Program Files\Unity\Hub\Editor\6000.4.9f1\Editor\Data"
$x = [xml](Get-Content Assembly-CSharp.csproj)
$rsp = @("-nologo","-target:library","-nostdlib+","-noconfig","-langversion:9.0","-out:$env:TEMP\check.dll",
         "-define:$($x.Project.PropertyGroup.DefineConstants | Select-Object -First 1)")
$rsp += $x.Project.ItemGroup.Reference.HintPath | Where-Object { $_ } | ForEach-Object { "-reference:`"$_`"" }
$rsp += Get-ChildItem Assets -Recurse -Filter *.cs | Where-Object FullName -notmatch '\\Editor\\' | ForEach-Object { "`"$($_.FullName)`"" }
Set-Content "$env:TEMP\check.rsp" $rsp -Encoding utf8
& "$ed\NetCoreRuntime\dotnet.exe" "$ed\DotNetSdkRoslyn\csc.dll" "@$env:TEMP\check.rsp" | Select-String error
```

## Core rule: no Unity math in the calculations

The assignment forbids using Unity's math/physics for the simulation. All computation uses the project's own library in `Assets/Project/Scripts/Math` (`MyVector3`, `MyVector2`, `MyQuaternion`, `MyMath`, `Interpolation.SLERP`, `Rotation3D`). Unity types are allowed only for:
- Inspector-facing fields (some `Vector3` fields such as offsets),
- reading and writing `Transform`s, which must go through `Bridge/UnityBridge.cs` (`t.Pos()`, `t.SetPos()`, `t.Rot()`, `t.SetRot()`, `GetPositions/SetPositions`, `ToMy()/ToUnity()`).

Gotchas in the library:
- `MyQuaternion(w, x, y, z)`: the scalar comes **first** (Unity's order is `x, y, z, w`). `UnityBridge` reorders.
- Every angle API works in **radians**. Inspector values are usually in degrees and converted with `MyMath.Deg2Rad` at the point of use.
- `q * q` and `q * v` operators exist on `MyQuaternion` and are used heavily.
- `Hinge2d(maxAngle, minAngle)` takes the **max first**.
- `Interpolation.SLERP(..., shortestPath)` defaults to `false` on purpose (FK1 needs >180° turns). Pass `true` when only the final orientation matters.

## Architecture

Layering: `Math` → `Bridge` → `AnimationMethods` (`FK`, `Hinge2d`) → `AA2/*` and `Spiderman/*`.

**Standalone course exercises.** Each is a self-contained MonoBehaviour on hand-placed joint Transforms; none of them are used by the main game: `FK1.cs` (FK + SLERP), `AA2/CCD/CCD.cs`, `AA2/CCD/Constraints/CCD_Constraints.cs` (swing-twist limits measured against accumulated `linkRotations`), `AA2/FABRIK/Fabrik.cs` (two end effectors joined through a sub-base) and `FABRIK/Leaf/FabrikLeaf.cs` (the effector is the joint closest to the target).

**Main game: Dr. Octopus.** Most components are **added at runtime**, so they don't appear in scene files; don't conclude a script is unused just because its GUID isn't in a `.unity` file. Before deleting anything, also grep for `AddComponent<` and `GetComponent<`.
- `DocOck/DocOckModelSetup` (in the scene) scans the FBX for arm roots. A node counts as an arm root when its first child starts a chain of at least `minBonesPerArm` bones named `Bone…`. The 2 arms with the lowest tips become **legs**, the rest **grab arms**. It builds a `BodyFrame`, and on each arm it adds `TentacleArm`, plus a `ModelGripper` matched to the nearest `pince*` node, plus a `GrabArmController` on the grab arms.
- `Tentacles/TentacleArm/TentacleArm` is the per-arm IK facade. It samples `controlSegments` control points from the long bone chain into a `TentacleChain`, whose FK is parameterised by joint angles plus a telescopic `telescopeFactor`. `GradientIKSolver` (Adam optimiser; costs for tip distance, smoothness, rest pose, floor, tip orientation; joint limits; telescope) updates those angles. Controllers call `Step(goal, dt)` **once per frame**. `LateUpdate` recomputes FK and `TentacleBoneMapping` spreads the control-chain pose back onto every model bone. Per-role tuning lives in `TentacleArmSettings.Grab()` / `.Leg()`.
- Grab arms: `GrabArmController` drives a `GrabStateMachine` and uses a `TargetTracker` (smoothed and predicted goal) and an `IGripper` (`ModelGripper` / `ModelFingerRig`, with finger limits from `Hinge2d`) to close around the `Grabbable`.
- Legs and locomotion: `DocOck/DocOckController` (`[DefaultExecutionOrder(-50)]`, so it runs before the gripper controllers) moves the body from WASD/Shift/Q/E (`PlayerInput`, new Input System) relative to `DocOckCamera`. It schedules footsteps with `LegStepper` and calls `Step` on the leg arms.

**Spider-Man.** `Spiderman/SpidermanMovement` is a random state machine (`Idle/Run/Jump/Swing/Fall`) with its own integration and box collisions against the floor, ceiling and `platforms`, all computed with the My* library. Its GameObject carries the `Grabbable` that the grab arms target. `SpidermanAnimator` handles its visuals.

**Scenes** (`Assets/Project/Scenes`): `MainScene` is the final scene; `SampleScene` is the one listed in Build Settings; `SpidermanTest` is for Spider-Man movement on its own.
