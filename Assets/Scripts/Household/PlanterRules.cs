using System;
using UnityEngine;

namespace Home
{
    public enum Ceramic { Clay, Fluted, Porcelain }
    public enum Foliage { None, Broadleaf, Pilea }
    public enum TableMatch { MissingPot, MissingPlant, Both, CeramicOnly, PlantOnly, Neither }

    public static class PlanterRules
    {
        public readonly struct Choice
        {
            public readonly Ceramic Pot;
            public readonly Foliage Plant;
            public Choice(Ceramic pot, Foliage plant = Foliage.None) { Pot = pot; Plant = plant; }
        }

        public static readonly Choice Hero = new(Ceramic.Clay, Foliage.Broadleaf);

        public static Choice[] Balcony(System.Random rng)
        {
            var choices = new Choice[6];
            choices[0] = new Choice(Hero.Pot, Foliage.Pilea);
            choices[1] = new Choice(Ceramic.Fluted);
            choices[2] = new Choice(Ceramic.Porcelain);
            for (int i = 3; i < choices.Length; i++)
            {
                int roll = rng.Next(100);
                choices[i] = new Choice(roll < 10 ? Ceramic.Clay : roll < 55 ? Ceramic.Fluted : Ceramic.Porcelain);
            }
            for (int i = choices.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (choices[i], choices[j]) = (choices[j], choices[i]);
            }
            return choices;
        }

        public static TableMatch Compare(Ceramic pot, Foliage plant)
        {
            if (plant == Foliage.None) return TableMatch.MissingPlant;
            if (pot == Hero.Pot) return plant == Hero.Plant ? TableMatch.Both : TableMatch.CeramicOnly;
            return plant == Hero.Plant ? TableMatch.PlantOnly : TableMatch.Neither;
        }
    }

    [Serializable]
    public sealed class DetectionChances
    {
        [Range(-1,100)] public int both = -1, ceramicOnly = -1, plantOnly = -1, neither = -1;
        [Range(-1,100)] public int missingPot = -1, missingPlant = -1;

        // -1 means undecided. Callers must distinguish "not configured" from a failed roll.
        public bool TryRoll(TableMatch match, out bool detected)
        {
            int percent = match switch
            {
                TableMatch.Both => both,
                TableMatch.CeramicOnly => ceramicOnly,
                TableMatch.PlantOnly => plantOnly,
                TableMatch.Neither => neither,
                TableMatch.MissingPot => missingPot,
                TableMatch.MissingPlant => missingPlant,
                _ => -1
            };
            detected = false;
            if (percent < 0 || percent > 100) return false;
            detected = UnityEngine.Random.Range(0, 100) < percent;
            return true;
        }
    }
}
