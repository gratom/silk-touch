#if UNITY_EDITOR && UI_TMP
using UnityEngine;
using UnityEditor;

namespace SilkTouch.UI
{
    [InitializeOnLoad]
    public static class UIManagerWindowCreator
    {
        static UIManagerWindowCreator()
        {
#if UNITY_6000_6_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnHierarchyGUI;
#else
            EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyGUI;
#endif
        }

        private static void OnHierarchyGUI(
#if UNITY_6000_6_OR_NEWER
            EntityId entityID
#else
            int instanceID
#endif
            , Rect selectionRect)
        {
            Event currentEvent = Event.current;

            if (currentEvent.type == EventType.DragUpdated || currentEvent.type == EventType.DragPerform)
            {
                if (selectionRect.Contains(currentEvent.mousePosition))
                {
#if UNITY_6000_6_OR_NEWER
                    GameObject targetGO = EditorUtility.EntityIdToObject(entityID) as GameObject;
#else
                    GameObject targetGO = EditorUtility.InstanceIDToObject(instanceID) as GameObject;
#endif
                    if (targetGO != null && targetGO.GetComponent<UIManager>() != null && ContainsBaseWindowScript())
                    {
                        ProcessDrag(currentEvent, targetGO);
                    }
                }
            }
        }

        private static bool ContainsBaseWindowScript()
        {
            if (DragAndDrop.objectReferences.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
            {
                if (DragAndDrop.objectReferences[i] is MonoScript script)
                {
                    System.Type scriptType = script.GetClass();

                    if (UIManagerEditorTools.IsWindowType(scriptType))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ProcessDrag(Event currentEvent, GameObject targetGO)
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Link;

            if (currentEvent.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();

                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    if (DragAndDrop.objectReferences[i] is MonoScript script)
                    {
                        System.Type scriptType = script.GetClass();
                        if (UIManagerEditorTools.IsWindowType(scriptType))
                        {
                            TryAddNewWindow(targetGO, script);
                        }
                    }
                }

                currentEvent.Use();
            }
        }

        private static void TryAddNewWindow(GameObject targetGo, MonoScript script)
        {
            UIManager uiManager = targetGo.GetComponent<UIManager>();
            if (uiManager == null)
            {
                Debug.LogError("Can not add script to UIManager, not found UIManager by some reason");
                return;
            }

            System.Type scriptType = script.GetClass();
            if (!UIManagerEditorTools.IsWindowType(scriptType))
            {
                Debug.LogError($"Can not add script {script.name} to UIManager, it is not a window type");
                return;
            }

            UIManagerEditorTools.CreateWindow(uiManager, scriptType);
        }
    }
}
#endif