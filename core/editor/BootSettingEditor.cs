#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SilkTouch.EditorScripts
{
    using Managers;
    using Boot;
    using Tools;

    [CustomEditor(typeof(BootSettings))]
    public class BootSettingEditor : Editor
    {
        private ReorderableList reorderableList;
        private string[] scenesArray;

        // Backing values for the trailing "add new slot" row — never serialized,
        // just a drop target that gets committed into a real array element.
        private BaseManager pendingFunctionalManager;
        private BaseManager pendingFakeManager;

        private const string bootTimeName = "bootTime";
        private const string managersName = "managerContainers";
        private const string sceneIndexName = "nextSceneIndex";

        private void OnEnable()
        {
            InitScenes();
            InitList();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            // Scene Selection
            SerializedProperty sceneProp = serializedObject.FindProperty(sceneIndexName);
            int selected = Mathf.Clamp(sceneProp.intValue, 0, scenesArray.Length - 1);
            sceneProp.intValue = EditorGUILayout.Popup("Next scene after boot", selected, scenesArray);

            // Boot Time
            EditorGUILayout.PropertyField(serializedObject.FindProperty(bootTimeName));

            EditorGUILayout.Space(10);

            ClearDuplicateManagers();

            // Render the custom ReorderableList
            reorderableList.DoLayoutList();

            DrawAddManagerRow();

            // Re-run so a manager dropped into the add row above gets deduped too
            ClearDuplicateManagers();

            serializedObject.ApplyModifiedProperties();
        }

        // Trailing row that is never itself saved — dropping a manager into either
        // of its fields immediately appends a new real slot with that value and
        // the row resets back to empty, ready for the next addition.
        private void DrawAddManagerRow()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Add New Slot", EditorStyles.miniBoldLabel);

            Rect rect = GUILayoutUtility.GetRect(0, EditorGUIUtility.singleLineHeight);
            rect.x += 14;
            rect.width -= 14;

            float spacing = 5;
            float width = rect.width / 2 - spacing;

            EditorGUI.BeginChangeCheck();
            Object newFunctional = EditorGUI.ObjectField(
                new Rect(rect.x, rect.y, width, EditorGUIUtility.singleLineHeight),
                pendingFunctionalManager, typeof(BaseManager), false);
            bool functionalChanged = EditorGUI.EndChangeCheck();

            EditorGUI.BeginChangeCheck();
            Object newFake = EditorGUI.ObjectField(
                new Rect(rect.x + width + spacing * 2, rect.y, width, EditorGUIUtility.singleLineHeight),
                pendingFakeManager, typeof(BaseManager), false);
            bool fakeChanged = EditorGUI.EndChangeCheck();

            if (!functionalChanged && !fakeChanged)
            {
                return;
            }

            BaseManager functional = functionalChanged ? (BaseManager)newFunctional : pendingFunctionalManager;
            BaseManager fake = fakeChanged ? (BaseManager)newFake : pendingFakeManager;

            AppendManagerSlot(functional, fake);

            pendingFunctionalManager = null;
            pendingFakeManager = null;
        }

        private void AppendManagerSlot(BaseManager functional, BaseManager fake)
        {
            SerializedProperty prop = serializedObject.FindProperty(managersName);
            int newIndex = prop.arraySize;
            prop.arraySize++;

            SerializedProperty element = prop.GetArrayElementAtIndex(newIndex);
            element.FindPropertyRelative("functionalManager").objectReferenceValue = functional;
            element.FindPropertyRelative("fakeManager").objectReferenceValue = fake;
        }

        // Managers list must not reference the same prefab in more than one slot
        // (functional or fake) — a duplicate would create two instances of the
        // same manager type, so the later occurrence is dropped silently.
        private void ClearDuplicateManagers()
        {
            SerializedProperty prop = serializedObject.FindProperty(managersName);
            HashSet<Object> seen = new HashSet<Object>();

            for (int i = 0; i < prop.arraySize; i++)
            {
                SerializedProperty element = prop.GetArrayElementAtIndex(i);
                ClearIfDuplicate(element.FindPropertyRelative("functionalManager"), seen);
                ClearIfDuplicate(element.FindPropertyRelative("fakeManager"), seen);
            }
        }

        private static void ClearIfDuplicate(SerializedProperty managerProp, HashSet<Object> seen)
        {
            Object value = managerProp.objectReferenceValue;
            if (value == null)
            {
                return;
            }

            if (!seen.Add(value))
            {
                Debug.LogWarning($"[BootSettings] Manager prefab '{value.name}' is already assigned to another slot — clearing duplicate.");
                managerProp.objectReferenceValue = null;
            }
        }

        private void InitList()
        {
            SerializedProperty prop = serializedObject.FindProperty(managersName);

            reorderableList = new ReorderableList(serializedObject, prop, true, true, true, true);

            // Header of the list
            reorderableList.drawHeaderCallback = (Rect rect) =>
            {
                float half = rect.width / 2;
                EditorGUI.LabelField(new Rect(rect.x + 14, rect.y, half, rect.height), "Functional Manager");
                EditorGUI.LabelField(new Rect(rect.x + 14 + half, rect.y, half, rect.height), "Fake Manager (Optional)");
            };

            // Drawing a single line (container)
            reorderableList.drawElementCallback = (Rect rect, int index, bool isActive, bool isFocused) =>
            {
                SerializedProperty element = prop.GetArrayElementAtIndex(index);
                rect.y += 2;

                float spacing = 5;
                float width = rect.width / 2 - spacing;

                // Functional Manager field
                EditorGUI.PropertyField(
                    new Rect(rect.x, rect.y, width, EditorGUIUtility.singleLineHeight),
                    element.FindPropertyRelative("functionalManager"),
                    GUIContent.none
                );

                // Fake Manager field
                EditorGUI.PropertyField(
                    new Rect(rect.x + width + spacing * 2, rect.y, width, EditorGUIUtility.singleLineHeight),
                    element.FindPropertyRelative("fakeManager"),
                    GUIContent.none
                );
            };

            reorderableList.elementHeight = EditorGUIUtility.singleLineHeight + 4;
        }

        private void InitScenes()
        {
            scenesArray = SceneTool.GetScenesNamesInBuild();
            if (scenesArray == null || scenesArray.Length == 0)
            {
                scenesArray = new[] { "No scenes in build" };
            }
            else
            {
                scenesArray[0] = "null";
            }
        }
    }
}
#endif