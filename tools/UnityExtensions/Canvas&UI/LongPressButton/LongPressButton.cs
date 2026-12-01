#if UI_TMP
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace SilkTouch.Tools
{
    /// <summary>
    /// A button that fires only after being held for <see cref="HoldDuration"/> seconds — like <see cref="Button"/>,
    /// but the "click" needs time. Meant for destructive / committing actions (save, delete, reset).
    ///
    /// Two independent state axes:
    /// - <see cref="SelectableExpansion.SelectableState"/> from the base: hover / press / select / disabled
    ///   (drives the usual Selectable transition: color tint, sprite swap, animation);
    /// - <see cref="HoldState"/>: Idle → Holding → Completed. Releasing the pointer (or leaving the button while
    ///   holding) goes back to Idle; Completed stays until the pointer is released.
    ///
    /// What the button looks like in each state is data (<see cref="LongPressStateView"/>), applied by the button
    /// itself; the UnityEvents are only for reacting (save, sound, ...), not for switching the visuals.
    /// Time runs on unscaled time, so the button works while the game is paused.
    /// Everything that happens on a transition is virtual, so a project can override the behaviour or the look.
    /// </summary>
    [AddComponentMenu("UI/Long Press Button", 31)]
    public class LongPressButton : SelectableExpansion
    {
        public enum HoldState
        {
            Idle,
            Holding,
            Completed
        }

        /// <summary>Which view is shown: the hold state, or Disabled when the button is not interactable.</summary>
        public enum ViewState
        {
            Idle,
            Holding,
            Completed,
            Disabled
        }

        [Serializable]
        public class HoldStateEvent : UnityEvent<HoldState>
        {
        }

        [Serializable]
        public class ProgressEvent : UnityEvent<float>
        {
        }

        [Tooltip("How long (seconds, unscaled) the pointer must be held down to trigger.")]
        [FormerlySerializedAs("durationThreshold")]
        [SerializeField, Min(0.01f)] private float holdDuration = 1f;

        [Tooltip("Text (TMP or legacy) whose text / color the state views change. Optional.")]
        [FormerlySerializedAs("text")]
        [SerializeField] private Graphic label;

        [Tooltip("Image whose fillAmount shows the hold progress. Optional.")]
        [SerializeField] private Image progressImage;

        [Tooltip("Slider whose normalized value shows the hold progress. Optional.")]
        [SerializeField] private Slider progressSlider;

        [SerializeField] private LongPressStateView idleView = new LongPressStateView();
        [SerializeField] private LongPressStateView holdingView = new LongPressStateView();
        [SerializeField] private LongPressStateView completedView = new LongPressStateView();
        [SerializeField] private LongPressStateView disabledView = new LongPressStateView();

        [Tooltip("The pointer went down and holding started.")]
        public UnityEvent onLongPressStart = new UnityEvent();

        [Tooltip("Held long enough: the button's \"click\".")]
        public UnityEvent onLongPressComplete = new UnityEvent();

        [Tooltip("Released (or left the button) before the hold completed.")]
        public UnityEvent onLongPressCancel = new UnityEvent();

        [Tooltip("Pressed while the button is not interactable (e.g. to explain why it is disabled).")]
        public UnityEvent onPressedWhileDisabled = new UnityEvent();

        [Tooltip("Hold progress, 0..1, every frame while holding.")]
        public ProgressEvent onProgress = new ProgressEvent();

        public HoldStateEvent onHoldStateChanged = new HoldStateEvent();

        private int activePointerId = int.MinValue;
        private float heldTime;
        private bool isDisabling;

        public HoldState CurrentHoldState { get; private set; } = HoldState.Idle;

        /// <summary>0..1, how far the current hold is.</summary>
        public float Progress { get; private set; }

        public ViewState CurrentViewState => IsInteractable() ? (ViewState)CurrentHoldState : ViewState.Disabled;

        public float HoldDuration
        {
            get => holdDuration;
            set => holdDuration = Mathf.Max(0.01f, value);
        }

        public Graphic Label => label;

        public LongPressStateView GetView(ViewState state)
        {
            switch (state)
            {
                case ViewState.Idle:
                    return idleView;
                case ViewState.Holding:
                    return holdingView;
                case ViewState.Completed:
                    return completedView;
                case ViewState.Disabled:
                    return disabledView;
                default:
                    throw new ArgumentOutOfRangeException(nameof(state), state, null);
            }
        }

        #region unity

        protected override void Start()
        {
            base.Start();
            if (Application.isPlaying)
            {
                RefreshView(true);
            }
        }

        protected override void OnDisable()
        {
            // a hold never survives the object being turned off; no events, the press just did not happen
            activePointerId = int.MinValue;
            heldTime = 0;
            Progress = 0;
            CurrentHoldState = HoldState.Idle;
            isDisabling = true;
            try
            {
                // Selectable clears its state here (→ OnSelectableStateChanged); no view changes while the
                // hierarchy is being deactivated: OnEnable re-applies the view.
                base.OnDisable();
            }
            finally
            {
                isDisabling = false;
            }
        }

        protected virtual void Update()
        {
            if (CurrentHoldState != HoldState.Holding)
            {
                return;
            }

            heldTime += Time.unscaledDeltaTime;
            SetProgress(Mathf.Clamp01(heldTime / holdDuration));
            if (heldTime >= holdDuration)
            {
                SetHoldState(HoldState.Completed);
                OnHoldCompleted();
            }
        }

        protected override void OnSelectableStateChanged(SelectableState state, bool instant)
        {
            base.OnSelectableStateChanged(state, instant);
            if (!Application.isPlaying || isDisabling)
            {
                return; // edit mode: the inspector previews views explicitly, nothing is changed behind its back
            }

            if (!IsInteractable() && CurrentHoldState != HoldState.Idle)
            {
                // turned off mid-hold: the hold is over
                bool wasHolding = CurrentHoldState == HoldState.Holding;
                ResetHold();
                if (wasHolding)
                {
                    OnHoldCanceled();
                }
            }

            RefreshView(instant);
        }

        #endregion

        #region pointer

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            if (!IsInteractable())
            {
                OnPressedWhileDisabled();
                return;
            }

            if (CurrentHoldState != HoldState.Idle)
            {
                return; // another pointer already holds it
            }

            activePointerId = eventData.pointerId;
            heldTime = 0;
            SetProgress(0);
            SetHoldState(HoldState.Holding);
            OnHoldStarted();
        }

        public override void OnPointerUp(PointerEventData eventData)
        {
            base.OnPointerUp(eventData);
            if (eventData.pointerId != activePointerId)
            {
                return;
            }

            ReleaseHold();
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            // leaving the button cancels a hold in progress; a completed hold waits for the release
            if (eventData.pointerId == activePointerId && CurrentHoldState == HoldState.Holding)
            {
                ReleaseHold();
            }
        }

        #endregion

        #region overridable behaviour

        /// <summary>The pointer is up (or left the button while holding): back to Idle.</summary>
        protected virtual void ReleaseHold()
        {
            bool wasHolding = CurrentHoldState == HoldState.Holding;
            ResetHold();
            if (wasHolding)
            {
                OnHoldCanceled();
            }
        }

        protected virtual void OnHoldStarted()
        {
            onLongPressStart?.Invoke();
        }

        protected virtual void OnHoldCompleted()
        {
            onLongPressComplete?.Invoke();
        }

        protected virtual void OnHoldCanceled()
        {
            onLongPressCancel?.Invoke();
        }

        protected virtual void OnPressedWhileDisabled()
        {
            onPressedWhileDisabled?.Invoke();
        }

        protected virtual void OnHoldStateChanged(HoldState state)
        {
            onHoldStateChanged?.Invoke(state);
        }

        /// <summary>
        /// Applies a state's look: label text / color, background (target graphic) color, and the objects to show.
        /// Every object listed in any view is managed: on in the views that list it, off in the others.
        /// Objects not listed anywhere are never touched.
        /// </summary>
        protected virtual void ApplyView(ViewState state, LongPressStateView view, bool instant)
        {
            if (label != null)
            {
                if (view.setLabelText)
                {
                    SetLabelText(view.labelText);
                }
                if (view.setLabelColor)
                {
                    label.color = view.labelColor;
                }
            }

            if (view.setBackgroundColor && targetGraphic != null)
            {
                targetGraphic.color = view.backgroundColor;
            }

            foreach (GameObject managed in ManagedObjects())
            {
                bool on = view.show != null && Array.IndexOf(view.show, managed) >= 0;
                if (managed.activeSelf != on)
                {
                    managed.SetActive(on);
                }
            }
        }

        protected virtual void ApplyProgress(float progress)
        {
            if (progressImage != null)
            {
                progressImage.fillAmount = progress;
            }
            if (progressSlider != null)
            {
                progressSlider.SetValueWithoutNotify(Mathf.Lerp(progressSlider.minValue, progressSlider.maxValue, progress));
            }
        }

        protected virtual void SetLabelText(string value)
        {
            switch (label)
            {
                case TMP_Text tmp:
                    tmp.text = value;
                    break;
                case Text legacy:
                    legacy.text = value;
                    break;
            }
        }

        #endregion

        #region state

        private void SetHoldState(HoldState state)
        {
            if (CurrentHoldState == state)
            {
                return;
            }

            CurrentHoldState = state;
            RefreshView(false);
            OnHoldStateChanged(state);
        }

        private void ResetHold()
        {
            activePointerId = int.MinValue;
            heldTime = 0;
            SetProgress(0);
            SetHoldState(HoldState.Idle);
        }

        private void SetProgress(float progress)
        {
            Progress = progress;
            ApplyProgress(progress);
            onProgress?.Invoke(progress);
        }

        private void RefreshView(bool instant)
        {
            ViewState state = CurrentViewState;
            ApplyView(state, GetView(state), instant);
        }

        private IEnumerable<GameObject> ManagedObjects()
        {
            HashSet<GameObject> seen = new HashSet<GameObject>();
            foreach (LongPressStateView view in new[] { idleView, holdingView, completedView, disabledView })
            {
                if (view?.show == null)
                {
                    continue;
                }
                foreach (GameObject go in view.show)
                {
                    if (go != null && seen.Add(go))
                    {
                        yield return go;
                    }
                }
            }
        }

        #endregion

#if UNITY_EDITOR
        /// <summary>Editor only: show a state's look (and a progress) without playing. Used by the inspector.</summary>
        internal void EditorPreview(ViewState state, float progress)
        {
            ApplyView(state, GetView(state), true);
            ApplyProgress(progress);
        }

        /// <summary>Every object a preview can touch, for Undo.</summary>
        internal List<UnityEngine.Object> EditorPreviewTargets()
        {
            List<UnityEngine.Object> targets = new List<UnityEngine.Object>();
            foreach (GameObject go in ManagedObjects())
            {
                targets.Add(go);
            }
            if (label != null)
            {
                targets.Add(label);
            }
            if (targetGraphic != null)
            {
                targets.Add(targetGraphic);
            }
            if (progressImage != null)
            {
                targets.Add(progressImage);
            }
            if (progressSlider != null)
            {
                targets.Add(progressSlider);
            }
            return targets;
        }

        internal Image EditorProgressImage => progressImage;
        internal Slider EditorProgressSlider => progressSlider;

        internal void EditorSetup(Graphic label, Image progressImage, LongPressStateView idle, LongPressStateView holding,
            LongPressStateView completed, LongPressStateView disabled)
        {
            this.label = label;
            this.progressImage = progressImage;
            idleView = idle;
            holdingView = holding;
            completedView = completed;
            disabledView = disabled;
        }
#endif
    }

    /// <summary>How a <see cref="LongPressButton"/> looks in one state. Each part is applied only if its flag is on.</summary>
    [Serializable]
    public class LongPressStateView
    {
        public bool setLabelText;
        public string labelText = "";

        public bool setLabelColor;
        public Color labelColor = Color.white;

        [Tooltip("Color of the Selectable's Target Graphic. The Selectable transition (color tint) still multiplies on top.")]
        public bool setBackgroundColor;
        public Color backgroundColor = Color.white;

        [Tooltip("Objects active only in this state (every object listed in any state is turned off in the others).")]
        public GameObject[] show = Array.Empty<GameObject>();
    }
}
#endif
