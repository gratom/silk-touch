#if UNITY_EDITOR && UI_TMP

using UnityEditor;
using UnityEngine;

namespace SilkTouch.Tools.UIChecker
{
    [InitializeOnLoad]
    public static class RTCheckerHierarchyIcon
    {
        private static GUIStyle s_TagStyle;

        static RTCheckerHierarchyIcon()
        {
#if UNITY_6000_0_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnHierarchyGUI;
#else
            EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyGUI;
#endif
        }

#if UNITY_6000_0_OR_NEWER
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

            Rect tagRect = new Rect(selectionRect.xMax - 20, selectionRect.y, 18, selectionRect.height);
            GUI.Label(tagRect, new GUIContent("RT", "Enabled raycastTarget without an event handler (RT Checker)"), s_TagStyle);
        }
    }
}
#endif
