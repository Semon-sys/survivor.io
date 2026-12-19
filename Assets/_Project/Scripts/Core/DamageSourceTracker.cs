using System;

namespace SurvivorIO.Core
{
    [Serializable]
    public struct DamageSourceEntry
    {
        public string SourceName;
        public float TotalDamage;
        public int HitCount;
        public int CritCount;
    }

    /// <summary>
    /// Zero-GC per-source cumulative damage tracker for Weapons, Pets, and Hero skills.
    /// Automatically populated by GameEvents.RaiseDamageSourceDealt and reset in GameEvents.ClearAllListeners.
    /// </summary>
    public static class DamageSourceTracker
    {
        public const int MaxTrackedSources = 32;
        private const string FallbackSourceName = "Other";

        private static readonly DamageSourceEntry[] Entries = new DamageSourceEntry[MaxTrackedSources];
        private static int entryCount;
        private static float totalTrackedDamage;

        public static int EntryCount => entryCount;
        public static float TotalTrackedDamage => totalTrackedDamage;

        public static void Record(string sourceName, float damage, bool isCrit)
        {
            if (damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage))
            {
                return;
            }

            string key = string.IsNullOrEmpty(sourceName) ? FallbackSourceName : sourceName;
            totalTrackedDamage += damage;

            for (int i = 0; i < entryCount; i++)
            {
                if (string.Equals(Entries[i].SourceName, key, StringComparison.Ordinal))
                {
                    Entries[i].TotalDamage += damage;
                    Entries[i].HitCount++;
                    if (isCrit)
                    {
                        Entries[i].CritCount++;
                    }
                    return;
                }
            }

            if (entryCount < MaxTrackedSources)
            {
                Entries[entryCount] = new DamageSourceEntry
                {
                    SourceName = key,
                    TotalDamage = damage,
                    HitCount = 1,
                    CritCount = isCrit ? 1 : 0
                };
                entryCount++;
            }
            else
            {
                int last = MaxTrackedSources - 1;
                Entries[last].TotalDamage += damage;
                Entries[last].HitCount++;
                if (isCrit)
                {
                    Entries[last].CritCount++;
                }
            }
        }

        public static DamageSourceEntry GetEntry(int index)
        {
            if (index < 0 || index >= entryCount)
            {
                return default;
            }

            return Entries[index];
        }

        public static float GetDamageForSource(string sourceName)
        {
            if (string.IsNullOrEmpty(sourceName))
            {
                return 0f;
            }

            for (int i = 0; i < entryCount; i++)
            {
                if (string.Equals(Entries[i].SourceName, sourceName, StringComparison.Ordinal))
                {
                    return Entries[i].TotalDamage;
                }
            }

            return 0f;
        }

        /// <summary>
        /// Copies all recorded sources into destination and sorts descending by TotalDamage without allocations.
        /// Returns the number of entries written.
        /// </summary>
        public static int GetSortedSnapshot(DamageSourceEntry[] destination)
        {
            if (destination == null || destination.Length == 0 || entryCount == 0)
            {
                return 0;
            }

            int count = entryCount < destination.Length ? entryCount : destination.Length;
            for (int i = 0; i < count; i++)
            {
                destination[i] = Entries[i];
            }

            // Insertion sort descending by TotalDamage (tiny N <= 32, zero GC)
            for (int i = 1; i < count; i++)
            {
                DamageSourceEntry key = destination[i];
                int j = i - 1;
                while (j >= 0 && destination[j].TotalDamage < key.TotalDamage)
                {
                    destination[j + 1] = destination[j];
                    j--;
                }
                destination[j + 1] = key;
            }

            return count;
        }

        public static void Reset()
        {
            for (int i = 0; i < entryCount; i++)
            {
                Entries[i] = default;
            }

            entryCount = 0;
            totalTrackedDamage = 0f;
        }
    }
}
