using System;
using MelonLoader;
using NoImNotAHumanAccess.Dialogue;
using NoImNotAHumanAccess.Interop;
using NoImNotAHumanAccess.Menus;
using NoImNotAHumanAccess.Speech;
using NoImNotAHumanAccess.World;
using UnityEngine;

[assembly: MelonInfo(typeof(NoImNotAHumanAccess.AccessMod), "I'm a Blind Human", "1.0.3", "objectinspace")]
[assembly: MelonGame("Trioskaz", "NoImNotAHuman")]

namespace NoImNotAHumanAccess
{
    /// <summary>
    /// Mod entry point. Native screen-reader output (Phase 0) is proven; current scope adds menu narration
    /// (the focused UI control is spoken as the player navigates with the game's own arrows/Enter/Escape/Tab)
    /// and dialogue narration (a Harmony hook on the game's central subtitle sink speaks each rendered line).
    /// The full navigable AccessibilityNode hierarchy comes next.
    /// </summary>
    public sealed class AccessMod : MelonMod
    {
        private ISpeechOutput? _speech;
        private MenuNarrator? _menuNarrator;
        private DialogueNarrator? _dialogueNarrator;
        private HudNarrator? _hudNarrator;
        private PopupNarrator? _popupNarrator;
        private UpdatePopupNarrator? _updatePopupNarrator;
        private StatusNarrator? _statusNarrator;
        private CorpseNarrator? _corpseNarrator;
        private ActionMenu? _actionMenu;
        private FridgeMenu? _fridgeMenu;
        private RadioMenu? _radioMenu;
        private PhoneMenu? _phoneMenu;
        private CartoonButton? _cartoonButton;
        private TwoDProbe? _twoDProbe;
        private InputModeGate? _inputModeGate;
        private InputContext? _inputContext;
        private UguiFocus? _uguiFocus;
        private RoomViewNarrator? _roomViewNarrator;
        private CloseUpNarrator? _closeUpNarrator;
        private ControlsNarrator? _controlsNarrator;
        private SignNarrator? _signNarrator;

        // F7 = repeat the current context's control row ("what can I do here"); F8 = manual repeat/test trigger;
        // F9 = status readout (day/phase/energy/items, plus any corpses present). The game binds NO F-key.
        // The game's COMPLETE keyboard binding set (read from PlayerInputActions.asset via the 2026-06-03 asset rip):
        //   space escape w a s d q e f shift leftCtrl enter upArrow downArrow leftArrow rightArrow
        // The arrows + enter ARE in that set, but ONLY via the Input System UI-map `Navigate`/`Submit` actions, which
        // are IDLE in the four contexts the mod drives (RoomPhoto/Fridge/Radio/ThreeD) — game code never polls raw arrow
        // keys (grep-confirmed). So the mod claims arrows + Enter in EXACTLY those four contexts and NEVER in MainMenu/
        // Pause/dialogue (where the game's own Navigate uses them); the ctx guards in OnUpdate enforce that. The F-keys
        // (F7–F10) are bound by nothing. Full action→key+gamepad map + the arrow-safety reasoning:
        // docs/input-and-keyboard.md + memory project-nimnah-arrows-for-stepping-feasibility.
        private const KeyCode ControlsKey = KeyCode.F7;
        private const KeyCode RepeatKey = KeyCode.F8;
        // Backtick/grave (` , left of the 1 key) = re-speak the most recent subtitle/dialogue line. Unbound by the
        // game (not in the PlayerInputActions set above) and outside the F7–F10 cluster, so it's free everywhere; a
        // deliberate repeat is useful in any context, so it's checked unconditionally (not behind the ctx guards).
        private const KeyCode RepeatLineKey = KeyCode.BackQuote;
        private const KeyCode StatusKey = KeyCode.F9;

        // ARROW-KEY STEPPING (user 2026-06-03, replacing the old PageUp/PageDown/Backspace scheme). The rip proved this
        // safe: game code NEVER polls raw arrow keys — arrows reach the game ONLY via the Input System `Navigate` action
        // in the UI map, which is IDLE in the four contexts the mod drives (RoomPhoto = mouse-raycast, no Selectables;
        // Fridge = hover-only grid; Radio = gamepad-only knob; ThreeD = Move is WASD, UI map inactive). So the mod claims
        // arrows in EXACTLY those four contexts and NEVER in MainMenu/Pause (where the game's own uGUI Navigate uses them
        // — see the ctx guards below). See memory project-nimnah-arrows-for-stepping-feasibility + project-nimnah-input-
        // bindings-rip. NOTE: JAWS swallows arrows; JAWS users need the separate jaws/ pass-through script (the old
        // PageUp/PageDown fallback was removed per the user's "replace outright" decision — NVDA works natively).
        //
        // Up/Down = step every vertical list (3D action menu, 2D room photo, fridge). Enter = activate the selection.
        // One scheme everywhere, so a 2D⇄3D context MISCLASSIFICATION can only ever select the wrong list. In the 3D
        // scene, selecting an interactable AIMS the player at it; Enter walks to it so the GAME's own Space interacts.
        private const KeyCode CyclePrevKey = KeyCode.UpArrow;
        private const KeyCode CycleNextKey = KeyCode.DownArrow;
        // Enter = the UNIFORM activate key: open the photo hotspot (UIButton.Click), drink the selected fridge beer
        // (FridgeItemView.Use), or walk to the selected 3D interactable so the game's Space engages it.
        private const KeyCode ActivateKey = KeyCode.Return;
        private const KeyCode ActivateKeyAlt = KeyCode.KeypadEnter; // numpad Enter, same role
        // Radio (close-up) uses all four arrows for its dial: held Left/Right SWEEP the tuning knob (continuous, natural
        // for a dial), Up/Down toggle the AM/FM band (edge). Left/Right are radio-ONLY — every other context uses Up/Down.
        private const KeyCode RadioTuneLeftKey = KeyCode.LeftArrow;
        private const KeyCode RadioTuneRightKey = KeyCode.RightArrow;
        private const KeyCode RadioBandDownKey = KeyCode.UpArrow;
        private const KeyCode RadioBandUpKey = KeyCode.DownArrow;
        // LEAVE the current interaction. PRIMARY exit is now the game's OWN q (the mod opens views through the game's
        // targeted-entry path — see ActionMenu.GoToSelected — so the game registers the open view as the current
        // interaction and its native q/back-out closes it; this replaced the old cold-Act() entry that q couldn't
        // unwind). Backspace is kept as a mod-driven FALLBACK (ForceLeave) in case a given view still won't unwind
        // natively — it's free (Enter took over activate) and a no-op when nothing's engaged, so it's safe anytime.
        private const KeyCode LeaveKey = KeyCode.Backspace;

        // Alt-tab crash workaround (Unity UUM-126552, fixed upstream in 6000.3.14f1 — this game ships 6000.3.10f1).
        // Default ON; turn off once the game updates its engine. See UiaEventSuppressor for the full diagnosis.
        private MelonPreferences_Category? _prefs;
        private MelonPreferences_Entry<bool>? _suppressUiaEvents;

        public override void OnInitializeMelon()
        {
            // Applied FIRST and independently of the speech channel: this is an engine-crash workaround, and it must
            // still take effect even if speech init fails below. Fails open — never throws into Melon init.
            _prefs = MelonPreferences.CreateCategory("ImABlindHuman");
            _suppressUiaEvents = _prefs.CreateEntry("SuppressUnityUiaEvents", true,
                description: "Work around the Unity alt-tab crash (UUM-126552) by neutering UnityPlayer's "
                           + "UiaRaiseAutomationEvent import. Safe: this mod speaks via UniversalSpeech, not Unity UIA. "
                           + "Set false once the game ships Unity 6000.3.14f1 or newer.");
            if (_suppressUiaEvents.Value)
                UiaEventSuppressor.Apply(LoggerInstance);
            else
                LoggerInstance.Msg("[UiaSuppress] Disabled by preference; Unity's UIA events left intact.");

            LoggerInstance.Msg("Initializing native speech channel...");
            try
            {
                // UnityAccessibilityLib (UniversalSpeech) — speaks to NVDA/JAWS/etc. DIRECTLY, with SAPI fallback.
                // Replaced NativeAnnouncer (Unity AssistiveSupport): that routed through SendAnnouncementNotification,
                // a low-priority UIA notification the reader services on a slow poll — measured 0 ms on our side but
                // multi-second to reach the reader. UniversalSpeech is immediate and supports real interrupt (Stop +
                // Announce). The in-engine fix (focus via AccessibilityHierarchy) is impossible here: the game's IL2CPP
                // build stripped AccessibilityNode/Hierarchy out of GameAssembly.dll entirely (see project memory).
                // Requires UniversalSpeech.dll (64-bit) in the game root — the build deploys it.
                _speech = new UalAnnouncer();
                LoggerInstance.Msg($"Speech channel: {_speech.Name}, available={_speech.IsAvailable}.");
                _menuNarrator = new MenuNarrator(_speech);

                // Dialogue: hook the game's central subtitle sink and speak each rendered line.
                _dialogueNarrator = new DialogueNarrator(_speech);
                DialoguePatches.Apply(HarmonyInstance, _dialogueNarrator);

                // Room-photo highlight (auto): speaks the highlighted object as the player moves the selection in the
                // still-photo close-up a door opens. Driven by a UIButton.OnHover hook in WorldPatches (created here
                // first so it can be passed in).
                _roomViewNarrator = new RoomViewNarrator(_speech);

                // Object close-ups (fridge item grid / consumable confirm): speak "name. description." on highlight,
                // driven by Fridge.OnPointerEntered + Consumable.SetupConsumable hooks in WorldPatches.
                _closeUpNarrator = new CloseUpNarrator(_speech);

                // Context control row: speaks the game's per-context key-hint strip (in-room / fridge / radio /
                // run-zone / dialog) the first time each context is entered, and on demand via F7. Created before
                // WorldPatches so the SetupAndShowControlsView hook can drive its first-encounter readout.
                _controlsNarrator = new ControlsNarrator(_speech);

                // Inspection signs (teeth/eyes/hands/aura-photo/armpit/ear): the detection loop. Describes the TRAITS of
                // the sign image so the player judges for themselves — never announces a verdict. Folds the description
                // into the guest's next line (via the dialogue narrator) so it isn't swallowed. Driven by the
                // DialogView.ShowSign hook in WorldPatches; F9 repeats the latest test in the conversation.
                _signNarrator = new SignNarrator(_speech, _dialogueNarrator);

                // World HUD: hook the interaction-prompt sink ("press [action] to [subject]"), the room-photo
                // highlight (UIButton.OnHover), the object close-ups, the context control-row swap, and the inspection
                // signs. (The post-shot human/visitor announcement was removed — the game's sound effect conveys it.)
                _hudNarrator = new HudNarrator(_speech);

                // Popups + credits: reads the popup-window title (notably the "ending unlocked" popup, whose ending name
                // was silent) + its button labels, and the end-credits text. Created before WorldPatches so its hooks
                // can drive it.
                _popupNarrator = new PopupNarrator(_speech);
                _updatePopupNarrator = new UpdatePopupNarrator(_speech);

                WorldPatches.Apply(HarmonyInstance, _hudNarrator, _roomViewNarrator, _closeUpNarrator, _controlsNarrator,
                    _signNarrator, _popupNarrator);

                // Corpses: names the dead characters in the scene (+ whether each was a human or a visitor). Bodies are
                // de-buttoned, so the hover/stepper narration never speaks them — a blind player needs telling they're
                // there. Folded into the F9 status readout (the old F10 "where things are" orientation was removed).
                _corpseNarrator = new CorpseNarrator();

                // Status key (F9): on-demand readout of day/phase/energy/items via the Zenject-resolved controllers,
                // plus any corpses present.
                _statusNarrator = new StatusNarrator(_speech, _corpseNarrator);

                // Action menu (3D scene): Up/Down select an interactable; Enter activates it through the game's own
                // targeted-entry path (focus IsTargeted, then Act()/Interact()), so the game owns the interaction and
                // native 'q' leaves it. Routed via the ThreeD input context.
                _actionMenu = new ActionMenu(_speech);

                // Fridge close-up: the drink grid is mouse-hover only in the base game, so arrows step the drinks
                // (driving the game's own FridgeItemView.OnHover → the CloseUpNarrator fridge hook) and Enter uses the
                // selected one (FridgeItemView.Use). Routed via the Fridge input context.
                _fridgeMenu = new FridgeMenu(_speech);

                // Radio close-up: tuning is a mouse-drag knob in the base game, so held Left/Right sweep the knob
                // (driving the game's RotateKnob), Up/Down toggle AM/FM, and closeness to a station is narrated by ear.
                // Routed via the Radio input context.
                _radioMenu = new RadioMenu(_speech);

                // uGUI focus keeper: the single focus authority. Arrows are dead in native menus until a Selectable is
                // focused; this keeps one focused (re-asserting it when the game clears it) so native nav + MenuNarrator
                // work. Constructed before PhoneMenu because the phone delegates its dial-pad focus to it.
                _uguiFocus = new UguiFocus();

                // Phone close-up: the dial pad is pointer/controller-only in the base game, so the number keys (and
                // # / *) are mapped onto the matching dial-pad buttons, dialing each digit (tone + screen + visual) via
                // the game's own button press path. Focus is delegated to UguiFocus (restricted to dial buttons).
                // Routed via the Phone input context.
                _phoneMenu = new PhoneMenu(_speech, _uguiFocus);

                // Gacha "watch cartoon" play button (main-menu collections): pointer-only in the base game, so Enter
                // activates it when it's on screen. Routed inside the MainMenu input context.
                _cartoonButton = new CartoonButton(_speech);

                // 2D diagnostic (F8): dump the live room-photo UIButton set, to design the 2D object-stepping menu.
                _twoDProbe = new TwoDProbe(_speech, _roomViewNarrator);

                // Input-mode gate: the game's OWN world-vs-UI signal (InputHandling._inUiCounter). Load-bearing — the
                // destructive 3D activate (Backspace → Act()) fires ONLY when this says world-roam, so a context
                // misclassification can never open an interaction over a photo (the softlock). Also dumps on F8.
                _inputModeGate = new InputModeGate();

                // Classifies the context for per-list selection routing (main menu / 2D photo / fridge / radio / 3D).
                _inputContext = new InputContext(_twoDProbe);
            }
            catch (Exception e)
            {
                LoggerInstance.Error($"Failed to create native speech channel: {e}");
                _speech = null;
            }
        }

        public override void OnLateInitializeMelon()
        {
            Speak("I'm a Blind Human accessibility mod loaded.");
        }

        public override void OnUpdate()
        {
            _menuNarrator?.Tick();
            _controlsNarrator?.Tick(); // drains the deferred first-encounter control-row read
            _actionMenu?.Tick();       // reconciles forced focus after a leave (clears stale IsTargeted)
            _signNarrator?.Tick();     // flushes an un-consumed test description; resets F9 last-test on conversation end

            if (Input.GetKeyDown(ControlsKey))
            {
                _controlsNarrator?.Repeat();
            }

            // Backtick (`) = re-speak the most recent subtitle/dialogue line. Context-independent: a deliberate repeat
            // is useful anywhere (mid-conversation, a popup you missed, narration), and the key collides with nothing.
            if (Input.GetKeyDown(RepeatLineKey))
            {
                if (_updatePopupNarrator is { IsOpen: true }) _updatePopupNarrator.Repeat();
                else _dialogueNarrator?.RepeatLast();
            }

            if (Input.GetKeyDown(RepeatKey))
            {
                // Ctrl+F8: one-shot dump of EVERY character's live runtime sign signature + catalog-hit (sign-catalog
                // reconciliation; read the log offline). Plain F8: the 2D/context diagnostics.
                if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                {
                    _signNarrator?.DumpAllSignatures();
                }
                else
                {
                    _twoDProbe?.Dump();                 // F8: dump the live room-photo UIButton set (2D-menu design diagnostic)
                    _twoDProbe?.ProbeAllCloseUps("F8");  // + which close-up view is active NOW (press while the fridge is open)
                    _inputContext?.DumpSignals();       // + dump raw context-signal find-state (markers/provider/popup)
                    _inputModeGate?.Dump();             // + dump the game's own world-vs-UI signal (InputHandling._inUiCounter)
                }
            }

            // The active context routes the mod's keys (Up/Down select, Enter activate, Left/Right radio-tune) per list,
            // but ONLY in RoomPhoto/Fridge/Radio/ThreeD — in MainMenu/Pause the game's own arrow nav drives (we only keep
            // a control focused), and in None the mod does nothing. The 3D go is additionally gated on world-roam.
            InputContextKind ctx = _inputContext?.Classify() ?? InputContextKind.None;

            // Keep a uGUI control selected every frame so the dead arrow keys work and native nav (+ MenuNarrator)
            // drive them. uGUI keyboard navigation only flows once a Selectable is current — without this, arrows do
            // nothing until the player clicks/D-pads onto a control (the D-pad routes through the Input System's
            // Navigate action which the game seeds with a selection, but plain arrows don't get a seeded selection).
            // This is the SAME fix that made the main menu work; the user asked for it EVERYWHERE (save/quit popup,
            // phone dial pad, any panel), so we call it in every context. It's panel-agnostic and self-healing, and a
            // no-op in the mod-driven contexts (RoomPhoto/Fridge/Radio/ThreeD) where the game's UI map has no active
            // Selectables — so it can't compete with the mod's own arrow stepping there.
            // EXCEPTION: in the Phone context, PhoneMenu.Tick owns focus (it knows the dial buttons specifically and
            // recovers focus after a call disables/re-enables them), so we don't also run the generic keeper there.
            // The phone restricts focus to its dial buttons (PhoneMenu.Tick delegates to UguiFocus with that filter);
            // every other context uses the unrestricted keeper. UguiFocus self-heals — it re-asserts the selection the
            // moment a menu owner clears it — so this single call covers MainMenu, Settings, popups, AND the pause menu.
            //
            // Why pause needs the self-heal (F8 ground truth, 2026-06-08): while paused the game is ALREADY on the UI
            // action map and it's enabled (scheme='Keyboard And Mouse' currentActionMap='UI' mapEnabled=True). The input
            // map/scheme was never the problem. The bug was that the pause menu NULLS currentSelectedGameObject every
            // frame (its ResetFocus path), leaving no selection for Navigate/Submit to act on — dead arrows + Enter. The
            // keeper restoring the selection each frame is the whole fix; no input-state meddling.
            // The "What's new" popup has nothing to focus (see UpdatePopupNarrator), so the keeper stays off while it's up.
            bool updatePopupOpen = false;
            if (ctx == InputContextKind.MainMenu) updatePopupOpen = _updatePopupNarrator?.Tick() ?? false;
            else _updatePopupNarrator?.Reset();

            if (ctx == InputContextKind.Phone)
                _phoneMenu?.Tick();
            else if (!updatePopupOpen)
                _uguiFocus?.EnsureSelection();

            // Clear the fridge selection once we leave the fridge, so re-opening it starts fresh (no stale highlight).
            if (ctx != InputContextKind.Fridge)
                _fridgeMenu?.Reset();

            // SAFETY NET for the forced-focus leak: when nothing is actually engaged, drop any lingering forced
            // IsTargeted that Tick's engaged-latch may have missed (a close-up that opened+closed between frames, or an
            // alt-tab that broke frame timing). Without this a stale phone/radio target stacked onto the next interaction
            // (the "phone fires with the radio" bug). We run it in:
            //   • ThreeD / None — back in the world or idle, the normal place a stale target hurts.
            //   • RoomPhoto    — a 2D photo overlays the 3D scene; if a stale 3D target lingers under it, the GAME'S OWN
            //     Space (pressed while looking at the photo) can engage that 3D object un-leaveably. The reconcile is
            //     a no-op unless something IS engaged, and an open photo engages nothing, so clearing here is safe and
            //     removes the lingering target the photo-Space bug rode on.
            // (Not in Fridge/Radio/Phone/Pause/MainMenu — those legitimately have something engaged or are menus.)
            if (ctx == InputContextKind.ThreeD || ctx == InputContextKind.None || ctx == InputContextKind.RoomPhoto)
                _actionMenu?.ReconcileWhenFreeRoam();

            // Radio: tuning is HELD (per-frame sweep), unlike the edge-based selection below. Held Left/Right arrows drive
            // RotateKnob every frame, and Tick narrates closeness while tuning. Band toggle (Up/Down) is an edge action
            // handled below. Left/Right are radio-ONLY (no other context uses them). Reset on leaving so reopening is fresh.
            if (ctx == InputContextKind.Radio)
            {
                bool tuneLeft = Input.GetKey(RadioTuneLeftKey);
                bool tuneRight = Input.GetKey(RadioTuneRightKey);
                if (tuneRight) _radioMenu?.Tune(backwards: false);
                else if (tuneLeft) _radioMenu?.Tune(backwards: true);
                _radioMenu?.Tick(tuningHeld: tuneLeft || tuneRight);
            }
            else
            {
                _radioMenu?.Reset();
            }

            // UNIFIED selection keys (edge-triggered): Up = previous, Down = next, in EVERY mod-driven vertical list.
            // Because the same keys mean "select" in 2D and 3D, a 2D⇄3D context misclassification can only select the
            // wrong list — it can never fire a 3D action in a 2D context (the old [ ]/Backspace-in-a-photo softlock).
            // (In Radio, Up/Down are the band toggle instead — there's no Radio case in the switch, so these fall
            // through harmlessly and the band-toggle line below handles them.)
            bool selPrev = Input.GetKeyDown(CyclePrevKey);
            bool selNext = Input.GetKeyDown(CycleNextKey);

            // 3D action keys must do NOTHING when the player is inside an overlay/engaged interaction the mod classified
            // as ThreeD anyway — e.g. looking through the peephole (no one outside): the interactable provider is still
            // present so ctx reads ThreeD, but you're "inside" the peephole and must 'q' out. Suppress when the game's
            // world-roam signal says an overlay owns input (_inUiCounter>0) OR any interactable is engaged (IsLooking).
            bool threeDBlocked = !(_inputModeGate?.IsWorldRoam() ?? true) || (_actionMenu?.IsAnyEngaged() ?? false);

            if (selPrev || selNext)
            {
                switch (ctx)
                {
                    case InputContextKind.RoomPhoto:
                        // Warp the game's cursor between objects; Enter then clicks the selected one (below).
                        if (selNext) _twoDProbe?.Step(backwards: false);
                        if (selPrev) _twoDProbe?.Step(backwards: true);
                        break;

                    case InputContextKind.Fridge:
                        // Step the drinks (the game's own hover narrates via the fridge hook); Enter uses one below.
                        if (selNext) _fridgeMenu?.Cycle(backwards: false);
                        if (selPrev) _fridgeMenu?.Cycle(backwards: true);
                        break;

                    case InputContextKind.ThreeD:
                        // SELECT + ANNOUNCE ONLY — no movement here (walking is Enter, below). Suppressed when the
                        // player is inside an overlay/engaged interaction (peephole etc.) — see threeDBlocked.
                        if (threeDBlocked) break;
                        if (selNext) _actionMenu?.Cycle(backwards: false);
                        if (selPrev) _actionMenu?.Cycle(backwards: true);
                        break;

                    // MainMenu / Pause: the game's native arrow nav drives (EnsureSelection keeps focus); selection
                    // keys do nothing here. Radio: Up/Down are the band toggle (below), Left/Right the HELD tune (above).
                    // None: nothing — dialog/cutscene/popup/phone are the game's.
                }
            }

            // Radio band toggle (Up/Down): edge action, only in the radio close-up. Checked BEFORE the Enter/activate
            // block so it can't be confused with anything else (Up/Down never reach the vertical-list switch in Radio).
            if (ctx == InputContextKind.Radio && (Input.GetKeyDown(RadioBandDownKey) || Input.GetKeyDown(RadioBandUpKey)))
                _radioMenu?.SwitchBand();

            // PHONE: the dial pad is navigated with the arrow keys like any uGUI menu — UguiFocus keeps a button focused
            // (every frame, for all contexts) and the game's own Selectable navigation moves between them, with
            // ControlDescriber speaking the correct key as focus lands. The buttons have NO uGUI submit handler, so
            // Enter is translated to a press of the focused button below (in the activate block). Typing digits directly
            // was removed (it fought the arrow focus and couldn't reach Call) per the user's call.

            // ENTER — the UNIFORM "activate the selected thing" key, the same role in every mod-driven list so the model
            // is consistent: Up/Down selects, Enter activates.
            //  • RoomPhoto: open/select the warped-to photo object via UIButton.Click(). Warping only HOVERS; the game
            //    opens a hotspot (fridge grid, radio dial, a person) on mouse CLICK, and no game key clicks a hovered
            //    hotspot (rip-confirmed). So the mod must click it — the ONLY way to reach the fridge grid / radio dial.
            //  • Fridge: drink the highlighted beer (FridgeItemView.Use) — so Enter both OPENS the fridge (from the
            //    photo) AND drinks the selected beer (in the grid), the consistency the user asked for.
            //  • ThreeD: the deliberate "go" — turn + walk to the SELECTED interactable so the game's own Space can
            //    interact in range. Walking is here, NOT on cycling, so MoveXZ can't stack (the frozen-player race).
            //    Suppressed in the same engaged/overlay state as the select keys (peephole etc.).
            //  • MainMenu: the gacha "watch cartoon" play button (pointer-only) when it's on screen.
            if (Input.GetKeyDown(ActivateKey) || Input.GetKeyDown(ActivateKeyAlt))
            {
                if (ctx == InputContextKind.RoomPhoto)
                    _twoDProbe?.Activate();
                else if (ctx == InputContextKind.Fridge)
                    _fridgeMenu?.Activate();
                else if (ctx == InputContextKind.ThreeD && !threeDBlocked)
                    _actionMenu?.GoToSelected();
                else if (ctx == InputContextKind.MainMenu && !updatePopupOpen
                    && _cartoonButton != null && _cartoonButton.IsAvailable())
                    _cartoonButton.Activate();
                else if (ctx == InputContextKind.Phone)
                    // The phone buttons have no uGUI submit handler, so native Enter won't press the focused one;
                    // the mod presses whatever button currently holds EventSystem focus (dials it / Call / Clear).
                    _phoneMenu?.PressFocused();
            }

            // Backspace = LEAVE the current interaction via the game's ForceLeave — the reliable exit for views the mod
            // opened via cold Act() that the game's own q can't unwind (window/blind softlock). Fires in any 3D-ish
            // context; ForceLeave is a no-op if nothing's engaged, so it's safe to press anytime.
            if (Input.GetKeyDown(LeaveKey))
                _actionMenu?.Leave();

            // F9 = the contextual readout. In a conversation it repeats the latest inspection-test result (or "untested"
            // if none yet) — the trait you examined, so you can re-hear it before deciding. With the mushroomlist (Book
            // of Smiles) open it re-reads the verses. In the phone close-up it reads the player's known phone numbers.
            // Otherwise it's the day/phase/energy/consumables status, plus any corpses present in the scene. Same key,
            // same "tell me what matters here" intent.
            if (Input.GetKeyDown(StatusKey))
            {
                if (_signNarrator != null && _signNarrator.InConversation)
                    _signNarrator.RepeatLastTest();
                else if (_closeUpNarrator != null && _closeUpNarrator.MushroomlistOpen)
                    _closeUpNarrator.RepeatMushroomlist();
                else if (ctx == InputContextKind.Phone)
                    _phoneMenu?.ReadContacts();
                else
                    _statusNarrator?.Announce();
            }
        }

        private void Speak(string text)
        {
            if (_speech == null)
            {
                LoggerInstance.Warning($"No speech channel; would have said: {text}");
                return;
            }
            LoggerInstance.Msg($"Speak: {text}");
            _speech.Speak(text);
        }
    }
}
