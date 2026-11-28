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
                    alignment = TextAnchor.MiddleRight,
                    fontStyle = FontStyle.Bold,
                };
                s_TagStyle.normal.textColor = new Color(1f, 0.55f, 0.1f);
            }

            // Unity draws its own row icons (visibility/pickable toggles) after this callback and
            // overwrites anything drawn in roughly the last ~35px, so sit just to the left of that.
            Rect tagRect = new Rect(selectionRect.xMax - 56, selectionRect.y, 20, selectionRect.height);
            GUI.Label(tagRect, new GUIContent("RT", "Enabled raycastTarget without an event handler (RT Checker)"), s_TagStyle);
        }
    }
}
#endif
