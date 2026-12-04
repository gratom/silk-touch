using System;

namespace SilkTouch.Tools
{
    /// <summary>
    /// One-shot callbacks: take the action out of its field (the field becomes null), then call it.
    /// For "do this when you are done" callbacks a caller puts into a window or a component — they must run once
    /// and must not survive into the next use. Clearing first also makes it safe when the action itself
    /// shows / hides things that clear or set the same field again.
    /// <code>OneShot.Invoke(ref onBack);   // or: if (!OneShot.Invoke(ref onBack)) DefaultBack();</code>
    /// </summary>
    public static class OneShot
    {
        /// <returns>True if there was an action to call.</returns>
        public static bool Invoke(ref Action action)
        {
            Action taken = Take(ref action);
            taken?.Invoke();
            return taken != null;
        }

        /// <returns>True if there was an action to call.</returns>
        public static bool Invoke<T>(ref Action<T> action, T value)
        {
            Action<T> taken = Take(ref action);
            taken?.Invoke(value);
            return taken != null;
        }

        /// <summary>The action, with its field cleared (to call it later, e.g. after hiding a window).</summary>
        public static T Take<T>(ref T action) where T : Delegate
        {
            T taken = action;
            action = null;
            return taken;
        }
    }
}
