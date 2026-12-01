#if UNITY_EDITOR && UI_TMP
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;

namespace SilkTouch.Tools
{
    /// <summary>
    /// Inspector for <see cref="LongPressButton"/>: the usual Selectable part (interactable, transition, navigation),
    /// then the hold settings, one tab per state view with an edit-mode preview, the events, and a live status
    /// in play mode.
    /// </summary>
    [CustomEditor(typeof(LongPressButton), true)]
    [CanEditMultipleObjects]
    public class LongPressButtonEditor : SelectableEditor
    {
        private static readonly string[] ViewTabs = { "Idle", "Holding", "Completed", "Disabled" };
        private static readonly string[] ViewFields = { "idleView", "holdingView", "completedView", "disabledView" };
        private const string TabPrefsKey = "SilkTouch.LongPressButton.ViewTab";
        private const string EventsPrefsKey = "SilkTouch.LongPressButton.EventsFoldout";
        private const string StateEventsPrefsKey = "SilkTouch.LongPressButton.StateEventsFoldout";

        private SerializedProperty holdDuration;
        private SerializedProperty label;
        private SerializedProperty progressImage;
        private SerializedProperty progressSlider;
        private SerializedProperty[] views;

        private SerializedProperty onLongPressStart;
        private SerializedProperty onLongPressComplete;
        private SerializedProperty onLongPressCancel;
        private SerializedProperty onPressedWhileDisabled;
        private SerializedProperty onProgress;
        private SerializedProperty onHoldStateChanged;
        private SerializedProperty[] selectableStateEvents;

        private int viewTab;
        private float previewProgress = 0.5f;
        private bool eventsFoldout;
        private bool stateEventsFoldout;

        protected override void OnEnable()
        {
            base.OnEnable();
            holdDuration = serializedObject.FindProperty("holdDuration");
            label = serializedObject.FindProperty("label");
            progressImage = serializedObject.FindProperty("progressImage");
            progressSlider = serializedObject.FindProperty("progressSlider");

            views = new SerializedProperty[ViewFields.Length];
            for (int i = 0; i < ViewFields.Length; i++)
            {
                views[i] = serializedObject.FindProperty(ViewFields[i]);
            }

            onLongPressStart = serializedObject.FindProperty("onLongPressStart");
            onLongPressComplete = serializedObject.FindProperty("onLongPressComplete");
            onLongPressCancel = serializedObject.FindProperty("onLongPressCancel");
            onPressedWhileDisabled = serializedObject.FindProperty("onPressedWhileDisabled");
            onProgress = serializedObject.FindProperty("onProgress");
            onHoldStateChanged = serializedObject.FindProperty("onHoldStateChanged");
            selectableStateEvents = new[]
            {
                serializedObject.FindProperty("OnStateNormal"),
                serializedObject.FindProperty("OnStateHighlighted"),
                serializedObject.FindProperty("OnStatePressed"),
                serializedObject.FindProperty("OnStateSelected"),
                serializedObject.FindProperty("OnStateDisabled"),
            };

            viewTab = Mathf.Clamp(SessionState.GetInt(TabPrefsKey, 0), 0, ViewTabs.Length - 1);
            eventsFoldout = SessionState.GetBool(EventsPrefsKey, true);
            stateEventsFoldout = SessionState.GetBool(StateEventsPrefsKey, false);
        }

        public override void OnInspectorGUI()
        {
            // Selectable part: script, interactable, transition, navigation
            base.OnInspectorGUI();

            serializedObject.Update();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Long press", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(holdDuration, new GUIContent("Hold Duration (s)"));
            EditorGUILayout.PropertyField(label);
            EditorGUILayout.PropertyField(progressImage);
            EditorGUILayout.PropertyField(progressSlider);

            if (Application.isPlaying)
            {
                DrawPlayModeStatus();
            }

            EditorGUILayout.Space();
            DrawViews();

            EditorGUILayout.Space();
            DrawEvents();

            serializedObject.ApplyModifiedProperties();
            DrawWarnings();

            if (Application.isPlaying)
            {
                Repaint(); // live progress
            }
        }

        private void DrawPlayModeStatus()
        {
            if (targets.Length != 1)
            {
                return;
            }

            LongPressButton button = (LongPressButton)target;
            EditorGUILayout.Space(2);
            Rect rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            EditorGUI.ProgressBar(rect, button.Progress,
                $"{button.CurrentViewState}  ·  {button.CurrentSelectableState}  ·  {button.Progress:P0}");
        }

        private void DrawViews()
        {
            EditorGUILayout.LabelField("State views", EditorStyles.boldLabel);

            int newTab = GUILayout.Toolbar(viewTab, ViewTabs);
            if (newTab != viewTab)
            {
                viewTab = newTab;
                SessionState.SetInt(TabPrefsKey, viewTab);
                Preview();
            }

            SerializedProperty view = views[viewTab];
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawFlagged(view, "setLabelText", "labelText", "Label Text");
                DrawFlagged(view, "setLabelColor", "labelColor", "Label Color");
                DrawFlagged(view, "setBackgroundColor", "backgroundColor", "Background Color");
                EditorGUILayout.PropertyField(view.FindPropertyRelative("show"), new GUIContent("Show Objects"), true);
            }
            bool viewChanged = EditorGUI.EndChangeCheck();

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            using (new EditorGUILayout.HorizontalScope())
            {
                if ((LongPressButton.ViewState)viewTab == LongPressButton.ViewState.Holding)
                {
                    EditorGUI.BeginChangeCheck();
                    previewProgress = EditorGUILayout.Slider("Preview Progress", previewProgress, 0f, 1f);
                    viewChanged |= EditorGUI.EndChangeCheck();
                }
                else
                {
                    GUILayout.FlexibleSpace();
                }

                if (GUILayout.Button("Preview", GUILayout.Width(80)))
                {
                    viewChanged = true;
                }
                if (GUILayout.Button("Reset", GUILayout.Width(60)))
                {
                    Preview(LongPressButton.ViewState.Idle, 0f);
                }
            }

            if (viewChanged)
            {
                serializedObject.ApplyModifiedProperties();
                Preview();
            }
        }

        private static void DrawFlagged(SerializedProperty view, string flagName, string valueName, string title)
        {
            SerializedProperty flag = view.FindPropertyRelative(flagName);
            SerializedProperty value = view.FindPropertyRelative(valueName);
            using (new EditorGUILayout.HorizontalScope())
            {
                flag.boolValue = EditorGUILayout.ToggleLeft(title, flag.boolValue, GUILayout.Width(EditorGUIUtility.labelWidth));
                using (new EditorGUI.DisabledScope(!flag.boolValue))
                {
                    EditorGUILayout.PropertyField(value, GUIContent.none);
                }
            }
        }

        private void DrawEvents()
        {
            bool newEvents = EditorGUILayout.Foldout(eventsFoldout, "Events", true, EditorStyles.foldoutHeader);
            if (newEvents != eventsFoldout)
            {
                eventsFoldout = newEvents;
                SessionState.SetBool(EventsPrefsKey, eventsFoldout);
            }
            if (eventsFoldout)
            {
                EditorGUILayout.PropertyField(onLongPressComplete);
                EditorGUILayout.PropertyField(onLongPressStart);
                EditorGUILayout.PropertyField(onLongPressCancel);
                EditorGUILayout.PropertyField(onPressedWhileDisabled);
                EditorGUILayout.PropertyField(onProgress);
                EditorGUILayout.PropertyField(onHoldStateChanged);
            }

            bool newStateEvents = EditorGUILayout.Foldout(stateEventsFoldout, "Selectable State Events", true, EditorStyles.foldoutHeader);
            if (newStateEvents != stateEventsFoldout)
            {
                stateEventsFoldout = newStateEvents;
                SessionState.SetBool(StateEventsPrefsKey, stateEventsFoldout);
            }
            if (stateEventsFoldout)
            {
                foreach (SerializedProperty stateEvent in selectableStateEvents)
                {
                    if (stateEvent != null)
                    {
                        EditorGUILayout.PropertyField(stateEvent);
                    }
                }
            }
        }

        private void DrawWarnings()
        {
            if (targets.Length != 1)
            {
                return;
            }

            LongPressButton button = (LongPressButton)target;
            List<string> warnings = new List<string>();

            bool anyLabelChange = false;
            bool anyBackgroundChange = false;
            Dictionary<GameObject, int> listed = new Dictionary<GameObject, int>();
            for (int i = 0; i < ViewTabs.Length; i++)
            {
                LongPressStateView view = button.GetView((LongPressButton.ViewState)i);
                anyLabelChange |= view.setLabelText || view.setLabelColor;
                anyBackgroundChange |= view.setBackgroundColor;
                if (view.show == null)
                {
                    continue;
                }
                foreach (GameObject go in view.show)
                {
                    if (go == null)
                    {
                        warnings.Add($"{ViewTabs[i]}: an empty slot in Show Objects.");
                        continue;
                    }
                    if (go == button.gameObject || button.transform.IsChildOf(go.transform))
                    {
                        warnings.Add($"{ViewTabs[i]}: '{go.name}' is the button itself or its parent — hiding it hides the button.");
                    }
                    listed.TryGetValue(go, out int count);
                    listed[go] = count + 1;
                }
            }

            if (anyLabelChange && button.Label == null)
            {
                warnings.Add("Some views change the label, but Label is not set.");
            }
            if (anyBackgroundChange && button.targetGraphic == null)
            {
                warnings.Add("Some views change the background color, but Target Graphic is not set.");
            }
            if (button.EditorProgressImage == null && button.EditorProgressSlider == null)
            {
                warnings.Add("No Progress Image or Progress Slider: the hold progress is not shown.");
            }
            if (button.EditorProgressImage != null && button.EditorProgressImage.type != UnityEngine.UI.Image.Type.Filled)
            {
                warnings.Add("Progress Image is not of type Filled: fillAmount does nothing.");
            }
            foreach (KeyValuePair<GameObject, int> pair in listed)
            {
                if (pair.Value == ViewTabs.Length)
                {
                    warnings.Add($"'{pair.Key.name}' is shown in every state — it does not need to be listed.");
                }
            }

            foreach (string warning in warnings)
            {
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }
        }

        private void Preview()
        {
            Preview((LongPressButton.ViewState)viewTab, viewTab == (int)LongPressButton.ViewState.Holding ? previewProgress : 0f);
        }

        private void Preview(LongPressButton.ViewState state, float progress)
        {
            if (Application.isPlaying)
            {
                return;
            }

            foreach (Object obj in targets)
            {
                LongPressButton button = (LongPressButton)obj;
                List<Object> undoTargets = button.EditorPreviewTargets();
                if (undoTargets.Count > 0)
                {
                    Undo.RecordObjects(undoTargets.ToArray(), $"Preview {state} ({button.name})");
                }
                button.EditorPreview(state, progress);
                foreach (Object undoTarget in undoTargets)
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(undoTarget);
                }
            }
        }
    }
}
#endif
