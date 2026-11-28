#if UNITY_EDITOR && UI_TMP

using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilkTouch.Tools.UIChecker
{
    [InitializeOnLoad]
    public static class RTCheckerHeaderButton
    {
        private static readonly GUIContent s_ButtonContent = new GUIContent("RT", "Disable all raycastTargets here (RT Checker)");

        static RTCheckerHeaderButton()
        {
            Editor.finishedDefaultHeaderGUI += OnHeaderGUI;
        }

        // finishedDefaultHeaderGUI is a shared event — TMPInspectorOverlay is also subscribed to
        // it and, for TMP_Text objects, draws real GUILayout content (Space + a 25px button) right
        // inside this same callback chain. Subscriber invocation order isn't guaranteed, and any
        // subscriber that adds real content shifts the GUILayout cursor for whoever runs after it.
        // Trying to reach backward into the already-drawn Tag/Layer row via a fixed pixel offset
        // from "the current cursor" is therefore inherently order-dependent (it only lined up for
        // TMP texts by coincidence). Appending our own real row — like TMPInspectorOverlay does —
        // sidesteps that entirely: it doesn't matter what ran before us or in what order.
        private static void OnHeaderGUI(Editor editor)
        {
            // Non-recursive: only show on the GameObject that is itself the offending Graphic
            // (e.g. the TMP Text), not on every ancestor container whose children happen to
            // have one (HasAnyRaycastIssueInChildren is recursive and lit up on the parent
            // Button too, which is wrong — the Button's own Image is already excluded via its
            // own event handler, it shouldn't inherit a warning from its child's issue).
            GameObject[] targets = editor.targets.OfType<GameObject>().ToArray();
            if (targets.Length != 1 || !targets.Any(RaycastTargetChecker.IsRaycastIssue))
            {
                return;
            }

            EditorGUILayout.Space(2);
            if (GUILayout.Button(s_ButtonContent, GUILayout.Height(16)))
            {
                foreach (GameObject go in targets)
                {
                    RaycastTargetChecker.DisableRaycastsIn(go);
                }
            }
        }
    }
}
#endif