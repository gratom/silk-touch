#if UI_TMP
using System;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SilkTouch.Tools
{
    public class SelectableExpansion : Selectable
    {
        public enum SelectableState
        {
            Normal,

            /// <summary>
            /// The UI object is highlighted.
            /// </summary>
            Highlighted,

            /// <summary>
            /// The UI object is pressed.
            /// </summary>
            Pressed,

            /// <summary>
            /// The UI object is selected
            /// </summary>
            Selected,

            /// <summary>
            /// The UI object cannot be selected.
            /// </summary>
            Disabled
        }

        public event Action<SelectableState> ONStateChange;

        public UnityEvent OnStateNormal;
        public UnityEvent OnStateHighlighted;
        public UnityEvent OnStatePressed;
        public UnityEvent OnStateSelected;
        public UnityEvent OnStateDisabled;

        /// <summary>The last state the Selectable transitioned to (hover / press / select / disabled).</summary>
        public SelectableState CurrentSelectableState { get; private set; }

        /// <summary>
        /// Hook for subclasses: called on every Selectable state transition, after the base transition
        /// (color tint / sprite swap / animation) and before <see cref="ONStateChange"/> and the UnityEvents.
        /// Note: Unity also calls it from OnEnable / OnValidate, so it can run in edit mode.
        /// </summary>
        protected virtual void OnSelectableStateChanged(SelectableState state, bool instant)
        {
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            SelectableState selectableState = (SelectableState)state;
            CurrentSelectableState = selectableState;
            OnSelectableStateChanged(selectableState, instant);
            ONStateChange?.Invoke(selectableState);
            switch (selectableState)
            {
                case SelectableState.Normal:
                    OnStateNormal?.Invoke();
                    break;
                case SelectableState.Highlighted:
                    OnStateHighlighted?.Invoke();
                    break;
                case SelectableState.Pressed:
                    OnStatePressed?.Invoke();
                    break;
                case SelectableState.Selected:
                    OnStateSelected?.Invoke();
                    break;
                case SelectableState.Disabled:
                    OnStateDisabled?.Invoke();
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}
#endif