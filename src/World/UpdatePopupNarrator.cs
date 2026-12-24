using System;
using MelonLoader;
using NoImNotAHumanAccess.Interop;
using NoImNotAHumanAccess.Menus;
using NoImNotAHumanAccess.Speech;
using UnityEngine;

namespace NoImNotAHumanAccess.World
{
    /// <summary>
    /// Reads the main menu's "What's new" popup (<c>MainMenuView._updatePopup</c>, added in game version 1.4).
    ///
    /// The popup is a plain GameObject, not a <c>PopupWindow</c>, so the <see cref="PopupNarrator"/> hook never sees it,
    /// and it has nothing to focus: the game clears the selection and turns uGUI navigation events off while it's up.
    /// Its only controls are a full-screen invisible "Fade" button and a scrollbar, so the caller must also keep
    /// <see cref="UguiFocus"/> off while <see cref="Tick"/> returns true, or those get focused and spoken. The game
    /// closes the popup itself on Escape and restores the menu. Read-only; never throws.
    /// </summary>
    public sealed class UpdatePopupNarrator
    {
        // The localized text can load a moment after the popup opens; after this long, speak the close hint regardless.
        private const float TextWaitSeconds = 2f;
        private const string CloseHint = "Press Escape to close.";

        private readonly ISpeechOutput _speech;

        private bool _resolved;
        private IntPtr _mainMenuViewClass, _localizeStringEventClass;

        private bool _spoken;
        private float _openedAt;
        private string _text = string.Empty;

        public UpdatePopupNarrator(ISpeechOutput speech) => _speech = speech;

        /// <summary>True while the popup is on screen (as of the last <see cref="Tick"/>).</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Per-frame, main menu only. Speaks the notes once when the popup opens; returns whether it's up.</summary>
        public bool Tick()
        {
            try
            {
                IntPtr popup = ActivePopup();
                if (popup == IntPtr.Zero) { Reset(); return false; }

                if (!IsOpen)
                {
                    IsOpen = true;
                    _openedAt = Time.realtimeSinceStartup;
                }
                if (_spoken) return true;

                IntPtr lse = Il2CppRaw.GetComponentInChildrenRaw(popup, _localizeStringEventClass, includeInactive: false);
                string text = ControlDescriber.Clean(
                    Il2CppRaw.ResolveLocalizeStringEvent(lse, _localizeStringEventClass) ?? string.Empty);
                if (text.Length == 0 && Time.realtimeSinceStartup - _openedAt < TextWaitSeconds) return true;

                _spoken = true;
                _text = text.Length > 0 ? $"{text} {CloseHint}" : $"What's new. {CloseHint}";
                MelonLogger.Msg($"[UpdatePopupNarrator] popup open; read {text.Length} characters of notes.");
                Repeat();
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[UpdatePopupNarrator] Tick threw: {e.Message}");
            }
            return IsOpen;
        }

        /// <summary>Re-read the notes from the top.</summary>
        public void Repeat()
        {
            if (_text.Length > 0) _speech.Speak(_text, interrupt: true);
        }

        /// <summary>Forget the popup (it closed, or the main menu went away).</summary>
        public void Reset()
        {
            IsOpen = false;
            _spoken = false;
            _text = string.Empty;
        }

        private IntPtr ActivePopup()
        {
            if (!_resolved)
            {
                _resolved = true;
                _mainMenuViewClass = Il2CppRaw.GetClass("Assembly-CSharp.dll", "_Code.Infrastructure.MainMenu", "MainMenuView");
                _localizeStringEventClass = Il2CppRaw.GetClass("Unity.Localization.dll", "UnityEngine.Localization.Components", "LocalizeStringEvent");
            }
            if (_mainMenuViewClass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr view = Il2CppRaw.FindObjectIncludingInactive(_mainMenuViewClass);
            if (view == IntPtr.Zero) return IntPtr.Zero;
            IntPtr popup = Il2CppRaw.ReadObjectField(view, _mainMenuViewClass, "_updatePopup");
            return popup != IntPtr.Zero && Il2CppRaw.IsAlive(popup) && Il2CppRaw.GetGameObjectActiveInHierarchy(popup)
                ? popup : IntPtr.Zero;
        }
    }
}
