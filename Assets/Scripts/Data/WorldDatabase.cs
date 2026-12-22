using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Worlds beyond the five, as an asset. Each is a full <see cref="CelestialBodyProfile"/> with
    /// its own key; its <see cref="CelestialBodyProfile.Id"/> names the Sol world whose authored
    /// content it borrows. They are registered when the game boots. Optional: nothing ships at
    /// <c>Resources/Data/WorldDatabase</c> yet. The Sol worlds themselves are retuned through
    /// <see cref="CelestialBodyDatabase"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "WorldDatabase", menuName = "Solar Majesty/Data/World Database", order = 41)]
    public class WorldDatabase : ScriptableObject
    {
        public const string ResourcePath = CatalogDatabase.ResourceFolder + "/WorldDatabase";

        [Tooltip("Worlds beyond the five, registered at boot.")]
        public List<CelestialBodyProfile> worlds = new List<CelestialBodyProfile>();

        /// <summary>Register every world not already known. Returns how many were added.</summary>
        public int RegisterAll()
        {
            int added = 0;
            for (int i = 0; i < worlds.Count; i++)
            {
                if (CelestialBodyCatalog.Register(worlds[i])) added++;
            }
            return added;
        }

        /// <summary>Load the shipped asset, if there is one, and register its worlds.</summary>
        public static int RegisterShipped()
        {
            var shipped = Resources.Load<WorldDatabase>(ResourcePath);
            return shipped != null ? shipped.RegisterAll() : 0;
        }
    }
}
