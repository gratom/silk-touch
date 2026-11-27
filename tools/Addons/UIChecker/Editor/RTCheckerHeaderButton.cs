#if UNITY_EDITOR && UI_TMP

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

        // finishedDefaultHeaderGUI only passes the Editor, not a Rect — grab the header's
        // layout rect via GetLastRect() right after it was drawn, in the same OnGUI pass.
        private static void OnHeaderGUI(Editor editor)
        {
            GameObject[] targets = editor.targets.OfType<GameObject>().ToArray();
            if (targets.Length == 0 || !targets.Any(RaycastTargetChecker.HasAnyRaycastIssueInChildren))
            {
                return;
            }

            Rect headerRect = GUILayoutUtility.GetLastRect();

            // Approximate slot to the left of the Tag field, on the second header row.
            // Nudge x/y here if it doesn't line up with your Editor skin/version.
            Rect buttonRect = new Rect(headerRect.x + 10, headerRect.yMax -48, 22, 14);

            if (GUI.Button(buttonRect, s_ButtonContent, EditorStyles.miniButton))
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
