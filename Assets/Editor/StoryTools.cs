#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Tools > Shardlight > Story: drop story pieces where the Scene view is looking, already set up.
public static class StoryTools
{
    static GameObject Place(string name)
    {
        var go = new GameObject(name);
        var sv = SceneView.lastActiveSceneView;
        if (sv) go.transform.position = sv.pivot;
        Undo.RegisterCreatedObjectUndo(go, "Add " + name);
        Selection.activeGameObject = go;
        return go;
    }

    [MenuItem("Tools/Shardlight/Story/Add Story Beat")]
    static void Beat() { var b = Place("Story Beat").AddComponent<StoryBeat>(); b.line = "Keep the light, apprentice. Everything in Veyra depends on it."; }

    [MenuItem("Tools/Shardlight/Story/Add Checkpoint")]
    static void Cp() => Place("Checkpoint").AddComponent<Checkpoint>();

    [MenuItem("Tools/Shardlight/Story/Add Chapter Exit")]
    static void Exit()
    {
        var b = Place("Chapter Exit").AddComponent<StoryBeat>();
        b.line = ""; b.endChapter = true; b.radius = 3f;
    }

    [MenuItem("Tools/Shardlight/Story/Add Prologue Tutorial")]
    static void Prologue()
    {
        var t = Place("Prologue Tutorial").AddComponent<TutorialSequence>();
        t.sequenceId = "prologue_basics";
        t.steps = new List<TutorialSequence.Step>
        {
            new TutorialSequence.Step { id = "look_banner", goal = TutorialSequence.Goal.LookAt, seconds = 1f, objective = "", hint = "Welcome to the castle, apprentice. Look up at the {golden banner}." },
            new TutorialSequence.Step { id = "walk_courtyard", goal = TutorialSequence.Goal.ReachPlace, radius = 2f, objective = "Walk to the courtyard", hint = "Walk to the {courtyard}. Comfort options are in Settings any time." },
            new TutorialSequence.Step { id = "grab_torch", goal = TutorialSequence.Goal.GrabObject, objective = "Pick up the torch", hint = "Anything glowing {gold} can be used. Reach out and grab the {torch}." },
            new TutorialSequence.Step { id = "light_brazier", goal = TutorialSequence.Goal.Signal, objective = "Light the brazier", hint = "Touch the torch to the {brazier}." },
            new TutorialSequence.Step { id = "take_bow", goal = TutorialSequence.Goal.HoldItem, itemKind = "bow", objective = "Take the bow from your satchel", hint = "Turn your {left wrist} toward you to open your satchel, and take out the {bow}." },
            new TutorialSequence.Step { id = "pray_shrine", goal = TutorialSequence.Goal.Pray, seconds = 2f, objective = "Pray at the shrine", hint = "Press your {palms together} at the shrine to pray. Prayer heals you and calms the golems." },
            new TutorialSequence.Step { id = "hide_drill", goal = TutorialSequence.Goal.StayHidden, radius = 2.5f, objective = "Reach the gate without being seen", hint = "Sentry drill! Reach the {gate} without the guardian seeing you. Its light shows where it looks. Getting caught just starts you over." },
        };
        EditorUtility.DisplayDialog("Prologue Tutorial", "Added 7 steps. Fill in each step's Target (banner, courtyard spot, torch, brazier, shrine, gate) and the drill's Reset Point.\n\nThe brazier step finishes when something calls TutorialSequence.Signal(\"light_brazier\"), e.g. the brazier's own script or a UnityEvent calling SignalStep.", "OK");
    }

    [MenuItem("Tools/Shardlight/Story/Reset Saved Progress")]
    static void ResetSave()
    {
        foreach (var k in new[] { "chapter", "shards", "flags", "cp.scene", "cp.x", "cp.y", "cp.z", "cp.yaw" }) PlayerPrefs.DeleteKey("story." + k);
        PlayerPrefs.Save();
        Debug.Log("Shardlight: story progress reset (chapters, shards, checkpoints, one-time beats and tutorials).");
    }
}
#endif
