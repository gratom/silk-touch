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

## Pairing with ZergRush codegen (GameData and other data classes)

silk-touch's own save/data classes (`BaseGameData`, `BaseDynamicData<,>`, ...) stay untagged for ZergRush's
`[GenTask]` codegen — that's the hard-dependency rule above. A consuming project almost always wants its
`GameData` (and the data tree under it) to actually be ZergRush data classes, for `UpdateFrom`/JSON/hash —
this is how that pairing is done in practice (confirmed against a second project doing the same thing):

1. **Run codegen before writing code that calls generated members.** A brand new `[GenTask]` type has no
   `UpdateFrom`/`WriteToJsonString`/etc. until codegen has run for it at least once. Writing code that calls
   those methods *in the same batch* as adding the attribute creates a compile error, which is a real problem:
   Unity's normal codegen path (`GenCodeClassic`) reflects over the already-compiled assemblies, so once the
   project fails to compile it can't see your new types either — a chicken-and-egg lock. (There is an
   out-of-process fallback — `ConsoleGen.exe`, triggered automatically when the project has compile errors —
   that's meant to break this lock by compiling the source itself instead of reflecting over Unity's domain,
   but don't rely on it being set up/working on every machine. Simplest rule: add the `[GenTask]` type and run
   "Code Gen → Run CodeGen" *first*, confirm the project still compiles, then write the code that uses it.)

2. **Every data class needs a target folder** (`[GenInLocalFolder]`, or inherit it) **or it silently generates
   nowhere usable.** With no folder attribute, generation falls back to one shared default context
   (`Assets/zGenerated`); in practice this produced no output at all for us. Give every data class a home next
   to its source instead. The common pattern: one small project-local base class carries the tags once —

   ```csharp
   [GenTask(GenTaskFlags.SimpleDataPack), GenInLocalFolder]
   public partial class BaseData
   {
   }
   ```

   — attributes are inherited, so every other data node just does `public partial class Foo : BaseData { ... }`
   and gets JSON/UpdateFrom/hash/compare for free, generated into an `x_generated` folder next to the file.

3. **The root `GameData` can't use that base class** (it already has to derive from silk-touch's
   `BaseGameData`), so it repeats the same two attributes itself: `[GenTask(GenTaskFlags.SimpleDataPack),
   GenInLocalFolder]` on `public partial class GameData : BaseGameData`.

4. **`BaseGameData.version` needs a shadow property, not a new field.** Codegen only sees members *declared on
   the class itself* (not inherited ones), so `version` — declared on this untagged base — resets to 0 on every
   codegen'd round-trip unless `GameData` re-exposes it under the same name:

   ```csharp
   [GenInclude] private new int version
   {
       get => base.version;
       set => base.version = value;
   }
   ```

   This keeps the JSON key ("version") identical to what `JsonUtility` used to write for the plain field, so old
   saves still read correctly, and `UpdateFrom`/serialization now carry it without any extra code anywhere else.

5. **`Cell<T>`/`ReactiveCollection<T>` fields are invisible to two different serializers**, not just one: Unity's
   `JsonUtility` (the default for `[Storage]` fields, see `DataManager.SerializeStorageValue`/
   `DeserializeStorageValue`) and Unity's own asset/ScriptableObject serializer (used for a hand-authored
   "default game data" asset) both silently drop them — `Cell<T>`'s backing field has no `[SerializeField]`,
   on purpose. Any field that round-trips a `GameData` through JSON — `CoreDataManager`'s own
   `[Storage]` save *and* any project-level named-slot save system — needs to go through ZergRush's own
   `WriteToJsonString()` / `ReadFromJson()` instead; don't assume there is only one such place in a project.
   A "default data" asset's `Cell`/`ReactiveCollection` fields can't be given a real starting value via the
   Inspector either (same reason) — set those defaults in code, not on the asset.

## Pause / CursorGuard — authoritative singleton + watchdog

`Pause` and `CursorGuard` (`tools/UnityExtensions/`) follow the same shape: a static authoritative state (`IsPaused` / `IsLocked`) with a change event, plus a persistent `DontDestroyOnLoad` watchdog MonoBehaviour that re-asserts the correct engine state (`Time.timeScale` / `Cursor.lockState`+`Cursor.visible`) every frame, so any other script that touches that raw Unity API directly gets silently overridden rather than left to win. Use this same pattern for any other singular, global, easily-stomped-on engine state that comes up later — don't reach for a plain static bool + direct API calls scattered across unrelated scripts.
