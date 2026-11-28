using System;

namespace SilkTouch.Managers.Data
{
    /// <summary>
    /// Saved data exists but can't be used (unreadable / empty / corrupt). Thrown instead of returning "no data",
    /// so the app never starts on default data on top of a real save.
    /// </summary>
    public class DataLoadException : Exception
    {
        public string FilePath { get; }

        public DataLoadException(string filePath, string message, Exception inner = null) : base(message, inner)
        {
            FilePath = filePath;
        }
    }
}
