using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

#if UNITY_EDITOR
using UnityEditor;
#endif

using UnityEngine;

namespace SilkTouch.Managers.Data
{
    using Tools;
    using Localization;
    using Helper = StorageSaveLoadHelper;

    public enum DataLoadState
    {
        NotLoaded,

        /// <summary>Loaded from disk, or nothing was saved yet (first run): safe to use and to save.</summary>
        Loaded,

        /// <summary>Saved data exists but couldn't be read. Saving is blocked so the file stays as it is.</summary>
        Failed
    }

    public interface IDataManager : IBaseManager
    {
        IStaticData StaticData { get; }
        IDynamicData DynamicData { get; }

        DataLoadState LoadState { get; }

        /// <summary>Why loading failed (with the file path), when <see cref="LoadState"/> is Failed.</summary>
        string LoadError { get; }

        /// <summary>Raised when a save throws (disk full, IO error...). The previous file is untouched in that case.</summary>
        event Action<Exception> SaveFailed;

        /// <summary>Saves now. False if saving is blocked (data not loaded) or failed.</summary>
        bool TrySaveData();

        void ForceSaveData();
    }

    public interface IDynamicData
    {
        public BaseGameData GameData { get; set; }

        public BaseSettingsData Settings { get; }
    }

    public interface IStaticData
    {
        public string DynamicDataLocation { get; }
        public BaseGameDataScriptableWrapper DefaultBaseGameData { get; }
        public LocalizationData LocalizationData { get; }
        public BaseGameBalanceData Balance { get; }
    }

    public abstract class CoreDataManager<TStatic, TDynamic> : BaseManager, IDataManager where TStatic : IStaticData where TDynamic : IDynamicData, new()
    {
#pragma warning disable
        [SerializeField] private TStatic staticData;
        [SerializeField][CombinedStorage] private TDynamic dynamicData;
#pragma warning restore

        public override Type ManagerType => typeof(IDataManager);

        public override bool IsFunctional => true;

        /// <summary>
        /// Data for stable setting, like default settings, URLs, non-changable enemy damage,
        /// constants, something, that you not change after build
        /// </summary>
        public IStaticData StaticData => staticData;

        /// <summary>
        /// Data for changable values, like money, score, count of boosts, power ups, etc
        /// </summary>
        public IDynamicData DynamicData => dynamicData;

        #region Uniny functions

#if UNITY_EDITOR
        [ContextMenu("Open saves folder")]
        private void OpenSavesFolder()
        {
            EditorUtility.RevealInFinder(SaverLoaderModule.StandardSavesPath);
        }

        [ContextMenu("DebugData")]
        private void DebugData()
        {
            Debug.Log("data today date ticks:" + DateTime.UtcNow.Date.Ticks);
            Debug.Log("data today ticks:" + DateTime.UtcNow.Ticks);
        }
#endif

        public DataLoadState LoadState { get; private set; } = DataLoadState.NotLoaded;

        public string LoadError { get; private set; }

        public event Action<Exception> SaveFailed;

        public void ForceSaveData()
        {
            TrySaveData();
        }

        public bool TrySaveData()
        {
            if (LoadState != DataLoadState.Loaded)
            {
                Debug.LogWarning($"[Data] Save skipped: data is {LoadState}, the saved files are left untouched.");
                return false;
            }

            try
            {
                SaveDynamicData();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Data] Save failed, previous save is kept: {e}");
                SaveFailed?.Invoke(e);
                return false;
            }
        }

        private void OnApplicationQuit()
        {
            TrySaveData();
        }

        private void OnApplicationPause(bool pause)
        {
            if (pause)
            {
                TrySaveData();
            }
        }

        #endregion Uniny functions

        #region protected functions

#pragma warning disable

        protected override async Task<bool> OnInit()
        {
            if (!IsInit)
            {
                try
                {
                    LoadDynamicData();
                    BaseGameData loaded = dynamicData.GameData;
                    if (loaded != null && !loaded.IsValid(out string reason))
                    {
                        throw new DataLoadException(staticData.DynamicDataLocation, $"Saved data in '{staticData.DynamicDataLocation}' is not valid: {reason}.");
                    }
                    LoadState = DataLoadState.Loaded;
                }
                catch (Exception e)
                {
                    // Not rethrown: boot goes on so the main manager can show the problem instead of a dead screen.
                    LoadState = DataLoadState.Failed;
                    LoadError = e is DataLoadException ? e.Message : $"Saved data is corrupt ({e.GetType().Name}: {e.Message})";
                    Debug.LogError($"[Data] Loading failed, saving is blocked: {e}");
                }
                staticData.LocalizationData.InitDictionary();
            }

            return true;
        }

#pragma warning restore

        #endregion protected functions

        #region private functions

        protected virtual void OnBeforeSave()
        {
            dynamicData.GameData?.BeforeSaveData();
        }

        protected virtual void OnAfterLoading()
        {
            dynamicData.GameData?.AfterLoadingData();
        }

        private void SaveDynamicData()
        {
            OnBeforeSave();
            FieldInfo dynamicDataField = typeof(CoreDataManager<TStatic, TDynamic>).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault(x => x.Name == "dynamicData");
            if (dynamicDataField != null)
            {
                if (dynamicDataField.GetCustomAttribute<CombinedStorage>() != null)
                {
                    MakeDifferentSave(staticData.DynamicDataLocation, dynamicDataField, dynamicData);
                }
                else
                {
                    Helper.StorageSaveFunctions[Storage.StoragePathType.playerPrefs](staticData.DynamicDataLocation, JsonUtility.ToJson(dynamicData));
                    PlayerPrefs.Save();
                }
            }
        }

        /// <summary>
        /// Turns one [Storage] field value (game data, settings...) into the string that is written to its storage.
        /// Default: JsonUtility. Override to use another serializer for some types (e.g. a code-generated one for
        /// data with reactive fields, which JsonUtility silently drops). Must stay symmetric with
        /// <see cref="DeserializeStorageValue"/>.
        /// </summary>
        protected virtual string SerializeStorageValue(Type fieldType, object value)
        {
            return JsonUtility.ToJson(value);
        }

        /// <summary>Reverse of <see cref="SerializeStorageValue"/>. Throw on invalid content: it is reported as a failed load.</summary>
        protected virtual object DeserializeStorageValue(Type fieldType, string serialized)
        {
            return JsonUtility.FromJson(serialized, fieldType);
        }

        /// <summary>
        /// Check of the raw saved text before it is deserialized. Default: game data must be a JSON object with fields
        /// (<see cref="SavedContent.LooksLikeData"/>); other storages (settings...) are not checked.
        /// Override if the project's serializer writes something else. False makes the load fail.
        /// </summary>
        protected virtual bool IsUsableSavedContent(Type fieldType, string serialized, out string reason)
        {
            reason = null;
            return !typeof(BaseGameData).IsAssignableFrom(fieldType) || SavedContent.LooksLikeData(serialized, out reason);
        }

        private void MakeDifferentSave<T>(string currentPath, FieldInfo field, T data)
        {
            IEnumerable<FieldInfo> fields = field.FieldType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(x => x.GetCustomAttribute<SerializeField>() != null && x.GetCustomAttribute<Storage>() != null);
            foreach (FieldInfo item in fields)
            {
                if (item.GetCustomAttribute<CustomStorage>() != null)
                {
                    Helper.CustomStorageSaveFunctions[item.GetCustomAttribute<CustomStorage>().type]
                        (currentPath + "/" + item.Name, item, item.GetValue(data) ?? Activator.CreateInstance(item.FieldType));
                }
                else
                {
                    Helper.StorageSaveFunctions[item.GetCustomAttribute<Storage>().type](
                        currentPath + "/" + item.GetCustomAttribute<Storage>().Path,
                        SerializeStorageValue(item.FieldType, item.GetValue(data) ?? Activator.CreateInstance(item.FieldType)));
                }
            }

            IEnumerable<FieldInfo> fieldsCombined = field.FieldType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(x => x.GetCustomAttribute<SerializeField>() != null && x.GetCustomAttribute<CombinedStorage>() != null);
            foreach (FieldInfo item in fieldsCombined)
            {
                MakeDifferentSave(currentPath + "/" + item.Name, item, item.GetValue(data) ?? Activator.CreateInstance(item.FieldType));
            }
        }

        private void LoadDynamicData()
        {
            FieldInfo dynamicDataField = typeof(CoreDataManager<TStatic, TDynamic>).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault(x => x.Name == "dynamicData");
            if (dynamicDataField != null)
            {
                if (dynamicDataField.GetCustomAttribute<CombinedStorage>() != null)
                {
                    dynamicData = (TDynamic)MakeDifferentLoad(staticData.DynamicDataLocation, dynamicDataField);
                }
                else
                {
                    LoadOrCreateData(ref dynamicData, staticData.DynamicDataLocation);
                }
            }

            OnAfterLoading();
        }

        private object MakeDifferentLoad(string currentPath, FieldInfo field)
        {
            object data = Activator.CreateInstance(field.FieldType);
            IEnumerable<FieldInfo> fields = field.FieldType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(x => x.GetCustomAttribute<SerializeField>() != null && x.GetCustomAttribute<Storage>() != null);
            foreach (FieldInfo item in fields)
            {
                if (item.GetCustomAttribute<CustomStorage>() != null)
                {
                    item.SetValue(data, Helper.CustomStorageLoadFunctions[item.GetCustomAttribute<CustomStorage>().type]
                        (currentPath + "/" + item.Name, item));
                }
                else
                {
                    string location = currentPath + "/" + item.GetCustomAttribute<Storage>().Path;
                    string jsonValue = Helper.StorageLoadFunctions[item.GetCustomAttribute<Storage>().type](location);
                    if (!string.IsNullOrEmpty(jsonValue))
                    {
                        if (!IsUsableSavedContent(item.FieldType, jsonValue, out string reason))
                        {
                            throw new DataLoadException(location, $"Saved data '{location}' can't be used: {reason}.");
                        }
                        object insertingValue = DeserializeStorageValue(item.FieldType, jsonValue);
                        item.SetValue(data, insertingValue);
                    }
                }
            }

            IEnumerable<FieldInfo> fieldsCombined = field.FieldType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(x => x.GetCustomAttribute<SerializeField>() != null && x.GetCustomAttribute<CombinedStorage>() != null);
            foreach (FieldInfo item in fieldsCombined)
            {
                item.SetValue(data, MakeDifferentLoad(currentPath + "/" + item.Name, item));
            }

            return data;
        }

        private static void LoadOrCreateData<T>(ref T value, string location) where T : new()
        {
            string data = PlayerPrefs.GetString(location, "");
            value = data != "" ? JsonUtility.FromJson<T>(data) : new T();
        }

        #endregion private functions
    }


}