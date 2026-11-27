# silk-touch conventions

This is a reusable template submodule, shared across projects. Nothing here should take a hard dependency on another project-specific library (e.g. ZergRush) — anything that bridges silk-touch to such a library belongs in the consuming project's own code (`proj/`), not here.

## BaseWindow — reactive bindings socket

Windows derive from `SilkTouch.UI.BaseWindow` (directly, or via `BaseCloseableWindow`). This is a different lineage from ZergRush's `ConnectableMonoBehaviour`/`UIView` — deliberately not merged, so silk-touch stays usable in projects without ZergRush at all.

To still let windows hold live/reactive subscriptions safely, `BaseWindow` exposes a minimal, dependency-free socket:

- `AddConnection(IDisposable connection)` — register a disposable to be torn down automatically.
- Teardown happens inside `Hide()`, right before `OnHide()` runs.

**Rule: any subscription to something that keeps updating over time (a reactive collection/cell/stream, a live table, a timer, anything with an ongoing callback) must be (re)established in `OnShow()`, never in `Awake()`.** `Awake()` only runs once per component lifetime. `Hide()` only deactivates the GameObject — it does NOT unsubscribe plain C# event handlers on its own; those live at the .NET level regardless of the GameObject's active state. Wiring a live subscription once in `Awake()` means it silently keeps running forever, even while the window is hidden — the exact same class of bug as `Cursor`/`Time.timeScale` being touched by code nobody told to stop (see `CursorGuard`/`Pause`).

Whatever the subscribe call returns, feed it into `AddConnection(...)` so `Hide()` can dispose it:

```csharp
protected override void OnShow()
{
    RefreshList();
    AddConnection(saveIds.PresentWithLayout(listRoot, slotPrefab, FillSlot));
}
```

(`saveIds` is a ZergRush `ReactiveCollection<T>` field on the window — a project-level concern. `PresentWithLayout`'s return value is itself a ZergRush `Connections`, which implements `IDisposable`, so disposing it tears down the whole live table. `BaseWindow` itself never references any ZergRush type — only project-level window subclasses do, since they already depend on both libraries.)

This mirrors ZergRush's own `ConnectableMonoBehaviour` idiom (`connections += subscription` on show, `DisconnectAll()` on teardown) one-to-one, just expressed through `Show()`/`Hide()` instead of `OnEnable()`/`OnDisable()`, and without requiring silk-touch to depend on ZergRush's types.

## Pause / CursorGuard — authoritative singleton + watchdog

`Pause` and `CursorGuard` (`tools/UnityExtensions/`) follow the same shape: a static authoritative state (`IsPaused` / `IsLocked`) with a change event, plus a persistent `DontDestroyOnLoad` watchdog MonoBehaviour that re-asserts the correct engine state (`Time.timeScale` / `Cursor.lockState`+`Cursor.visible`) every frame, so any other script that touches that raw Unity API directly gets silently overridden rather than left to win. Use this same pattern for any other singular, global, easily-stomped-on engine state that comes up later — don't reach for a plain static bool + direct API calls scattered across unrelated scripts.
