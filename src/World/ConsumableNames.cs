using NoImNotAHumanAccess.Localization;

namespace NoImNotAHumanAccess.World
{
    /// <summary>
    /// The player-facing name of an <c>EConsumable</c>, in the player's language, from the game's own text. Used by the
    /// F9 status readout and as the fridge's fallback. (The game's <c>ConsumableLocalizationsListSOData</c> is no
    /// substitute: it had no usable name for beer, so beer uses the brand name shown in the fridge.)
    /// </summary>
    public static class ConsumableNames
    {
        /// <summary>The name, or "???" (and a log line) for a value we don't know. Callers prepend the count.</summary>
        public static string Localized(int consumable)
        {
            string name = consumable switch
            {
                0 => Loc.Game("FridgeItem_Bobeer_Name"),
                1 => Loc.Game("consumable_cigarette_name"),
                2 => Loc.Game("consumable_coffee_name"),
                3 => Loc.Game("consumable_enerjeka_name"),
                4 => Loc.Mod("pills"),
                5 => Loc.Game("Object_Mushroom"),
                6 => Loc.Game("consumable_catfood_name"),
                7 => Loc.Game("consumable_povistka_name"),
                8 => Loc.Game("consumable_kombucha_name"),
                9 => Loc.Mod("photo"),
                10 => Loc.Game("consumable_moonshine_name"),
                100 => Loc.Mod("cockroach"),
                _ => string.Empty,
            };
            return name.Length > 0 ? name : Loc.Unknown;
        }
    }
}
