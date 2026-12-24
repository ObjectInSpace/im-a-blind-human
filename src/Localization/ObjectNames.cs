using System;
using System.Collections.Generic;

namespace NoImNotAHumanAccess.Localization
{
    /// <summary>
    /// Player-facing names for the clickable objects in 2D scenes. The game shows no text for them, only an internal
    /// English GameObject name ("Nightstand", "BigLebowski"), so map that name to translated text.
    /// </summary>
    internal static class ObjectNames
    {
        private static readonly Dictionary<string, string> Furniture = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Cross"] = "cross", ["Box"] = "box", ["Bed"] = "bed", ["Mushroomlist"] = "book",
            ["BreakdancingCockroach"] = "cockroach", ["Nightstand"] = "nightstand", ["Apple"] = "apple", ["Toy"] = "toy",
            ["Pictures"] = "pictures", ["Curtain"] = "curtain", ["Sink"] = "sink", ["Baby"] = "baby",
            ["Magazine"] = "magazine", ["Clock"] = "clock", ["Cupboards"] = "cupboards", ["Fridge"] = "fridge", ["TV"] = "tv",
            // People the game has no translated name for.
            ["Jacob"] = "person", ["Firefighter"] = "person", ["Sexy"] = "person",
        };

        /// <summary>The translated name for a 2D object, or "???" if it isn't one we know (logged by <see cref="Loc"/>).</summary>
        public static string For(string? rawName)
        {
            string name = (rawName ?? string.Empty).Replace("(Clone)", string.Empty);
            int paren = name.IndexOf(" (", StringComparison.Ordinal);
            if (paren >= 0) name = name.Substring(0, paren);
            name = name.Trim();
            if (name.Length == 0) return Loc.Unknown;

            string text = Furniture.TryGetValue(name, out string? key) ? Loc.Mod(key)
                : name == "Window" ? Loc.Game("RoomName_Window")
                : name == "Neighbour" ? Loc.Game("phone_sub_Neighbour")
                : Loc.Game("characterName_" + name);
            return text.Length > 0 ? text : Loc.Unknown;
        }
    }
}
