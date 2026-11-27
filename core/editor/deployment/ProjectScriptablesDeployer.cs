#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkTouch.Tools.ProjectDeployment
{
    using Boot;
    using Managers;
    using Managers.Data;
    using Localization;
    using Sounds;
#if UI_TMP
    using UI;
#endif

    public static class ProjectScriptablesDeployer
    {
        // Flat, matching the existing "Scripts/Choose Manager" (Shift+M) window's hardcoded
        // BOOT_SETTINGS_PATH = "Assets/scriptables/BootSettings.asset" - keep both in sync.
        private const string SCRIPTABLES_FOLDER = "Assets/scriptables";
        private const string MANAGER_PREFAB_FOLDER = "Assets/prefabs/managers";
        private const string BOOT_SCENE_PATH = "Assets/Scenes/boot.unity";
        private const string MAIN_SCENE_PATH = "Assets/Scenes/main.unity";
        private const float DEFAULT_BOOT_TIME_SECONDS = 1f;

        private static readonly List<string> created = new List<string>();
        private static readonly List<string> skipped = new List<string>();
        private static readonly List<string> foundElsewhere = new List<string>();
        private static readonly List<string> errors = new List<string>();

        public static void DeployScriptablesAndPrefabs()
        {
            created.Clear();
            skipped.Clear();
            foundElsewhere.Clear();
            errors.Clear();

            EnsureFolder(SCRIPTABLES_FOLDER);
            EnsureFolder(MANAGER_PREFAB_FOLDER);

            BaseGameBalanceData gameBalanceData = CreateOrLoadScriptable<BaseGameBalanceData>(
                $"{SCRIPTABLES_FOLDER}/GameBalanceData.asset", out _);

            BaseGameDataScriptableWrapper wrapGameData = CreateOrLoadScriptable<BaseGameDataScriptableWrapper>(
                $"{SCRIPTABLES_FOLDER}/WrapGameData.asset", out _, SetDefaultGameDataIsInit);

            LocalizationData localizationData = CreateOrLoadScriptable<LocalizationData>(
                $"{SCRIPTABLES_FOLDER}/LocalizationData.asset", out _);

            BaseStaticData staticData = CreateOrLoadScriptable<BaseStaticData>(
                $"{SCRIPTABLES_FOLDER}/StaticData.asset", out _,
                so => WireStaticData(so, wrapGameData, localizationData, gameBalanceData));

            BootSettings bootSettings = CreateOrLoadScriptable<BootSettings>(
                $"{SCRIPTABLES_FOLDER}/BootSettings.asset", out bool bootSettingsCreated,
                bs => SetBootTime(bs, DEFAULT_BOOT_TIME_SECONDS));

            Component languageManager = CreateManagerPrefab(typeof(LanguageManager), nameof(LanguageManager));
            Component soundManager = CreateManagerPrefab(typeof(SoundManager), nameof(SoundManager));
#if UI_TMP
            Component uiManager = CreateManagerPrefab(typeof(UIManager), nameof(UIManager));
#else
            Component uiManager = null;
#endif

            Type dataManagerType = FindConcreteType<IDataManager>();
            Component dataManager = dataManagerType == null
                ? null
                : CreateManagerPrefab(dataManagerType, dataManagerType.Name,
                    comp => SetRef(new SerializedObject(comp), "staticData", staticData));

            Type mainManagerType = FindConcreteType<CoreMainManager>();
            Component mainManager = mainManagerType == null
                ? null
                : CreateManagerPrefab(mainManagerType, mainManagerType.Name);

            // Only wire the manager list on a freshly created BootSettings - never overwrite a hand-edited one.
            if (bootSettings != null && bootSettingsCreated)
            {
                WireBootSettings(bootSettings, dataManager, languageManager, soundManager, uiManager, mainManager);
            }

            AssetDatabase.SaveAssets();

            DeployScenes(bootSettings, bootSettingsCreated);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            LogResult();
            ShowResultDialog();
        }

        private static void EnsureFolder(string assetsRelativePath)
        {
            if (AssetDatabase.IsValidFolder(assetsRelativePath))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(assetsRelativePath)?.Replace('\\', '/');
            string folderName = System.IO.Path.GetFileName(assetsRelativePath);

            if (!string.IsNullOrEmpty(parent) && parent != "Assets")
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static Type FindConcreteType<T>()
        {
            Type baseType = typeof(T);
            if (!baseType.IsAbstract)
            {
                return baseType;
            }

            List<Type> matches = TypeCache.GetTypesDerivedFrom<T>().Where(t => !t.IsAbstract).ToList();
            if (matches.Count == 0)
            {
                errors.Add($"No concrete type derived from {baseType.Name} found (check compile errors in Scripts/proj).");
                return null;
            }

            if (matches.Count > 1)
            {
                Debug.LogWarning($"[Silk Touch] Multiple concrete types derived from {baseType.Name} found, using the first one: {matches[0].FullName}");
            }

            return matches[0];
        }

        private static T CreateOrLoadScriptable<T>(string path, out bool wasCreated, Action<T> onCreated = null) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                skipped.Add(path);
                wasCreated = false;
                return existing;
            }

            Type concreteType = FindConcreteType<T>();
            if (concreteType == null)
            {
                wasCreated = false;
                return null;
            }

            T elsewhere = FindAssetElsewhere<T>(concreteType, path);
            if (elsewhere != null)
            {
                wasCreated = false;
                return elsewhere;
            }

            ScriptableObject instance = ScriptableObject.CreateInstance(concreteType);
            T typed = instance as T;
            onCreated?.Invoke(typed);

            AssetDatabase.CreateAsset(instance, path);
            created.Add(path);
            wasCreated = true;
            return typed;
        }

        // Safety net for projects whose scriptables/prefabs don't live at the expected convention path -
        // reuse whatever already exists instead of creating a duplicate the project didn't ask for.
        private static T FindAssetElsewhere<T>(Type concreteType, string expectedPath) where T : UnityEngine.Object
        {
            string[] guids = AssetDatabase.FindAssets($"t:{concreteType.Name}");
            List<string> paths = guids.Select(AssetDatabase.GUIDToAssetPath).Distinct().ToList();
            if (paths.Count == 0)
            {
                return null;
            }

            if (paths.Count > 1)
            {
                Debug.LogWarning($"[Silk Touch] Multiple existing {concreteType.Name} assets found (expected one at '{expectedPath}'); using the first: {paths[0]}. Others:\n{string.Join("\n", paths.Skip(1))}");
            }

            foundElsewhere.Add($"{expectedPath} -> {paths[0]}");
            return AssetDatabase.LoadAssetAtPath<T>(paths[0]);
        }

        private static GameObject FindManagerPrefabElsewhere(Type managerType, string expectedPath)
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab");
            List<GameObject> matches = new List<GameObject>();
            foreach (string guid in guids)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null && prefab.GetComponentInChildren(managerType, true) != null)
                {
                    matches.Add(prefab);
                }
            }

            if (matches.Count == 0)
            {
                return null;
            }

            if (matches.Count > 1)
            {
                Debug.LogWarning($"[Silk Touch] Multiple existing prefabs with a {managerType.Name} component found (expected one at '{expectedPath}'); using the first: {AssetDatabase.GetAssetPath(matches[0])}.");
            }

            foundElsewhere.Add($"{expectedPath} -> {AssetDatabase.GetAssetPath(matches[0])}");
            return matches[0];
        }

        private static void SetBootTime(BootSettings bootSettings, float seconds)
        {
            SerializedObject so = new SerializedObject(bootSettings);
            so.FindProperty("bootTime").floatValue = seconds;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Component CreateManagerPrefab(Type managerType, string prefabName, Action<Component> wire = null)
        {
            string path = $"{MANAGER_PREFAB_FOLDER}/{prefabName}.prefab";

            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existingPrefab != null)
            {
                skipped.Add(path);
                return existingPrefab.GetComponent(managerType);
            }

            GameObject elsewhere = FindManagerPrefabElsewhere(managerType, path);
            if (elsewhere != null)
            {
                return elsewhere.GetComponent(managerType);
            }

            GameObject go = new GameObject(prefabName);
            Component component;
            try
            {
                component = go.AddComponent(managerType);
            }
            catch (Exception e)
            {
                UnityEngine.Object.DestroyImmediate(go);
                errors.Add($"{prefabName}: could not add component - {e.Message}");
                return null;
            }

            wire?.Invoke(component);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);

            if (prefab == null)
            {
                errors.Add($"{prefabName}: failed to save prefab at {path}");
                return null;
            }

            created.Add(path);
            return prefab.GetComponent(managerType);
        }

        private static void SetDefaultGameDataIsInit(BaseGameDataScriptableWrapper wrapper)
        {
            SerializedObject so = new SerializedObject(wrapper);
            SerializedProperty defaultGameDataProp = so.FindProperty("defaultGameData");
            SerializedProperty isInitProp = defaultGameDataProp?.FindPropertyRelative("isInit");
            if (isInitProp == null)
            {
                errors.Add("WrapGameData: could not find 'defaultGameData.isInit' to set it to true.");
                return;
            }

            isInitProp.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireStaticData(BaseStaticData staticData, BaseGameDataScriptableWrapper wrapGameData,
            LocalizationData localizationData, BaseGameBalanceData gameBalanceData)
        {
            SerializedObject so = new SerializedObject(staticData);
            SetRef(so, "defaultBaseGameData", wrapGameData);
            SetRef(so, "localizationData", localizationData);
            SetRef(so, "gameBalanceData", gameBalanceData);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRef(SerializedObject so, string fieldName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                errors.Add($"{so.targetObject.name}: field '{fieldName}' not found.");
                return;
            }

            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireBootSettings(BootSettings bootSettings, Component dataManager, Component languageManager,
            Component soundManager, Component uiManager, Component mainManager)
        {
            SerializedObject so = new SerializedObject(bootSettings);
            SerializedProperty listProp = so.FindProperty("managerContainers");
            if (listProp == null)
            {
                errors.Add("BootSettings: field 'managerContainers' not found.");
                return;
            }

            listProp.ClearArray();
            foreach (Component manager in new[] { dataManager, languageManager, soundManager, uiManager, mainManager })
            {
                if (manager == null)
                {
                    continue;
                }

                int index = listProp.arraySize;
                listProp.InsertArrayElementAtIndex(index);
                SerializedProperty element = listProp.GetArrayElementAtIndex(index);
                element.FindPropertyRelative("functionalManager").objectReferenceValue = manager;
                element.FindPropertyRelative("fakeManager").objectReferenceValue = null;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void DeployScenes(BootSettings bootSettings, bool bootSettingsCreated)
        {
            EnsureFolder("Assets/Scenes");

            Scene previousActive = SceneManager.GetActiveScene();

            CreateBootScene(bootSettings);
            CreateEmptyScene(MAIN_SCENE_PATH);

            if (previousActive.IsValid())
            {
                SceneManager.SetActiveScene(previousActive);
            }

            int mainSceneIndex = EnsureBuildScenes();

            // Only on a freshly created BootSettings - a re-run must not override a scene index the user already picked.
            if (bootSettings != null && bootSettingsCreated && mainSceneIndex >= 0)
            {
                SerializedObject so = new SerializedObject(bootSettings);
                so.FindProperty("nextSceneIndex").intValue = mainSceneIndex;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreateBootScene(BootSettings bootSettings)
        {
            if (File.Exists(BOOT_SCENE_PATH))
            {
                skipped.Add(BOOT_SCENE_PATH);
                return;
            }

            if (bootSettings == null)
            {
                errors.Add($"{BOOT_SCENE_PATH}: BootSettings is missing, scene not created.");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

            GameObject bootGo = new GameObject("Boot");
            SceneManager.MoveGameObjectToScene(bootGo, scene);

            Boot bootComponent = bootGo.AddComponent<Boot>();
            SerializedObject so = new SerializedObject(bootComponent);
            so.FindProperty("bootSetting").objectReferenceValue = bootSettings;
            so.ApplyModifiedPropertiesWithoutUndo();

            bool saved = EditorSceneManager.SaveScene(scene, BOOT_SCENE_PATH);
            EditorSceneManager.CloseScene(scene, true);

            if (saved)
            {
                created.Add(BOOT_SCENE_PATH);
            }
            else
            {
                errors.Add($"Failed to save scene at {BOOT_SCENE_PATH}");
            }
        }

        private static void CreateEmptyScene(string path)
        {
            if (File.Exists(path))
            {
                skipped.Add(path);
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            bool saved = EditorSceneManager.SaveScene(scene, path);
            EditorSceneManager.CloseScene(scene, true);

            if (saved)
            {
                created.Add(path);
            }
            else
            {
                errors.Add($"Failed to save scene at {path}");
            }
        }

        private static int EnsureBuildScenes()
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes
                .Where(s => File.Exists(s.path))
                .ToList();

            EnsureScenePresent(scenes, BOOT_SCENE_PATH);
            EnsureScenePresent(scenes, MAIN_SCENE_PATH);

            EditorBuildSettings.scenes = scenes.ToArray();

            return scenes.FindIndex(s => s.path == MAIN_SCENE_PATH);
        }

        private static void EnsureScenePresent(List<EditorBuildSettingsScene> scenes, string path)
        {
            if (scenes.Any(s => s.path == path))
            {
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(path, true));
        }

        private static void LogResult()
        {
            string message = $"[Silk Touch] Deploy Scriptables finished. Created: {created.Count}, skipped (already exist): {skipped.Count}, found elsewhere: {foundElsewhere.Count}, errors: {errors.Count}.";

            if (created.Count > 0)
            {
                message += "\nCreated:\n" + string.Join("\n", created);
            }

            if (skipped.Count > 0)
            {
                message += "\nSkipped:\n" + string.Join("\n", skipped);
            }

            if (foundElsewhere.Count > 0)
            {
                message += "\nFound elsewhere (reused, not duplicated):\n" + string.Join("\n", foundElsewhere);
            }

            if (errors.Count > 0)
            {
                message += "\nErrors:\n" + string.Join("\n", errors);
                Debug.LogError(message);
            }
            else
            {
                Debug.Log(message);
            }
        }

        private static void ShowResultDialog()
        {
            string message = $"Created: {created.Count}\nSkipped (already exist): {skipped.Count}\nFound elsewhere: {foundElsewhere.Count}\nErrors: {errors.Count}";
            if (errors.Count > 0)
            {
                message += "\n\n" + string.Join("\n", errors);
            }

            EditorUtility.DisplayDialog("Deploy Scriptables", message, "OK");
        }
    }
}

#endif
