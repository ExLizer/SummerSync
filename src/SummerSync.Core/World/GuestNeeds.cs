using System.Collections.Generic;

namespace SummerSync.Core.World
{
    /// <summary>
    /// What of the player is each player's own in a shared world, as the values of a <see cref="GuestRecord"/>: the needs,
    /// how drunk it is and its hangover, how fast its stress and fatigue grow, its weight and its cigarettes. The save keeps
    /// them for one player only, the host's; a guest who loads a copy of it starts as that player, and takes up its own.
    ///
    /// From the game (docs/GAME_NOTES.md, "Las necesidades de cada jugador"): the needs, rates, weight and cigarettes are
    /// global variables that "Database/PlayerDatabase :: Simulation" loads and saves under the same names. How drunk the
    /// player is lives in "PlayerDrunkAdjusted", which the save keeps under the tag "PlayerDrunk"; the global "PlayerDrunk"
    /// is worked out from it every frame ("FPSCamera :: Drunk Mode", divided by the weight over 83), so a value written there
    /// alone is gone the next frame. The hangover is two variables of "FPSCamera :: Hangover", kept as "HangoverStrenght" and
    /// "HangoverLeft".
    /// </summary>
    public static class GuestNeeds
    {
        /// <summary>The value names that are the game's global variables (float, or int for the cigarettes).</summary>
        public static readonly string[] Globals =
        {
            "PlayerHunger", "PlayerThirst", "PlayerFatigue", "PlayerUrine", "PlayerStress", "PlayerDirtiness", "PlayerDrunkAdjusted",
            "PlayerBurns", "PlayerAllergy", "PlayerCigarettes", "PlayerStressRate", "PlayerFatigueRate", "PlayerWeight",
        };

        /// <summary>The hangover's strength, a variable of the camera's "Hangover" machine.</summary>
        public const string HangoverStrength = "HangoverStrenght";

        /// <summary>What is left of the hangover, the variable "TimeLeft" of the same machine.</summary>
        public const string HangoverLeft = "HangoverLeft";

        /// <summary>The global the game works out from <c>PlayerDrunkAdjusted</c>; what older books kept instead of it.</summary>
        public const string DerivedDrunk = "PlayerDrunk";

        public const string DrunkAdjusted = "PlayerDrunkAdjusted";

        public const string Weight = "PlayerWeight";

        /// <summary>The weight the game divides by to tell how drunk the player is ("Drunk Mode", "Update drunk").</summary>
        public const float DrunkWeight = 83f;

        // A new game: "Reset globals" of the main menu leaves the needs at nothing, and "Simulation :: State 3" (which runs
        // before a save is loaded) sets the weight, the rates, the drink and the allergy as here. No hangover, no cigarettes.
        private static readonly string[] NewNames =
        {
            "PlayerHunger", "PlayerThirst", "PlayerFatigue", "PlayerUrine", "PlayerStress", "PlayerDirtiness", "PlayerDrunkAdjusted",
            "PlayerBurns", "PlayerAllergy", "PlayerCigarettes", "PlayerStressRate", "PlayerFatigueRate", "PlayerWeight",
            HangoverStrength, HangoverLeft,
        };

        private static readonly float[] NewValues = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 1.1f, 0.98f, 79f, 0f, 0f };

        /// <summary>Whether a value name is one of the player's own (a global or the hangover).</summary>
        public static bool IsOwn(string name)
        {
            return System.Array.IndexOf(NewNames, name) >= 0;
        }

        /// <summary>The values of a player who starts a new game.</summary>
        public static Dictionary<string, float> NewPlayer()
        {
            var values = new Dictionary<string, float>();
            for (int i = 0; i < NewNames.Length; i++)
            {
                values[NewNames[i]] = NewValues[i];
            }

            return values;
        }

        /// <summary>
        /// The values a guest takes up from its record: every one of its own, the record's where it has them and a new
        /// player's where it does not (a book written before they were kept); never what the loaded save has, which is the
        /// host's. A record without <c>PlayerDrunkAdjusted</c> has how drunk the guest was as the global the game worked out,
        /// and gets it back by the same weight.
        /// </summary>
        public static Dictionary<string, float> TakenUp(IDictionary<string, float> record)
        {
            Dictionary<string, float> values = NewPlayer();
            if (record == null)
            {
                return values;
            }

            foreach (KeyValuePair<string, float> value in record)
            {
                if (values.ContainsKey(value.Key))
                {
                    values[value.Key] = value.Value;
                }
            }

            float drunk;
            if (!record.ContainsKey(DrunkAdjusted) && record.TryGetValue(DerivedDrunk, out drunk))
            {
                values[DrunkAdjusted] = drunk * values[Weight] / DrunkWeight;
            }

            return values;
        }

        /// <summary>How drunk the game shows a player with these values, as "Drunk Mode" works it out.</summary>
        public static float DrunkShown(IDictionary<string, float> values)
        {
            float adjusted;
            float weight;
            if (values == null || !values.TryGetValue(DrunkAdjusted, out adjusted))
            {
                return 0f;
            }

            if (!values.TryGetValue(Weight, out weight) || weight <= 0f)
            {
                weight = DrunkWeight;
            }

            return adjusted / (weight / DrunkWeight);
        }
    }
}
