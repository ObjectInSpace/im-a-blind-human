using System;
using System.Text.RegularExpressions;
using MelonLoader;
using Prism;
using Prism.Exceptions;
using Prism.Primitives;

namespace NoImNotAHumanAccess.Speech
{
    /// <summary>
    /// Speech and braille through Prism (https://github.com/ethindp/prism), which talks to NVDA, JAWS and other
    /// screen readers directly, with a Windows voice (normally OneCore) when none is running. Going direct matters: Unity's own
    /// announcement path delivers a low-priority UIA notification that reached the reader seconds late.
    ///
    /// Requires <c>prism.dll</c> (x64) in the game root and <c>Prism.Net.dll</c> in Mods; the build deploys both.
    ///
    /// Prism never changes backend by itself, so this class picks again when a screen reader starts or exits.
    /// Backends are not thread-safe: Speak and Dispose must be called on the main thread. Prism's availability
    /// callbacks arrive on its poll thread and only set a flag, which the next Speak acts on.
    /// </summary>
    public sealed class PrismAnnouncer : ISpeechOutput, IDisposable
    {
        // Several hooks can report the same line at once; repeats inside this window are dropped.
        private const long DuplicateWindowMs = 500;

        private static readonly Regex TagRegex = new Regex("</?[a-zA-Z][^>]*>", RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new Regex("\\s+", RegexOptions.Compiled);

        private Context? _context;
        private Backend? _backend;
        private bool _backendIsScreenReader;
        private volatile bool _reselect;

        private string _lastText = "";
        private long _lastTime;

        public string Name => _backend == null ? "Prism (no backend)" : $"Prism ({_backend.Name})";

        public bool IsAvailable => _backend != null;

        public PrismAnnouncer()
        {
            try
            {
                MelonLogger.Msg($"[PrismAnnouncer] Prism {PrismInfo.VersionString}.");
                var config = PrismConfig.Create();
                config.AvailabilityCallback = (id, name, available) => _reselect = true;
                // Changes before Prism's first scan are not reported, so check once when that scan finishes.
                config.AvailabilityBaselineCallback = () => _reselect = true;
                _context = new Context(config);
                SelectBackend();
            }
            catch (Exception e)
            {
                MelonLogger.Error($"[PrismAnnouncer] Could not start speech (is prism.dll in the game root?): {e.Message}");
            }
        }

        public void Speak(string text, bool interrupt = false)
        {
            if (_context == null || string.IsNullOrWhiteSpace(text)) return;
            text = Clean(text);
            if (text.Length == 0) return;

            // Check for a duplicate BEFORE interrupting; otherwise a repeat would silence the line it duplicates.
            long now = Environment.TickCount64;
            if (text == _lastText && now - _lastTime < DuplicateWindowMs) return;
            _lastText = text;
            _lastTime = now;

            if (_reselect || _backend == null)
            {
                _reselect = false;
                SelectBackend();
            }

            if (!TryOutput(text, interrupt, out bool backendGone) && backendGone)
            {
                // The screen reader exited before the poll thread noticed. Pick another and say the line there.
                DropBackend();
                SelectBackend();
                TryOutput(text, interrupt, out _);
            }
        }

        public void Dispose()
        {
            // Stops the poll thread too, so it can't call into managed code while the game shuts down.
            try
            {
                DropBackend();
                _context?.Dispose();
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"[PrismAnnouncer] Shutdown: {e.Message}");
            }
            _context = null;
        }

        private bool TryOutput(string text, bool interrupt, out bool backendGone)
        {
            backendGone = false;
            if (_backend == null) return false;
            try
            {
                _backend.Output(text, interrupt); // speech plus braille where the screen reader supports it
                return true;
            }
            catch (Exception e)
            {
                // Only a vanished backend is worth a retry. Speech may already have succeeded for other errors
                // (a braille failure, say), and retrying those would speak the line twice.
                backendGone = e is PrismBackendNotAvailableException || !IsRunning(_backend);
                MelonLogger.Warning($"[PrismAnnouncer] {_backend.Name} output failed: {e.Message}");
                return false;
            }
        }

        private static bool IsRunning(Backend backend) =>
            (backend.Features & BackendFeatures.IsSupportedAtRuntime) != 0;

        private static bool IsScreenReader(Backend backend) =>
            (backend.Features & BackendFeatures.IsScreenReader) != 0;

        private void SelectBackend()
        {
            if (_context == null) return;
            Backend? next = null;
            try
            {
                next = _context.CreateBest();
                bool screenReader = IsScreenReader(next);

                // Still no screen reader: keep the current voice rather than cut it off.
                if (!screenReader && _backend != null && !_backendIsScreenReader)
                {
                    next.Dispose();
                    return;
                }

                DropBackend();
                _backend = next;
                _backendIsScreenReader = screenReader;
                MelonLogger.Msg($"[PrismAnnouncer] Speaking through {next.Name}.");
            }
            catch (Exception e)
            {
                if (!ReferenceEquals(next, _backend)) next?.Dispose();
                MelonLogger.Warning($"[PrismAnnouncer] No speech backend available: {e.Message}");
            }
        }

        private void DropBackend()
        {
            var old = _backend;
            _backend = null;
            old?.Dispose();
        }

        // Game text carries rich-text tags and literal escape sequences that should not be read out.
        private static string Clean(string text)
        {
            text = TagRegex.Replace(text, "");
            text = text.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t")
                       .Replace("\\\"", "\"").Replace("\\'", "'").Replace("\\\\", "\\");
            return WhitespaceRegex.Replace(text, " ").Trim();
        }
    }
}
