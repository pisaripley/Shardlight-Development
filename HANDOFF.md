# Shardlight handoff | 2026-12-17

Unity 6000.3.25f1. This is the working checkout. The parent folder contains work/Quest, an isolated automated test copy, NOT the source project. Preserve local work and Unity .meta files. Do not reset, clean, overwrite or pull over the changes. The project owner wants low usage, concise updates and minimal unrelated work. No APK rebuild or headset verification this turn.

## Player and project

VR class final project and showcase video. Quest bare hands, no controllers. Preserve WASD, mouse and keyboard in VR. Interact via E or right thumb to middle finger pinch, using gaze. The project owner wants substantial puzzles, no automatic solutions, exact waypoints or guiding trails. Provide separate spoiler guides. The prologue and Ancient Ruins are the same castle a century apart. Chapter order is Prologue Castle, Mountain Pass (Warmth), Forest (Sight), Ancient Ruins (Echo), Climax Ancient Ruins (Beacon).

## Current work

- Read Ancient-Ruins-Playtest.md for all coordinates, solutions and reset behavior. The visible editor was on Ancient Ruins. Reload the changed scene from disk if Unity prompts, taking care with unsaved user changes. The puzzles are built at Play time.
- Assets/UIandDetectionSystem/EchoRuins.cs and .meta are new. The Ancient Ruins scene disables the golem prefab, rewrites Tomas and locks LocationDoor to echoes:gate. ShardMissions.cs now uses flags instead of survival and walking. Flag parsing must preserve colons, e.g. echoes:tomas. The three boards unlock the hall after Tomas. Mirrored Bells releases Echo. Existing chapter transition leads to the Beacon. LocationDoor.cs updates the locked hint. Story.cs isolates direct Forest and Ancient Ruins editor starts from real campaign slots. Starting through the menu uses actual saved progress.
- Previously ForestChimes.cs and ShardWorldLook.cs added 5 trials, actual crystal drops, tree sockets, NPC Rowan and atmosphere. ShardPickup.cs and ShardMissions.cs advance Sight to Ancient Ruins. Test verified. Preserve the clearances for trees and all targets. Forest cube press order from reset is 1, 1, 3, 3, 3, 5 from the front. Do not replace puzzles with easy fetch quests or more golems.
- Tests were scripted Unity Play Mode with simulated inputs and repositioning in the isolated copy. They cannot verify human navigation, rendering quality or Quest performance. The editor logs an unrelated UnityEditor.Search.SearchDatabase indexing exception. The D3D11 batch test works better than -nographics for Ancient Ruins.
- Latest test log in ../work/echo.log. Look for lines starting ECHO. No further changes requested until the project owner gives direction.
- Final result: all 42 controls were ray-selectable. Zero active guards. Tomas and the three solutions opened the gate. Wrong bells kept Echo hidden, the correct phrase released it, and the test reached Climax Ancient Ruins with Echo and chapter completion confirmed. Test scripts moved to ../work/echo-probe. No on-device Quest test. Unity-generated OpenXR serialization changes were left local.
