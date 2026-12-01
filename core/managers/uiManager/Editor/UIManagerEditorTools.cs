#if UNITY_EDITOR && UI_TMP
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SilkTouch.UI
{
    /// <summary>
    /// Shared editor logic for UIManager: window type discovery, hierarchy scan,
    /// creation / linking of windows and dedup of the windowContainers list.
    /// Used by both the UIManager inspector and the hierarchy drag&drop hook.
    /// </summary>
    public static class UIManagerEditorTools
    {
        public const string WindowsFieldName = "windowContainers";
        public const string DefaultWindowFieldName = "defaultWindow";

        public enum WindowStatus
        {
            Missing,    // no direct child with this window type
            NotLinked,  // direct child exists, but it is not in windowContainers
            Linked      // direct child exists and is registered
        }

        public class WindowRow
        {
            public Type Type;
            public WindowStatus Status;
            public BaseWindow Window;     // first direct child of this type, if any
            public int ChildrenCount;     // direct children with this type (>1 is an error)
        }

        public enum GarbageKind
        {
            NullEntry,        // gray: empty slot in windowContainers
            ForeignEntry,     // gray: list entry that is not a child of this UIManager
            NestedWindow      // orange: BaseWindow found deeper than direct child level
        }

        public class GarbageItem
        {
            public GarbageKind Kind;
            public int ListIndex = -1;    // index in windowContainers, -1 if not in list
            public BaseWindow Window;
        }

        public class ScanResult
        {
            public readonly List<WindowRow> Rows = new List<WindowRow>();
            public readonly List<GarbageItem> Garbage = new List<GarbageItem>();
        }

        private static List<Type> cachedWindowTypes;

        /// <summary>All non-abstract BaseWindow subclasses, sorted by name. Rebuilt on domain reload.</summary>
        public static IReadOnlyList<Type> WindowTypes
        {
            get
            {
                if (cachedWindowTypes == null)
                {
                    cachedWindowTypes = TypeCache.GetTypesDerivedFrom<BaseWindow>()
                        .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition)
                        .OrderBy(t => t.Name)
                        .ToList();
                }
                return cachedWindowTypes;
            }
        }

        public static bool IsWindowType(Type type)
        {
            return type != null && !type.IsAbstract && type.IsSubclassOf(typeof(BaseWindow));
        }

        /// <summary>
        /// Windows can be created/linked only when the UIManager is opened in prefab mode
        /// (or is a plain non-prefab scene object). Prefab assets in Project view and
        /// prefab instances in scenes are read-only for this tool.
        /// </summary>
        public static bool CanEdit(UIManager manager)
        {
            if (manager == null)
            {
                return false;
            }

            GameObject go = manager.gameObject;
            if (PrefabStageUtility.GetPrefabStage(go) != null)
            {
                return true;
            }

            return !EditorUtility.IsPersistent(go) && !PrefabUtility.IsPartOfAnyPrefab(go);
        }

        public static void OpenPrefabFor(UIManager manager)
        {
            GameObject go = manager.gameObject;
            string path = EditorUtility.IsPersistent(go)
                ? AssetDatabase.GetAssetPath(go)
                : PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);

            if (!string.IsNullOrEmpty(path))
            {
                PrefabStageUtility.OpenPrefab(path);
            }
        }

        public static ScanResult Scan(UIManager manager)
        {
            ScanResult result = new ScanResult();
            Transform root = manager.transform;

            // direct children windows by type
            Dictionary<Type, List<BaseWindow>> children = new Dictionary<Type, List<BaseWindow>>();
            HashSet<BaseWindow> directChildren = new HashSet<BaseWindow>();
            for (int i = 0; i < root.childCount; i++)
            {
                foreach (BaseWindow window in root.GetChild(i).GetComponents<BaseWindow>())
                {
                    directChildren.Add(window);
                    Type type = window.GetType();
                    if (!children.TryGetValue(type, out List<BaseWindow> list))
                    {
                        list = new List<BaseWindow>();
                        children.Add(type, list);
                    }
                    list.Add(window);
                }
            }

            // windowContainers list
            SerializedObject so = new SerializedObject(manager);
            SerializedProperty listProp = so.FindProperty(WindowsFieldName);
            HashSet<BaseWindow> linked = new HashSet<BaseWindow>();
            HashSet<BaseWindow> nestedInList = new HashSet<BaseWindow>();
            for (int i = 0; i < listProp.arraySize; i++)
            {
                BaseWindow window = listProp.GetArrayElementAtIndex(i).objectReferenceValue as BaseWindow;
                if (window == null)
                {
                    result.Garbage.Add(new GarbageItem { Kind = GarbageKind.NullEntry, ListIndex = i });
                }
                else if (directChildren.Contains(window))
                {
                    linked.Add(window);
                }
                else if (window.transform.IsChildOf(root) && window.transform != root)
                {
                    nestedInList.Add(window);
                    result.Garbage.Add(new GarbageItem { Kind = GarbageKind.NestedWindow, ListIndex = i, Window = window });
                }
                else
                {
                    result.Garbage.Add(new GarbageItem { Kind = GarbageKind.ForeignEntry, ListIndex = i, Window = window });
                }
            }

            // nested windows that are not in the list
            foreach (BaseWindow window in root.GetComponentsInChildren<BaseWindow>(true))
            {
                if (!directChildren.Contains(window) && !nestedInList.Contains(window))
                {
                    result.Garbage.Add(new GarbageItem { Kind = GarbageKind.NestedWindow, Window = window });
                }
            }

            // rows: every known window type
            foreach (Type type in WindowTypes)
            {
                WindowRow row = new WindowRow { Type = type, Status = WindowStatus.Missing };
                if (children.TryGetValue(type, out List<BaseWindow> list))
                {
                    row.ChildrenCount = list.Count;
                    BaseWindow linkedOne = list.FirstOrDefault(linked.Contains);
                    row.Window = linkedOne != null ? linkedOne : list[0];
                    row.Status = linkedOne != null ? WindowStatus.Linked : WindowStatus.NotLinked;
                }
                result.Rows.Add(row);
            }

            return result;
        }

        /// <summary>Default window prefab must be a prefab asset without any BaseWindow on it.</summary>
        public static bool IsValidDefaultWindow(GameObject prefab, out string error)
        {
            error = null;
            if (prefab == null)
            {
                return true;
            }

            if (!EditorUtility.IsPersistent(prefab) || !PrefabUtility.IsPartOfPrefabAsset(prefab))
            {
                error = "Default window must be a prefab asset.";
                return false;
            }

            BaseWindow window = prefab.GetComponentInChildren<BaseWindow>(true);
            if (window != null)
            {
                error = $"Default window must not contain any window component, found {window.GetType().Name} on '{window.name}'.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Creates a direct child with the given window type under the UIManager and links it.
        /// If a direct child of this type already exists, it is linked (if needed) and selected instead.
        /// </summary>
        public static BaseWindow CreateWindow(UIManager manager, Type windowType)
        {
            if (manager == null || !IsWindowType(windowType))
            {
                Debug.LogError($"Can not create window of type {windowType?.Name}: invalid manager or type.");
                return null;
            }

            if (!CanEdit(manager))
            {
                Debug.LogWarning("UIManager windows can be created only in prefab mode. Open the UIManager prefab first.");
                return null;
            }

            Transform root = manager.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                if (root.GetChild(i).TryGetComponent(windowType, out Component existing))
                {
                    Debug.LogWarning($"Window {windowType.Name} already exists in UIManager, linking existing one.");
                    LinkWindow(manager, (BaseWindow)existing);
                    Selection.activeGameObject = existing.gameObject;
                    return (BaseWindow)existing;
                }
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Create window {windowType.Name}");

            GameObject go = InstantiateTemplate(manager, root);
            go.name = windowType.Name;

            Component component = Undo.AddComponent(go, windowType);
            BaseWindow window = component as BaseWindow;
            if (window == null)
            {
                Debug.LogError($"Failed to add {windowType.Name} component.");
                Undo.DestroyObjectImmediate(go);
                Undo.CollapseUndoOperations(undoGroup);
                return null;
            }

            LinkWindow(manager, window);
            Undo.CollapseUndoOperations(undoGroup);

            MarkDirty(manager);
            Selection.activeGameObject = go;
            return window;
        }

        private static GameObject InstantiateTemplate(UIManager manager, Transform parent)
        {
            SerializedObject so = new SerializedObject(manager);
            GameObject template = so.FindProperty(DefaultWindowFieldName)?.objectReferenceValue as GameObject;

            if (template != null && !IsValidDefaultWindow(template, out string error))
            {
                Debug.LogWarning($"{error} Creating window from empty GameObject.");
                template = null;
            }

            GameObject go;
            if (template != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(template, parent);
                Undo.RegisterCreatedObjectUndo(go, "Create window from default");
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction);
            }
            else
            {
                go = new GameObject("window");
                Undo.RegisterCreatedObjectUndo(go, "Create window");
                Undo.SetTransformParent(go.transform, parent, "Parent window to UIManager");
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            go.layer = parent.gameObject.layer;
            return go;
        }

        /// <summary>Adds window into windowContainers if no window of the same type is linked yet.</summary>
        public static bool LinkWindow(UIManager manager, BaseWindow window)
        {
            if (manager == null || window == null)
            {
                return false;
            }

            SerializedObject so = new SerializedObject(manager);
            SerializedProperty listProp = so.FindProperty(WindowsFieldName);
            Type type = window.GetType();

            for (int i = 0; i < listProp.arraySize; i++)
            {
                Object value = listProp.GetArrayElementAtIndex(i).objectReferenceValue;
                if (value == window)
                {
                    return false;
                }
                if (value != null && value.GetType() == type)
                {
                    Debug.LogWarning($"Window of type {type.Name} is already linked in UIManager ('{value.name}').");
                    return false;
                }
            }

            int index = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(index);
            listProp.GetArrayElementAtIndex(index).objectReferenceValue = window;
            so.ApplyModifiedProperties();
            return true;
        }

        /// <summary>
        /// Removes later entries with a window type that is already present in the list.
        /// Works on the given (already updated) SerializedObject, caller applies it.
        /// </summary>
        public static void RemoveDuplicateEntries(SerializedProperty listProp)
        {
            HashSet<Type> seen = new HashSet<Type>();
            for (int i = 0; i < listProp.arraySize; i++)
            {
                Object value = listProp.GetArrayElementAtIndex(i).objectReferenceValue;
                if (value == null)
                {
                    continue;
                }

                if (!seen.Add(value.GetType()))
                {
                    Debug.LogWarning($"[UIManager] Window type {value.GetType().Name} is already linked — removing duplicate '{value.name}'.");
                    RemoveListEntry(listProp, i);
                    i--;
                }
            }
        }

        public static void RemoveListEntry(SerializedProperty listProp, int index)
        {
            listProp.GetArrayElementAtIndex(index).objectReferenceValue = null;
            listProp.DeleteArrayElementAtIndex(index);
        }

        private static void MarkDirty(UIManager manager)
        {
            EditorUtility.SetDirty(manager);
            PrefabStage stage = PrefabStageUtility.GetPrefabStage(manager.gameObject);
            if (stage != null)
            {
                EditorSceneManager.MarkSceneDirty(stage.scene);
            }
        }
    }
}
#endif
