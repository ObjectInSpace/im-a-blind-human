using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime;
using MelonLoader;
using NoImNotAHumanAccess.Interop;
using NoImNotAHumanAccess.Menus;

namespace NoImNotAHumanAccess.Localization
{
    /// <summary>
    /// Every word the mod speaks comes from here, in the language selected in the game. No English literals in Speak().
    /// Prefer <see cref="Game"/> (the game's own translated text). Only when the game has nothing suitable, add a key to
    /// every <c>lang/*.txt</c> file and use <see cref="Mod"/>. Never throws; a miss is logged and returns empty.
    /// </summary>
    internal static class Loc
    {
        private const string LocAsm = "Unity.Localization.dll";
        private const string Fallback = "en";

        private static readonly Dictionary<string, Dictionary<string, string>> Languages = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> GameCache = new(StringComparer.Ordinal);
        private static readonly HashSet<string> LoggedMisses = new(StringComparer.Ordinal);
        private static Dictionary<string, string>? _keyByEnglish;

        private static bool _resolved;
        private static IntPtr _getSelectedLocale, _localeClass, _getLocalization, _objectClass;

        /// <summary>A string from the game's own "UI" table in the current language, or empty if it has no such key.</summary>
        public static string Game(string key)
        {
            string cacheKey = LocaleCode() + "|" + key;
            if (GameCache.TryGetValue(cacheKey, out string? cached)) return cached;
            string text = string.Empty;
            try
            {
                EnsureResolved();
                text = ControlDescriber.Clean(InvokeGetLocalization(key) ?? string.Empty);
            }
            catch (Exception e) { LogMiss(key, e.Message); }
            if (text.Length == 0) LogMiss(key, "not in the game's UI table");
            else GameCache[cacheKey] = text;
            return text;
        }

        /// <summary>The first line of a longer game text, e.g. the title of the update notes.</summary>
        public static string GameFirstLine(string key)
        {
            try
            {
                EnsureResolved();
                return (InvokeGetLocalization(key) ?? string.Empty).Trim().Split('\n')[0].Trim();
            }
            catch (Exception e) { LogMiss(key, e.Message); return string.Empty; }
        }

        /// <summary>One of the mod's own strings (<c>lang/*.txt</c>) in the current language.</summary>
        public static string Mod(string key)
        {
            if (Table(LocaleCode()).TryGetValue(key, out string? text)) return text;
            LogMiss(key, "not in lang/" + LocaleCode() + ".txt");
            return string.Empty;
        }

        /// <summary>The game's "???", for something that has no translated name.</summary>
        public static string Unknown => "???";

        /// <summary>Translate a sign-catalog description. The generated catalog is English, built from a fixed set of
        /// clauses joined by "; ", so each clause is looked up by its text in <c>lang/en.txt</c>.</summary>
        public static string Sign(string catalogDescription)
        {
            if (_keyByEnglish == null)
            {
                _keyByEnglish = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in Table(Fallback)) _keyByEnglish[pair.Value] = pair.Key;
            }
            var parts = new List<string>();
            foreach (string clause in catalogDescription.TrimEnd('.').Split("; "))
            {
                if (_keyByEnglish.TryGetValue(clause, out string? key)) parts.Add(Mod(key));
                else LogMiss(clause, "sign clause has no key in lang/en.txt");
            }
            return Sentences(parts);
        }

        /// <summary>Join phrases as separate sentences, skipping empty ones.</summary>
        public static string Sentences(IEnumerable<string> parts)
        {
            var kept = new List<string>();
            foreach (string p in parts) if (!string.IsNullOrWhiteSpace(p)) kept.Add(p.Trim().TrimEnd('.') + ".");
            return string.Join(" ", kept);
        }

        /// <summary>The selected locale's code ("en", "pt-BR", "zh-Hant", …); English if it can't be read.</summary>
        private static unsafe string LocaleCode()
        {
            try
            {
                EnsureResolved();
                IntPtr locale = Il2CppRaw.InvokeStaticObjectGetter(_getSelectedLocale);
                if (locale == IntPtr.Zero || _localeClass == IntPtr.Zero) return Fallback;
                // Locale.m_Identifier is a struct whose first field is the code string, so the string pointer sits
                // directly at the field's offset.
                IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(_localeClass, "m_Identifier");
                if (field == IntPtr.Zero) return Fallback;
                IntPtr code = *(IntPtr*)(locale + (int)IL2CPP.il2cpp_field_get_offset(field));
                string? text = code == IntPtr.Zero ? null : IL2CPP.Il2CppStringToManaged(code);
                return string.IsNullOrEmpty(text) ? Fallback : text!;
            }
            catch (Exception e)
            {
                LogMiss("locale", e.Message);
                return Fallback;
            }
        }

        // LocalizationExtension.GetLocalization(string key, string table, object[] args), the game's own static helper.
        private static unsafe string? InvokeGetLocalization(string key)
        {
            if (_getLocalization == IntPtr.Zero || _objectClass == IntPtr.Zero) return null;
            void** args = stackalloc void*[3];
            args[0] = (void*)IL2CPP.ManagedStringToIl2Cpp(key);
            args[1] = (void*)IL2CPP.ManagedStringToIl2Cpp("UI");
            args[2] = (void*)IL2CPP.il2cpp_array_new(_objectClass, 0);
            IntPtr exc = IntPtr.Zero;
            IntPtr result = IL2CPP.il2cpp_runtime_invoke(_getLocalization, IntPtr.Zero, args, ref exc);
            return exc != IntPtr.Zero || result == IntPtr.Zero ? null : IL2CPP.Il2CppStringToManaged(result);
        }

        private static void EnsureResolved()
        {
            if (_resolved) return;
            _resolved = true;
            _getSelectedLocale = Il2CppRaw.GetMethod(
                Il2CppRaw.GetClass(LocAsm, "UnityEngine.Localization.Settings", "LocalizationSettings"), "get_SelectedLocale", 0);
            _localeClass = Il2CppRaw.GetClass(LocAsm, "UnityEngine.Localization", "Locale");
            _getLocalization = Il2CppRaw.GetMethod(
                Il2CppRaw.GetClass("Assembly-CSharp.dll", "_Code.Utils.Extensions", "LocalizationExtension"), "GetLocalization", 3);
            _objectClass = Il2CppRaw.GetClass("mscorlib.dll", "System", "Object");
            MelonLogger.Msg($"[Loc] resolved: selectedLocale={_getSelectedLocale != IntPtr.Zero} locale={_localeClass != IntPtr.Zero} " +
                            $"gameText={_getLocalization != IntPtr.Zero} object={_objectClass != IntPtr.Zero} language={LocaleCode()}");
        }

        private static Dictionary<string, string> Table(string code)
        {
            if (Languages.TryGetValue(code, out var table)) return table;
            table = Load(code);
            if (table.Count == 0 && !string.Equals(code, Fallback, StringComparison.OrdinalIgnoreCase))
            {
                LogMiss(code, "the mod has no translation for this language");
                table = Table(Fallback);
            }
            return Languages[code] = table;
        }

        private static Dictionary<string, string> Load(string code)
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"lang.{code}.txt");
            if (stream == null) return table;
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                int eq = line.IndexOf('=');
                if (eq > 0 && line[0] != '#') table[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return table;
        }

        private static void LogMiss(string what, string why)
        {
            if (LoggedMisses.Add(what)) MelonLogger.Warning($"[Loc] '{what}': {why}.");
        }
    }
}
