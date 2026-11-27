using System.Threading.Tasks;
using UnityEngine;

namespace SilkTouch.Boot
{
    using Managers;
    using Tools;

    [NamedBehavior]
    public class Boot : MonoBehaviour
    {
#pragma warning disable
        [SerializeField] private BootSettings bootSetting;
#pragma warning restore

        #region Unity functions

        private async void Start()
        {
            PreBootProjectSettings();
            await BootSequence();
        }

        private void PreBootProjectSettings()
        {
            Time.timeScale = 1;
        }

        #endregion Unity functions

        #region private functions

        private async Task BootSequence()
        {
            Task initTask = Services.InitAppWith(bootSetting.ManagerContainers);
            Task minTimeTask = Task.Delay(Mathf.Max(0, Mathf.RoundToInt(bootSetting.BootTime * 1000f)));
            await Task.WhenAll(initTask, minTimeTask);

            // Managers finish their own Init() the moment InitAppWith's task completes, but give
            // Unity a couple of frames of margin before handing off to the just-initialized services.
            await Task.Yield();
            await Task.Yield();

            if (bootSetting.NextSceneIndex == 0)
            {
                Debug.Log("Next scene after boot is null, please, check the boot settings.");
                return;
            }

            SceneLoader.LoadScene(bootSetting.NextSceneIndex, () => Services.GetManager<IMainManager>().EntryPoint());
        }

        #endregion private functions
    }
}
