#if UNITY_EDITOR && UI_TMP
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace SilkTouch.Tools
{
    /// <summary>
    /// GameObject → UI → Long Press Button, next to Unity's "Button - TextMeshPro".
    /// If the project has a prefab whose root is a <see cref="LongPressButton"/> named "LongPressButton", the menu
    /// places a copy of it (unpacked, like Unity's own controls); otherwise it assembles the default one in code.
    /// Assets → Create → SilkTouch → Long Press Button Prefab saves that default as a prefab to start from.
    /// </summary>
    public static class LongPressButtonMenu
    {
        public const string PrefabName = "LongPressButton";

        private const string UISpritePath = "UI/Skin/UISprite.psd";
        private static readonly Vector2 DefaultSize = new Vector2(240f, 60f);

        [MenuItem("GameObject/UI/Long Press Button", false, 2032)]
        private static void CreateInScene(MenuCommand menuCommand)
        {
            GameObject button = InstantiateProjectPrefab() ?? Build();
            Place(button, menuCommand.context as GameObject);
        }

        [MenuItem("Assets/Create/SilkTouch/Long Press Button Prefab", false, 2032)]
        private static void CreatePrefab()
        {
            string folder = "Assets";
            if (Selection.activeObject != null)
            {
                string selected = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (!string.IsNullOrEmpty(selected))
                {
                    folder = AssetDatabase.IsValidFolder(selected) ? selected : System.IO.Path.GetDirectoryName(selected)?.Replace('\\', '/');
                }
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{PrefabName}.prefab");
            GameObject temp = Build();
            try
            {
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, path);
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        /// <summary>The default long press button: background + fill progress + TMP label, all views set up.</summary>
        public static GameObject Build()
        {
            Sprite sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(UISpritePath);

            GameObject root = new GameObject(PrefabName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = DefaultSize;
            Image background = root.GetComponent<Image>();
            background.sprite = sprite;
            background.type = Image.Type.Sliced;
            background.color = Color.white;

            // progress: fills the button left to right while holding
            GameObject progressGo = CreateChild("Progress", root.transform, typeof(Image));
            Image progress = progressGo.GetComponent<Image>();
            progress.sprite = sprite;
            progress.type = Image.Type.Filled;
            progress.fillMethod = Image.FillMethod.Horizontal;
            progress.fillOrigin = (int)Image.OriginHorizontal.Left;
            progress.fillAmount = 0f;
            progress.color = new Color(0.45f, 0.85f, 0.45f, 1f);
            progress.raycastTarget = false;
            Stretch(progressGo);

            GameObject labelGo = CreateChild("Label", root.transform, typeof(TextMeshProUGUI));
            TextMeshProUGUI label = labelGo.GetComponent<TextMeshProUGUI>();
            label.text = "Hold to confirm";
            label.fontSize = 24;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(0.2f, 0.2f, 0.2f, 1f);
            label.raycastTarget = false;
            Stretch(labelGo);

            LongPressButton button = root.AddComponent<LongPressButton>();
            button.targetGraphic = background;
            Color text = new Color(0.2f, 0.2f, 0.2f, 1f);
            button.EditorSetup(label, progress,
                idle: View("Hold to confirm", text, new GameObject[0]),
                holding: View("Keep holding...", text, new[] { progressGo }),
                completed: View("Done!", text, new[] { progressGo }),
                disabled: View("Unavailable", new Color(0.2f, 0.2f, 0.2f, 0.5f), new GameObject[0]));

            return root;
        }

        private static LongPressStateView View(string text, Color color, GameObject[] show)
        {
            return new LongPressStateView
            {
                setLabelText = true,
                labelText = text,
                setLabelColor = true,
                labelColor = color,
                show = show,
            };
        }

        private static GameObject CreateChild(string name, Transform parent, params System.Type[] components)
        {
            System.Type[] all = new System.Type[components.Length + 2];
            all[0] = typeof(RectTransform);
            all[1] = typeof(CanvasRenderer);
            components.CopyTo(all, 2);
            GameObject go = new GameObject(name, all);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(GameObject go)
        {
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>A project prefab named <see cref="PrefabName"/> with a LongPressButton at its root, if any.</summary>
        private static GameObject InstantiateProjectPrefab()
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:Prefab {PrefabName}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || asset.name != PrefabName || asset.GetComponent<LongPressButton>() == null)
                {
                    continue;
                }

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                return instance;
            }
            return null;
        }

        /// <summary>Same placement rules as Unity's UI menu: under the context / selected object's Canvas, or a new Canvas.</summary>
        private static void Place(GameObject element, GameObject parent)
        {
            Undo.RegisterCreatedObjectUndo(element, "Create " + element.name);

            if (parent == null)
            {
                parent = Selection.activeGameObject;
            }

            PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            if (parent == null && prefabStage != null)
            {
                parent = prefabStage.prefabContentsRoot;
            }

            if (parent == null || parent.GetComponentInParent<Canvas>(true) == null)
            {
                Canvas canvas = FindCanvas();
                if (canvas == null)
                {
                    // Unity's own Canvas item: canvas + scaler + raycaster + a matching EventSystem, with Undo
                    GameObject previous = parent;
                    EditorApplication.ExecuteMenuItem("GameObject/UI/Canvas");
                    GameObject created = Selection.activeGameObject;
                    if (created != null && previous != null)
                    {
                        Undo.SetTransformParent(created.transform, previous.transform, "");
                    }
                    parent = created;
                }
                else
                {
                    parent = canvas.gameObject;
                }
            }

            if (parent != null)
            {
                Undo.SetTransformParent(element.transform, parent.transform, "");
                element.layer = parent.layer;
                foreach (Transform child in element.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.layer = parent.layer;
                }
            }

            RectTransform rect = (RectTransform)element.transform;
            rect.anchoredPosition = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            Vector3 local = rect.localPosition;
            local.z = 0;
            rect.localPosition = local;

            GameObjectUtility.EnsureUniqueNameForSibling(element);
            Undo.SetCurrentGroupName("Create " + element.name);
            Selection.activeGameObject = element;
        }

        private static Canvas FindCanvas()
        {
            foreach (Canvas canvas in StageUtility.GetCurrentStageHandle().FindComponentsOfType<Canvas>())
            {
                if (canvas != null && canvas.gameObject.activeInHierarchy && !EditorUtility.IsPersistent(canvas)
                    && (canvas.hideFlags & HideFlags.HideInHierarchy) == 0)
                {
                    return canvas;
                }
            }
            return null;
        }
    }
}
#endif
