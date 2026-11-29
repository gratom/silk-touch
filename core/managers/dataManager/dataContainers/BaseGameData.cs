using System;
using UnityEngine;

namespace SilkTouch.Managers.Data
{
    /// <summary>
    /// Root of the saved game data.
    ///
    /// "Is this our data?" is decided by content, not by a flag:
    /// - no save on disk -> the default data (StaticData.DefaultBaseGameData) is used;
    /// - a save that can't be read, isn't a JSON object with data in it, or fails <see cref="IsValid"/> -> load fails:
    ///   the app shows an error and nothing is saved over the file. Defaults are never put in place of a real save.
    /// </summary>
    [Serializable]
    public abstract class BaseGameData : IVersionable
    {
        [SerializeField] protected int version;
        public int Version => version;

        public virtual void BeforeSaveData()
        {
        }

        public virtual void AfterLoadingData()
        {
        }

        /// <summary>
        /// Semantic check of data loaded from disk (called after <see cref="AfterLoadingData"/>). Default: valid —
        /// the generic check of the raw content (see SavedContent) already rejects empty / non-object saves.
        /// Override to require what "real data" means for the project (e.g. a non-empty catalog).
        /// Returning false makes the load fail; <paramref name="reason"/> is shown to the user.
        /// </summary>
        public virtual bool IsValid(out string reason)
        {
            reason = null;
            return true;
        }
    }
}
