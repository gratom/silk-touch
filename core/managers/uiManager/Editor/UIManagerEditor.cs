#if UNITY_EDITOR && UI_TMP
using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SilkTouch.UI
{
    using static UIManagerEditorTools;

    [CustomEditor(typeof(UIManager))]
    public class UIManagerEditor : Editor
    {
        private const float LINE = 18f;
        private const float DOT_WIDTH = 14f;
        private const float ACTION_WIDTH = 52f;
        private const float SELECT_WIDTH = 46f;
        private const float MINI_BUTTON_WIDTH = 20f;
        private const float DROP_SLOT_WIDTH = 56f;
        private const float SPACING = 2f;
        private const string RAW_LIST_FOLDOUT_KEY = "SilkTouch.UIManagerEditor.RawList";

        private static readonly Color Red = new Color32(0xFF, 0x3B, 0x30, 0xFF);
        private static readonly Color Orange = new Color32(0xFF, 0x6E, 0x11, 0xFF);
        private static readonly Color Green = new Color32(0x32, 0xCD, 0x32, 0xFF);
        private static readonly Color Gray = new Color(0.55f, 0.55f, 0.55f, 1f);

        private GUIStyle dotStyle;
        private GUIStyle garbageStyle;
        private GUIStyle dropStyle;

        // Actions that modify the manager run after the inspector applied its own
        // serialized changes, so the two SerializedObjects never fight each other.
        private Action pendingAction;

        public override void OnInspectorGUI()
        {
            InitStyles();
            UIManager manager = (UIManager)target;
            bool canEdit = CanEdit(manager);

            serializedObject.Update();
            SerializedProperty listProp = serializedObject.FindProperty(WindowsFieldName);
            RemoveDuplicateEntries(listProp);
            serializedObject.ApplyModifiedProperties();
            serializedObject.Update();

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            }
            DrawPropertiesExcluding(serializedObject, "m_Script", WindowsFieldName, DefaultWindowFieldName);
            DrawDefaultWindowField();

            if (targets.Length > 1)
            {
                EditorGUILayout.HelpBox("Window management is not available with multi-selection.", MessageType.Info);
                serializedObject.ApplyModifiedProperties();
                return;
            }

            EditorGUILayout.Space(6);

            if (!canEdit)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox("Windows can be created and linked only in prefab mode.", MessageType.Info);
                    if (GUILayout.Button("Open Prefab", GUILayout.Width(90), GUILayout.Height(38)))
                    {
                        pendingAction = () => OpenPrefabFor(manager);
                    }
                }
            }

            ScanResult scan = Scan(manager);
            DrawWindowsHeader(manager, scan, canEdit);
            foreach (WindowRow row in scan.Rows)
            {
                DrawWindowRow(manager, row, canEdit);
            }

            DrawGarbage(scan, listProp, canEdit);
            DrawRawList(listProp);

            RemoveDuplicateEntries(listProp);
            serializedObject.ApplyModifiedProperties();

            if (pendingAction != null)
            {
                Action action = pendingAction;
                pendingAction = null;
                action();
                Repaint();
                GUIUtility.ExitGUI();
            }
        }

        private void InitStyles()
        {
            if (dotStyle != null)
            {
                return;
            }

            dotStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            garbageStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };
            dropStyle = new GUIStyle(EditorStyles.helpBox)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 9,
                padding = new RectOffset(0, 0, 0, 0)
            };
        }

        #region default window

        private void DrawDefaultWindowField()
        {
            SerializedProperty prop = serializedObject.FindProperty(DefaultWindowFieldName);
            if (prop == null)
            {
                return;
            }

            GUIContent label = new GUIContent("Default Window",
                "Editor-only template prefab for new windows. Unpacked on creation. Empty = plain GameObject.");

            EditorGUI.BeginChangeCheck();
            Object value = EditorGUILayout.ObjectField(label, prop.objectReferenceValue, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                if (IsValidDefaultWindow(value as GameObject, out string error))
                {
                    prop.objectReferenceValue = value;
                }
                else
                {
                    Debug.LogWarning($"[UIManager] {error}");
                }
            }

            if (!IsValidDefaultWindow(prop.objectReferenceValue as GameObject, out string currentError))
            {
                EditorGUILayout.HelpBox($"{currentError} It will be ignored.", MessageType.Warning);
            }
        }

        #endregion

        #region windows rows

        private void DrawWindowsHeader(UIManager manager, ScanResult scan, bool canEdit)
        {
            int linked = 0;
            foreach (WindowRow row in scan.Rows)
            {
                if (row.Status == WindowStatus.Linked)
                {
                    linked++;
                }
            }

            Rect rect = EditorGUILayout.GetControlRect(false, LINE);
            Rect dropRect = new Rect(rect.xMax - DROP_SLOT_WIDTH, rect.y, DROP_SLOT_WIDTH, rect.height);
            Rect labelRect = new Rect(rect.x, rect.y, rect.width - DROP_SLOT_WIDTH - SPACING, rect.height);

            EditorGUI.LabelField(labelRect, $"Windows   {linked} / {scan.Rows.Count} linked", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(!canEdit))
            {
                GUI.Box(dropRect, new GUIContent("+ drop", "Drop a window script to create it, or a child window to link it."), dropStyle);
            }

            if (canEdit)
            {
                HandleDrop(manager, dropRect);
            }
        }

        private void DrawWindowRow(UIManager manager, WindowRow row, bool canEdit)
        {
            Rect rect = EditorGUILayout.GetControlRect(false, LINE);

            Rect dotRect = new Rect(rect.x, rect.y, DOT_WIDTH, rect.height);
            Rect selectRect = new Rect(rect.xMax - SELECT_WIDTH, rect.y, SELECT_WIDTH, rect.height);
            Rect actionRect = new Rect(selectRect.x - SPACING - ACTION_WIDTH, rect.y, ACTION_WIDTH, rect.height);
            Rect nameRect = new Rect(dotRect.xMax + SPACING, rect.y, actionRect.x - dotRect.xMax - SPACING * 2, rect.height);

            Color dotColor = row.Status == WindowStatus.Linked ? Green : row.Status == WindowStatus.NotLinked ? Orange : Red;
            Color prevColor = GUI.contentColor;
            GUI.contentColor = dotColor;
            GUI.Label(dotRect, "●", dotStyle);
            GUI.contentColor = prevColor;

            string name = row.Type.Name;
            string tooltip = row.Type.FullName;
            if (row.ChildrenCount > 1)
            {
                name += $"   ×{row.ChildrenCount} in hierarchy!";
                tooltip = $"{row.ChildrenCount} direct children have {row.Type.Name}. Only one is allowed — remove extra objects manually.";
                GUI.contentColor = Red;
            }
            EditorGUI.LabelField(nameRect, new GUIContent(name, tooltip));
            GUI.contentColor = prevColor;

            using (new EditorGUI.DisabledScope(!canEdit))
            {
                switch (row.Status)
                {
                    case WindowStatus.Missing:
                        if (GUI.Button(actionRect, "Create", EditorStyles.miniButton))
                        {
                            Type type = row.Type;
                            pendingAction = () => CreateWindow(manager, type);
                        }
                        break;
                    case WindowStatus.NotLinked:
                        if (GUI.Button(actionRect, "Link", EditorStyles.miniButton))
                        {
                            BaseWindow window = row.Window;
                            pendingAction = () => LinkWindow(manager, window);
                        }
                        break;
                }
            }

            // selecting is harmless, so it stays available even when editing is not
            using (new EditorGUI.DisabledScope(row.Window == null))
            {
                if (GUI.Button(selectRect, "Select", EditorStyles.miniButton))
                {
                    SelectObject(row.Window);
                }
            }
        }

        private void HandleDrop(UIManager manager, Rect dropRect)
        {
            Event evt = Event.current;
            if ((evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform) || !dropRect.Contains(evt.mousePosition))
            {
                return;
            }

            bool any = false;
            foreach (Object obj in DragAndDrop.objectReferences)
            {
                if (GetDroppedScriptType(obj) != null || GetDroppedChildWindow(manager, obj) != null)
                {
                    any = true;
                    break;
                }
            }

            DragAndDrop.visualMode = any ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;

            if (evt.type == EventType.DragPerform && any)
            {
                DragAndDrop.AcceptDrag();
                Object[] dropped = DragAndDrop.objectReferences;
                pendingAction = () =>
                {
                    foreach (Object obj in dropped)
                    {
                        Type scriptType = GetDroppedScriptType(obj);
                        if (scriptType != null)
                        {
                            CreateWindow(manager, scriptType);
                            continue;
                        }

                        BaseWindow child = GetDroppedChildWindow(manager, obj);
                        if (child != null)
                        {
                            LinkWindow(manager, child);
                        }
                    }
                };
            }

            evt.Use();
        }

        private static Type GetDroppedScriptType(Object obj)
        {
            Type type = (obj as MonoScript)?.GetClass();
            return IsWindowType(type) ? type : null;
        }

        private static BaseWindow GetDroppedChildWindow(UIManager manager, Object obj)
        {
            BaseWindow window = obj as BaseWindow;
            if (window == null && obj is GameObject go)
            {
                window = go.GetComponent<BaseWindow>();
            }

            return window != null && window.transform.parent == manager.transform ? window : null;
        }

        #endregion

        #region garbage

        private void DrawGarbage(ScanResult scan, SerializedProperty listProp, bool canEdit)
        {
            if (scan.Garbage.Count == 0)
            {
                return;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Garbage", EditorStyles.miniBoldLabel);

            foreach (GarbageItem item in scan.Garbage)
            {
                Rect rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight - 2);

                Rect selectRect = new Rect(rect.xMax - SELECT_WIDTH, rect.y, SELECT_WIDTH, rect.height);
                Rect removeRect = new Rect(selectRect.x - SPACING - MINI_BUTTON_WIDTH, rect.y, MINI_BUTTON_WIDTH, rect.height);
                Rect labelRect = new Rect(rect.x, rect.y, removeRect.x - rect.x - SPACING, rect.height);

                garbageStyle.normal.textColor = item.Kind == GarbageKind.NestedWindow ? Orange : Gray;
                GUIContent text = GetGarbageText(item);
                GUI.Label(labelRect, text, garbageStyle);

                if (item.ListIndex >= 0)
                {
                    using (new EditorGUI.DisabledScope(!canEdit))
                    {
                        if (GUI.Button(removeRect, new GUIContent("×", "Remove this entry from the windows list"), EditorStyles.miniButton))
                        {
                            RemoveListEntry(listProp, item.ListIndex);
                            // indices of the rest are stale now, redraw on next frame
                            serializedObject.ApplyModifiedProperties();
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                if (item.Window != null && GUI.Button(selectRect, "Select", EditorStyles.miniButton))
                {
                    SelectObject(item.Window);
                }
            }
        }

        private static GUIContent GetGarbageText(GarbageItem item)
        {
            string index = item.ListIndex >= 0 ? $"[{item.ListIndex}] " : string.Empty;
            switch (item.Kind)
            {
                case GarbageKind.NullEntry:
                    return new GUIContent($"{index}empty slot in list");
                case GarbageKind.ForeignEntry:
                    return new GUIContent($"{index}{item.Window.GetType().Name} '{item.Window.name}' — not a child of UIManager");
                case GarbageKind.NestedWindow:
                    string inList = item.ListIndex >= 0 ? " (in list)" : string.Empty;
                    return new GUIContent(
                        $"{index}{item.Window.GetType().Name} '{item.Window.name}' — nested, must be a direct child{inList}",
                        GetPath(item.Window.transform));
                default:
                    return GUIContent.none;
            }
        }

        private static string GetPath(Transform t)
        {
            string path = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        #endregion

        private void DrawRawList(SerializedProperty listProp)
        {
            EditorGUILayout.Space(4);
            bool expanded = SessionState.GetBool(RAW_LIST_FOLDOUT_KEY, false);
            bool newExpanded = EditorGUILayout.Foldout(expanded, "Raw windows list", true);
            if (newExpanded != expanded)
            {
                SessionState.SetBool(RAW_LIST_FOLDOUT_KEY, newExpanded);
            }

            if (newExpanded)
            {
                EditorGUILayout.PropertyField(listProp, true);
            }
        }

        private static void SelectObject(Component component)
        {
            if (component == null)
            {
                return;
            }

            Selection.activeGameObject = component.gameObject;
            EditorGUIUtility.PingObject(component.gameObject);
        }
    }
}
#endif
