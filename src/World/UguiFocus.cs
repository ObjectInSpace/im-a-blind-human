using System;
using MelonLoader;
using NoImNotAHumanAccess.Interop;

namespace NoImNotAHumanAccess.World
{
    /// <summary>
    /// Context-agnostic uGUI keyboard-focus keeper for the main menu and ANY panel opened from it (Settings,
    /// Collection, Credits, Gacha, …). Two problems it solves, both because the game only does these handoffs for
    /// controller, not keyboard:
    ///
    ///   1. DEAD ARROWS: uGUI keyboard navigation only flows once a Selectable is current. If nothing is selected,
    ///      arrows do nothing — so we select the first active+interactable control.
    ///   2. STUCK FOCUS ON PANEL OPEN: when you activate a menu button that opens a sub-panel, focus stays on the
    ///      button (still "valid"), so arrows would navigate the wrong panel. We detect that a panel opened/closed —
    ///      the set of active selectables CHANGED — and move focus into the new panel's first control.
    ///
    /// PANEL-AGNOSTIC by design: we don't know or special-case any panel. We watch the COUNT of active+interactable
    /// <c>UnityEngine.UI.Selectable</c>s; when it changes (a panel opened or closed), we refocus the first active
    /// selectable that isn't the current selection. That handles Settings, Collection, Credits, back-to-root, etc.
    /// uniformly. After the refocus, native uGUI nav + <see cref="Menus.MenuNarrator"/> drive everything.
    ///
    /// Only invoked while the mod is in a menu context it owns (see AccessMod routing). Zenject-free; all via raw Unity
    /// statics: <c>EventSystem.current</c>, <c>Selectable.allSelectablesArray</c>, <c>EventSystem.SetSelectedGameObject</c>.
    /// </summary>
    public sealed class UguiFocus
    {
        private bool _resolved;
        private IntPtr _eventSystemClass, _getCurrentES, _setSelected, _getCurrentSelected;
        private IntPtr _selectableClass, _getAllArray, _getInteractable, _getGameObject;
        private IntPtr _mainMenuViewClass; // for honoring the game's designated initial selection on the main menu

        private readonly System.Collections.Generic.HashSet<IntPtr> _prevActive = new(); // active selectables last tick
        private bool _havePrev;
        private IntPtr _lastSelected;        // the control we last set (for new-panel detection + log de-dupe)
        private IntPtr _lastLoggedSelection; // de-dupe the focus log so per-frame restores of a held selection stay quiet

        /// <summary>Keep keyboard focus sensible in menus. Call each tick while in a menu context.
        /// <para>The invariant (learned from the pause-menu bug, 2026-06-08): a native uGUI menu needs a VALID Selectable
        /// to be <c>EventSystem.currentSelectedGameObject</c> at all times, or arrows (Navigate) and Enter (Submit) have
        /// nothing to act on. The game enables the UI action map itself; our only job is to keep a selection alive. Menu
        /// owners routinely NULL the selection each frame (the pause menu's ResetFocus path; the phone disabling its
        /// buttons after a call), so we RE-ASSERT it the same frame it's cleared — unconditionally, no flag needed. The
        /// only throttle left is on the LOG, not the selection (we re-select silently while holding a cleared selection
        /// in place; we only log when the target actually changes), so this is cheap to run every tick in every context.
        /// It's a no-op in the mod-driven contexts (RoomPhoto/Fridge/Radio) where there are no active uGUI Selectables to
        /// land on, so it can't compete with the mod's own arrow stepping there.</para></summary>
        /// <param name="restrictToComponentClass">When non-zero, only Selectables whose GameObject carries this component
        /// are eligible (used by the phone, which must land on a <c>PhoneButtonView</c> dial key, never another control).
        /// Zero (the default) considers all active+interactable Selectables — the right behavior for ordinary menus.</param>
        public void EnsureSelection(IntPtr restrictToComponentClass = default)
        {
            try
            {
                EnsureResolved();
                IntPtr es = Il2CppRaw.InvokeStaticObjectGetter(_getCurrentES);
                if (es == IntPtr.Zero) return;

                // Snapshot the active+interactable selectables (in array order) this tick.
                var active = ActiveSelectables(restrictToComponentClass);

                // The controls that are NEWLY active vs last tick = the panel that just opened. Its FIRST control (in
                // array order) is where focus should land. This is panel-agnostic and correct even when the main-menu
                // buttons stay active behind the panel (they're not "new", so they're excluded). Closing a panel adds
                // no new controls → newFirst is zero → we fall back to keeping/repairing the current selection.
                IntPtr newFirst = IntPtr.Zero;
                if (_havePrev)
                {
                    foreach (IntPtr go in active)
                        if (!_prevActive.Contains(go)) { newFirst = go; break; }
                }

                _prevActive.Clear();
                foreach (IntPtr go in active) _prevActive.Add(go);
                _havePrev = true;

                IntPtr current = Il2CppRaw.InvokeObjectGetter(es, _getCurrentSelected);
                // A selection is only VALID if it's still active AND still in the active+interactable set. The second
                // check matters: a control can stay active-in-hierarchy while becoming NON-interactable (e.g. the phone
                // disables every dial button the moment you press Call). uGUI won't navigate off a disabled-but-selected
                // control, so arrows wedge. Treating it as invalid here moves focus to a usable control and unsticks them.
                // IsAlive first: after an alt-tab the currently-selected GameObject can be one Unity just destroyed, and
                // GetGameObjectActiveInHierarchy would fault on it (same native crash as the array walk above).
                bool currentValid = current != IntPtr.Zero
                    && Il2CppRaw.IsAlive(current)
                    && Il2CppRaw.GetGameObjectActiveInHierarchy(current)
                    && active.Contains(current);

                IntPtr target;
                bool usedMenuDefault = false;
                if (newFirst != IntPtr.Zero && current != newFirst)
                    target = newFirst;                 // a panel just opened → jump into it
                else if (!currentValid && _lastSelected != IntPtr.Zero && active.Contains(_lastSelected))
                    // The owner cleared the selection but the control the player was on is still usable: put them back
                    // on it. The main menu's CR/Trioskaz buttons do this (the game nulls the selection for keyboard,
                    // then opens the Steam overlay); falling through to the menu default moved the player to New Game,
                    // so a second Enter started a new game. (Pointer comparison only, so a stale value is safe.)
                    target = _lastSelected;
                else if (!currentValid)
                {
                    // Nothing selected (menu just appeared). The game designates an initial selection per menu (it
                    // applies it for controller, not keyboard); on the main-menu root that's the New Game button.
                    // Honor it so focus lands where the player expects rather than on whatever happens to be first in
                    // the unordered allSelectablesArray (which is the CAR/Discord button). If that control isn't
                    // currently active+interactable (e.g. a sub-panel replaced the root), fall back to first control.
                    IntPtr menuDefault = MainMenuDefaultSelection(active);
                    if (menuDefault != IntPtr.Zero) { target = menuDefault; usedMenuDefault = true; }
                    else target = active.Count > 0 ? active[0] : IntPtr.Zero;
                }
                else
                {
                    _lastSelected = current;           // valid selection, no new panel → leave it to native nav
                    return;
                }

                if (target == IntPtr.Zero) return;
                // We ALWAYS re-assert when the current selection is invalid (the owner cleared it / it went
                // non-interactable) — that's the self-heal that keeps arrows + Enter alive. The "same target as last
                // frame" case is exactly the per-frame restore of a selection the game keeps nulling, so we must NOT
                // skip it. We do skip a redundant set only when the selection is ALREADY valid and unchanged (handled by
                // the early return above), so the SetSelectedGameObject below is never wasted on an already-correct state.
                Il2CppRaw.SetSelectedGameObject(es, _setSelected, target);
                bool restoredSame = target == _lastSelected; // re-asserting the same control the game cleared
                _lastSelected = target;
                string what = newFirst != IntPtr.Zero ? "new panel's first control"
                            : usedMenuDefault ? "menu's designated first control (New Game)"
                            : restoredSame ? "re-asserted cleared selection"
                            : "first control";
                // Log only when the target actually changes, so the per-frame restore of a held selection stays quiet.
                if (target != _lastLoggedSelection)
                {
                    MelonLogger.Msg($"[UguiFocus] focus → {what} (active={active.Count}).");
                    _lastLoggedSelection = target;
                }
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[UguiFocus] EnsureSelection threw: {e.Message}");
            }
        }

        /// <summary>The GameObject currently focused on <c>EventSystem.current</c>, or <see cref="IntPtr.Zero"/> if none
        /// (or the EventSystem is unavailable). Lets callers that own a specialized control (the phone's Enter→press)
        /// read the focused control through the single focus authority instead of re-resolving the EventSystem.</summary>
        public IntPtr CurrentSelected()
        {
            try
            {
                EnsureResolved();
                IntPtr es = Il2CppRaw.InvokeStaticObjectGetter(_getCurrentES);
                if (es == IntPtr.Zero) return IntPtr.Zero;
                return Il2CppRaw.InvokeObjectGetter(es, _getCurrentSelected);
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[UguiFocus] CurrentSelected threw: {e.Message}");
                return IntPtr.Zero;
            }
        }

        /// <summary>Active + interactable Selectable GameObjects, in <c>allSelectablesArray</c> order. When
        /// <paramref name="restrictToComponentClass"/> is non-zero, only those whose GameObject carries that component
        /// are returned (the phone's dial-button restriction).</summary>
        private System.Collections.Generic.List<IntPtr> ActiveSelectables(IntPtr restrictToComponentClass)
        {
            var list = new System.Collections.Generic.List<IntPtr>();
            if (_selectableClass == IntPtr.Zero || _getAllArray == IntPtr.Zero) return list;
            IntPtr arrayPtr = Il2CppRaw.InvokeStaticObjectGetter(_getAllArray); // Selectable.allSelectablesArray (static)
            foreach (IntPtr sel in Il2CppRaw.ReadObjectArray(arrayPtr))
            {
                if (sel == IntPtr.Zero) continue;
                // LIVENESS GUARD (the menu alt-tab crash): allSelectablesArray is a static Unity-managed list, and on an
                // alt-tab Unity can DESTROY and rebuild the menu's UI while this array still holds the old entries for a
                // frame. A destroyed Selectable keeps its managed wrapper but zeroes its native backing, so invoking
                // get_interactable / get_gameObject on it below is an uncatchable native access violation — the reported
                // "alt-tab away from the menu and back crashes" with no managed exception to log. Re-validate each entry
                // is still a live component before touching it; skip the dead ones. See Il2CppRaw.IsAlive.
                if (!Il2CppRaw.IsAlive(sel)) continue;
                if (_getInteractable != IntPtr.Zero && !Il2CppRaw.InvokeBoolGetter(sel, _getInteractable)) continue;
                IntPtr go = Il2CppRaw.InvokeObjectGetter(sel, _getGameObject);
                if (go == IntPtr.Zero) continue;
                if (!Il2CppRaw.GetGameObjectActiveInHierarchy(go)) continue;
                if (restrictToComponentClass != IntPtr.Zero &&
                    Il2CppRaw.GetComponentRaw(go, restrictToComponentClass) == IntPtr.Zero) continue;
                list.Add(go);
            }
            return list;
        }

        /// <summary>
        /// The GameObject the game designates as the main menu's initial selection (New Game button), but only if it
        /// is currently in <paramref name="active"/> (active + interactable). Returns zero when not on the main-menu
        /// root or the button is unavailable, so the caller falls back to the generic first-control behavior. We find
        /// the single <c>MainMenuView</c> instance and read its <c>_newGameButtonGO</c> field.
        /// </summary>
        private IntPtr MainMenuDefaultSelection(System.Collections.Generic.List<IntPtr> active)
        {
            if (_mainMenuViewClass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr view = Il2CppRaw.FindObjectIncludingInactive(_mainMenuViewClass);
            if (view == IntPtr.Zero) return IntPtr.Zero;
            IntPtr go = Il2CppRaw.ReadObjectField(view, _mainMenuViewClass, "_newGameButtonGO");
            if (go == IntPtr.Zero) return IntPtr.Zero;
            // Only honor it if it's one of the currently selectable controls — guards against the sub-panel case and
            // against selecting a hidden/disabled New Game button.
            return active.Contains(go) ? go : IntPtr.Zero;
        }

        private void EnsureResolved()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                _eventSystemClass = Il2CppRaw.GetClass("UnityEngine.UI.dll", "UnityEngine.EventSystems", "EventSystem");
                if (_eventSystemClass == IntPtr.Zero)
                    _eventSystemClass = Il2CppRaw.GetClass("UnityEngine.UIModule.dll", "UnityEngine.EventSystems", "EventSystem");
                if (_eventSystemClass != IntPtr.Zero)
                {
                    _getCurrentES = Il2CppRaw.GetMethod(_eventSystemClass, "get_current", 0);
                    _setSelected = Il2CppRaw.GetMethod(_eventSystemClass, "SetSelectedGameObject", 1);
                    _getCurrentSelected = Il2CppRaw.GetMethod(_eventSystemClass, "get_currentSelectedGameObject", 0);
                }

                _selectableClass = Il2CppRaw.GetClass("UnityEngine.UI.dll", "UnityEngine.UI", "Selectable");
                if (_selectableClass != IntPtr.Zero)
                {
                    _getAllArray = Il2CppRaw.GetMethod(_selectableClass, "get_allSelectablesArray", 0);
                    _getInteractable = Il2CppRaw.GetMethod(_selectableClass, "get_interactable", 0);
                    _getGameObject = Il2CppRaw.GetMethod(_selectableClass, "get_gameObject", 0);
                }

                _mainMenuViewClass = Il2CppRaw.GetClass("Assembly-CSharp.dll", "_Code.Infrastructure.MainMenu", "MainMenuView");

                MelonLogger.Msg($"[UguiFocus] resolved: eventSystem={_eventSystemClass != IntPtr.Zero} " +
                                $"getCurrentES={_getCurrentES != IntPtr.Zero} selectable={_selectableClass != IntPtr.Zero} " +
                                $"allArray={_getAllArray != IntPtr.Zero} mainMenuView={_mainMenuViewClass != IntPtr.Zero}");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[UguiFocus] EnsureResolved threw: {e.Message}");
            }
        }
    }
}
