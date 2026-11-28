#if UNITY_EDITOR && UI_TMP

using UnityEditor;
using UnityEngine;

namespace SilkTouch.Tools.UIChecker
{
    // This only covers the legacy per-row IMGUI hook, which works on the old Hierarchy renderer but
    // is a silent no-op under Unity 6.6's new Unity.Hierarchy-based window. The new-Hierarchy overlay
    // icon lives in RTCheckerHierarchyIconNew.cs.txt, generated on demand by
    // RTCheckerHierarchyModuleGate only while the optional "Hierarchy" built-in package is enabled —
    // see that file for why this couldn't just be a #if.
    [InitializeOnLoad]
    public static class RTCheckerHierarchyIcon
    {
        private static GUIStyle s_TagStyle;

        static RTCheckerHierarchyIcon()
        {
#if UNITY_6000_6_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnHierarchyGUI;
#else
            EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyGUI;
#endif
        }

#if UNITY_6000_6_OR_NEWER
        private static void OnHierarchyGUI(EntityId entityId, Rect selectionRect)
        {
            GameObject go = EditorUtility.EntityIdToObject(entityId) as GameObject;
            DrawTagIfNeeded(go, selectionRect);
        }
#else
        private static void OnHierarchyGUI(int instanceID, Rect selectionRect)
        {
            GameObject go = EditorUtility.InstanceIDToObject(instanceID) as GameObject;
            DrawTagIfNeeded(go, selectionRect);
        }
#endif

        private static void DrawTagIfNeeded(GameObject go, Rect selectionRect)
        {
            if (go == null || !RaycastTargetChecker.IsRaycastIssue(go))
            {
                return;
            }

            if (s_TagStyle == null)
            {
                s_TagStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                };
                s_TagStyle.normal.textColor = new Color(0.12f, 0.12f, 0.12f);
                s_TagStyle.hover.textColor = Color.black;
                s_TagStyle.active.textColor = Color.white;
            }

            // Old Hierarchy: the row rect runs to the window's right edge, where only the prefab
            // overrides arrow (~16px) lives. The Name label is already drawn when this callback runs,
            // so a transparent label here just mixes with long names — draw an opaque badge instead,
            // it covers the tail of the name cleanly.
            const float width = 22f;
            const float rightReserve = 18f;
            Rect tagRect = new Rect(selectionRect.xMax - rightReserve - width, selectionRect.y + 1,
                width, selectionRect.height - 2);

            bool hover = tagRect.Contains(Event.current.mousePosition);
            EditorGUI.DrawRect(tagRect, hover ? new Color(1f, 0.68f, 0.3f) : new Color(1f, 0.55f, 0.1f));

            // A real button (the old version was a GUI.Label, so clicks did nothing). It uses the
            // mouse event before the tree view handles it, so the row is not selected by the click.
            if (GUI.Button(tagRect, new GUIContent("RT", "Enabled raycastTarget without an event handler — click to disable (RT Checker)"), s_TagStyle))
            {
                RaycastTargetChecker.DisableRaycastsIn(go);
                EditorApplication.RepaintHierarchyWindow();
                GUIUtility.ExitGUI();
            }
        }
    }
}
#endif
