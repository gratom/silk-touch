using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace SilkTouch.Managers
{
    using Tools;
    using Data;

    public interface IMainManager : IBaseManager
    {
        void EntryPoint();
    }

    public abstract class CoreMainManager : BaseManager, IMainManager
    {
        public override Type ManagerType => typeof(IMainManager);

        public override bool IsFunctional => true;
        public AverageFloat aveFPS = new AverageFloat(60);
        public static float FPS = 60;

        private IDataManager dataManager => Services.GetManager<IDataManager>();

#pragma warning disable

        protected override async Task<bool> OnInit()
        {
            return true;
        }

#pragma warning restore

        public void EntryPoint()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Pause.TimeScaleFollowPause = true;

            if (dataManager.LoadState != DataLoadState.Loaded)
            {
                // Never fall through to CheckAndWarmUpData here: it would put default data in place of the real save.
                OnDataLoadFailed(dataManager.LoadError);
                return;
            }

            dataManager.StaticData.Balance.InitForRuntime();
            CheckAndWarmUpData();
            GameEntryPoint();
        }

        public abstract void GameEntryPoint();

        /// <summary>
        /// Saved data exists but can't be read. Saving is already blocked by the data manager; the app must not
        /// start on default data. Default: a plain full-screen message (no UI prefabs involved, they may depend on data).
        /// </summary>
        protected virtual void OnDataLoadFailed(string error)
        {
            DataLoadErrorScreen.Show(DataLoadErrorText(error));
        }

        protected virtual string DataLoadErrorText(string error)
        {
            return "Saved data can't be read.\n\n" +
                   "Nothing was overwritten: the save file and its .bak copy are left as they are. " +
                   "Close the app and restore the file (or send it to the developer).\n\n" + error;
        }

        protected virtual void Update()
        {
            aveFPS.AddNext(Time.unscaledDeltaTime);
            FPS = aveFPS.AverageIgnoreSpikes().Inv();
        }

        public void CheckAndWarmUpData()
        {
            BaseGameData copy = dataManager.StaticData.DefaultBaseGameData.GetCopyOfData();
            dataManager.DynamicData.GameData = ResolveStartupData(dataManager.DynamicData.GameData, () => copy, out bool createdNew);
            if (createdNew)
            {
                return;
            }

            while (dataManager.DynamicData.GameData.Version < copy.Version)
            {
                SetupTo(dataManager.DynamicData.GameData, copy, new Action<BaseGameData>(x => dataManager.DynamicData.GameData = x));
                dataManager.DynamicData.GameData.AfterLoadingData();
            }
        }

        /// <summary>
        /// Which game data the app starts with. Default data is used ONLY when nothing was loaded (no save yet).
        /// Data that came from disk is always kept: whether it is usable was already decided while loading
        /// (unreadable / empty / <see cref="BaseGameData.IsValid"/> = false -> load failed, the app never gets here).
        /// Format changes go through <see cref="BaseGameData.Version"/> / <see cref="SetupTo"/>.
        /// </summary>
        public static BaseGameData ResolveStartupData(BaseGameData loaded, Func<BaseGameData> createDefault, out bool createdNew)
        {
            if (loaded != null)
            {
                createdNew = false;
                return loaded;
            }

            Debug.Log("[Data] No saved data yet, starting with default data.");
            BaseGameData fresh = createDefault();
            fresh.AfterLoadingData();
            createdNew = true;
            return fresh;
        }

        public abstract void SetupTo(BaseGameData current, BaseGameData latestVersion, Action<BaseGameData> setup);
    }
}