using System;
using System.Collections.Generic;
using MelonLoader;
using NoImNotAHumanAccess.Localization;
using NoImNotAHumanAccess.Interop;
using NoImNotAHumanAccess.Speech;

namespace NoImNotAHumanAccess.World
{
    /// <summary>
    /// Keyboard stepping for the FRIDGE item grid — the close-up where the player picks a drink (beer / coffee /
    /// Enerjeka). The grid is a MOUSE-ONLY affordance in the base game: items are highlighted by pointer raycast
    /// (<c>FridgeItemView.OnHover</c>/<c>OnUnhover</c> driven by the EventSystem GraphicRaycaster) and used by click
    /// (<c>FridgeItemView.Use</c>). The game's Navigate (arrows/WASD) action does NOT touch this grid, so a blind
    /// player has no way to select an item — this is keyboard-input gap (3) from docs/input-and-keyboard.md.
    ///
    /// We supply the keyboard equivalent by DRIVING THE GAME'S OWN hover/use methods rather than re-implementing the
    /// fridge: arrows call <c>OnUnhover()</c> on the old selection and <c>OnHover()</c> on the new one for the game's
    /// highlight, and we speak the item's name and descriptions from its <c>FridgeItemController</c>.
    /// Enter calls <c>Use()</c>, the same method the game's click path runs.
    ///
    /// Item set: each beverage TYPE is one <c>FridgeItemController</c> with a stack of <c>FridgeItemView</c>s (a count).
    /// The selectable units are the TYPES, so we enumerate the live <c>FridgeItemView</c>s under the open fridge,
    /// dedupe by <c>ItemType</c> (keeping the first active one per type — that's the one the pointer would hit), and
    /// step those. An empty stack (count 0) has no active view, so it naturally drops out of the list.
    ///
    /// Selection survives list rebuilds by keying on <c>ItemType</c> (int), not the view pointer (the topmost view of a
    /// stack changes as items are consumed). All Zenject-free: the fridge view and its item views are found via
    /// <c>FindObjectsByType</c>. Never throws.
    /// </summary>
    public sealed class FridgeMenu
    {
        private const string GameAsm = "Assembly-CSharp.dll";
        private const string FridgeNs = "_Code.Infrastructure.CloseUps.Views";

        private readonly ISpeechOutput _speech;

        private string _lastFound = string.Empty;
        private const int CockroachType = 100; // EConsumable.Cockroach
        private bool _resolved;
        private IntPtr _itemControllerClass, _getControllerItemType;
        private IntPtr _itemViewClass;     // FridgeItemView
        private IntPtr _getItemType;       // FridgeItemView.get_ItemType  (EConsumable as int)
        private IntPtr _onHover, _onUnhover, _use; // FridgeItemView.OnHover() / OnUnhover() / Use()

        // Current selection keyed by EConsumable so it survives stack/list rebuilds. -1 = nothing selected.
        private int _selectedType = -1;

        public FridgeMenu(ISpeechOutput speech) => _speech = speech;

        /// <summary>Advance the highlight to the next (or previous) drink and let the game's own hover narrate it.</summary>
        public void Cycle(bool backwards)
        {
            try
            {
                EnsureResolved();
                List<Entry> entries = BuildEntries();
                if (entries.Count == 0)
                {
                    _speech.Speak("0/0", interrupt: true);
                    _selectedType = -1;
                    return;
                }

                int cur = entries.FindIndex(e => e.ItemType == _selectedType);
                int idx = MenuStepUtil.NextIndex(cur, entries.Count, backwards);
                Entry sel = entries[idx];

                // Unhover whatever we had highlighted (its view may have changed; re-find by the OLD type).
                if (_selectedType != sel.ItemType)
                {
                    Entry? prev = cur >= 0 ? entries[cur] : (Entry?)null;
                    if (prev.HasValue) Il2CppRaw.InvokeVoid(prev.Value.View, _onUnhover);
                }

                _selectedType = sel.ItemType;
                // OnHover fires the game's visual highlight.
                bool ok = Il2CppRaw.InvokeVoid(sel.View, _onHover);

                // Speak the item OURSELVES: OnHover only scales the picture, it never reaches OnPointerEntered.
                var (drink, description) = ReadItem(sel.ItemType);
                _speech.Speak($"{drink}, {idx + 1}/{entries.Count}. {description}", interrupt: true);
                MelonLogger.Msg($"[FridgeMenu] selected {idx + 1}/{entries.Count}: {drink}. {description} (type={sel.ItemType}, hover threw={!ok}).");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[FridgeMenu] Cycle threw: {e.Message}");
            }
        }

        /// <summary>Use the highlighted drink (the same call the game's click path runs).</summary>
        public void Activate()
        {
            try
            {
                EnsureResolved();
                if (_selectedType < 0) return;

                List<Entry> entries = BuildEntries();
                int idx = entries.FindIndex(e => e.ItemType == _selectedType);
                if (idx < 0)
                {
                    _selectedType = -1;
                    return;
                }

                MelonLogger.Msg($"[FridgeMenu] using type={_selectedType}. Invoking Use()...");
                bool ok = Il2CppRaw.InvokeVoid(entries[idx].View, _use);
                MelonLogger.Msg($"[FridgeMenu] Use() returned (threw={!ok}).");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[FridgeMenu] Activate threw: {e.Message}");
            }
        }

        /// <summary>Reset the selection when the fridge closes, so re-opening starts fresh.</summary>
        public void Reset() => _selectedType = -1;

        /// <summary>The name and descriptions the game shows for a fridge item, in the player's language. They live on the
        /// <c>FridgeItemController</c> for that item type as <c>LocalizedString</c> fields.</summary>
        private (string Name, string Description) ReadItem(int itemType)
        {
            // The game labels the cockroach "???" (name and both descriptions) because the player can see what it is.
            // Say what the picture shows instead.
            if (itemType == CockroachType) return (ConsumableNames.Localized(itemType), string.Empty);

            foreach (IntPtr c in Il2CppRaw.FindObjectsByType(_itemControllerClass, includeInactive: true))
            {
                if (c == IntPtr.Zero || Il2CppRaw.InvokeInt32Getter(c, _getControllerItemType) != itemType) continue;
                string name = Text(c, "_name");
                string description = Loc.Sentences(new[] { Text(c, "_gameplayDescription"), Text(c, "_narrativeDescription") });
                return (name.Length > 0 ? name : ConsumableNames.Localized(itemType), description);
            }
            return (ConsumableNames.Localized(itemType), string.Empty);
        }

        private string Text(IntPtr controller, string field) =>
            CloseUpNarrator.Clean(Il2CppRaw.ResolveLocalizedStringField(controller, _itemControllerClass, field));

        private readonly struct Entry
        {
            public readonly IntPtr View;
            public readonly int ItemType;
            public Entry(IntPtr view, int itemType) { View = view; ItemType = itemType; }
        }

        /// <summary>
        /// The live, selectable drinks: active <c>FridgeItemView</c>s under the open fridge, one per <c>ItemType</c>
        /// (the first active view of each type, mirroring which one the pointer would land on). Ordered by item type so
        /// the cycle order is stable across rebuilds.
        /// </summary>
        private List<Entry> BuildEntries()
        {
            var entries = new List<Entry>();
            if (_itemViewClass == IntPtr.Zero) return entries;

            IntPtr[] views = Il2CppRaw.FindObjectsByType(_itemViewClass, includeInactive: false);
            var seen = new HashSet<int>();
            var found = new List<string>();
            foreach (IntPtr v in views)
            {
                if (v == IntPtr.Zero) continue;
                if (!Il2CppRaw.GetComponentGameObjectActive(v)) continue; // empty stacks have inactive views
                int type = Il2CppRaw.InvokeInt32Getter(v, _getItemType);
                found.Add($"{Il2CppRaw.GetUnityObjectName(Il2CppRaw.GetComponentGameObject(v))}={type}");
                if (type < 0 || !seen.Add(type)) continue; // one entry per beverage type
                entries.Add(new Entry(v, type));
            }
            // The cockroach should show up here as type 100; log what is really there whenever it changes.
            string summary = string.Join(", ", found);
            if (summary != _lastFound) MelonLogger.Msg($"[FridgeMenu] views in the fridge: {summary}.");
            _lastFound = summary;
            entries.Sort((a, b) => a.ItemType.CompareTo(b.ItemType));
            return entries;
        }

        private void EnsureResolved()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                _itemViewClass = Il2CppRaw.GetClass(GameAsm, FridgeNs, "FridgeItemView");
                if (_itemViewClass != IntPtr.Zero)
                {
                    _getItemType = Il2CppRaw.GetMethod(_itemViewClass, "get_ItemType", 0);
                    _onHover = Il2CppRaw.GetMethod(_itemViewClass, "OnHover", 0);
                    _onUnhover = Il2CppRaw.GetMethod(_itemViewClass, "OnUnhover", 0);
                    _use = Il2CppRaw.GetMethod(_itemViewClass, "Use", 0);
                }

                _itemControllerClass = Il2CppRaw.GetClass(GameAsm, FridgeNs, "FridgeItemController");
                if (_itemControllerClass != IntPtr.Zero)
                    _getControllerItemType = Il2CppRaw.GetMethod(_itemControllerClass, "get_ItemType", 0);

                MelonLogger.Msg($"[FridgeMenu] resolved: itemController={_getControllerItemType != IntPtr.Zero} itemView={_itemViewClass != IntPtr.Zero} " +
                                $"getItemType={_getItemType != IntPtr.Zero} onHover={_onHover != IntPtr.Zero} " +
                                $"onUnhover={_onUnhover != IntPtr.Zero} use={_use != IntPtr.Zero}");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[FridgeMenu] EnsureResolved threw: {e.Message}");
            }
        }
    }
}
