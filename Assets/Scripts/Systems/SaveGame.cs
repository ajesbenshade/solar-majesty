using System;
using System.Collections.Generic;

namespace SolarMajesty
{
    /// <summary>
    /// Versioned full-world snapshot. Continue applies flags (with remaining work), specialist
    /// combat state and poses, living fauna poses, den scouted/cleared, node remaining,
    /// mission hold, and formed parties. Campus / stockpile / research still also live in the
    /// legacy PlayerPrefs blobs so an older slot without this file still loads the settlement.
    /// Shape is JsonUtility-friendly: concrete [Serializable] classes and Lists only, no dictionaries.
    /// </summary>
    [Serializable]
    public sealed class SaveGame
    {
        /// <summary>Bump when a field's meaning changes. Readers reject unknown future versions.</summary>
        public const int CurrentVersion = 9; // v9: civ (v8: settlement.population counts worker drones)

        public int version = CurrentVersion;
        public string gameVersion = "";
        public string buildGuid = "";
        public string savedAtUtc = "";
        public string label = "";
        /// <summary>
        /// Which live campaign wrote this file. Empty on saves from older builds.
        /// A new campaign uses a fresh stamp so leftover autosaves and world files
        /// stay on disk and are not loaded by accident. Load still reads them.
        /// </summary>
        public string campaignStamp = "";
        public double playSeconds;
        public long simSteps;
        /// <summary>Simulation random stream (<see cref="SimRng.State"/>). Zero on older saves.</summary>
        public long rngState;
        /// <summary>Next robot id (<see cref="EntityIds.NextId"/>). Zero on older saves.</summary>
        public int nextEntityId;

        public int body;
        /// <summary>The same world by its text key (<see cref="CelestialBodyProfile.Key"/>). Empty on older saves.</summary>
        public string bodyKey = "";
        /// <summary>The world's name when it is not one of the five Sol worlds, for the load menu. Empty otherwise.</summary>
        public string bodyName = "";
        public int seed;
        public int highestUnlocked;
        // Null only on legacy saves; an empty encoded roster is a valid snapshot.
        public string rosterBlob;
        public bool firstHourDemo;
        public bool tutorialDone;
        /// <summary>
        /// The campaign's civilization, as a <see cref="CivId"/> number. Fixed for the slot across
        /// worlds. Files from before v9 have none and load as 0 (None: no perks), which is the
        /// game they were played in. TODO(multiplayer): becomes one entry per player.
        /// </summary>
        public int civ;
        /// <summary>
        /// This world's tallies, so achievements like Full Crew or Rebuilder survive quit and Continue.
        /// Older files read as zeros, which is what they already had after a reload.
        /// </summary>
        public RunStats stats = new RunStats();

        public bool MatchesWorld(CelestialBodyId expectedBody, int expectedSeed) =>
            body == (int)expectedBody && seed == expectedSeed;

        /// <summary>
        /// As above, and the world keys must agree. A save from before keys existed counts as the
        /// Sol world its number names.
        /// </summary>
        public bool MatchesWorld(CelestialBodyProfile expected, int expectedSeed) =>
            IsWorld(expected) && seed == expectedSeed;

        /// <summary>True when this save was taken on <paramref name="expected"/>, whatever its seed.</summary>
        public bool IsWorld(CelestialBodyProfile expected)
        {
            if (expected == null || body != (int)expected.Id) return false;
            string mine = string.IsNullOrEmpty(bodyKey) ? CelestialBodyCatalog.KeyOf(expected.Id) : bodyKey;
            return mine == expected.Key;
        }

        public SaveStockpile stockpile = new SaveStockpile();
        public SaveSettlementState settlement = new SaveSettlementState();
        public SaveResearchState research = new SaveResearchState();
        public SaveMissionState mission = new SaveMissionState();
        public SaveReplayState replay = new SaveReplayState();
        // Null in older saves: use the normal fresh village/collector defaults.
        public SaveVillageGrowth villageGrowth;
        public SaveCollectors collectors;
        /// <summary>Null in older saves: every orbital power starts ready.</summary>
        public SaveOrbital orbital;

        public List<SaveBuilding> buildings = new List<SaveBuilding>();
        public List<SaveFlag> flags = new List<SaveFlag>();
        public List<SaveAgent> agents = new List<SaveAgent>();
        public List<SaveFauna> fauna = new List<SaveFauna>();
        public List<SaveNode> nodes = new List<SaveNode>();
        public List<SaveLair> lairs = new List<SaveLair>();
        public List<SaveParty> parties = new List<SaveParty>();
        public List<SaveRosterEntry> roster = new List<SaveRosterEntry>();
        /// <summary>
        /// Re-fabs under way. The wreck is spent and the EU paid when one is queued, so a save
        /// without them lost the robot. Empty in older saves.
        /// </summary>
        public List<SaveRefab> refabs = new List<SaveRefab>();

        /// <summary>Human-readable one-liner for a load menu row.</summary>
        public string Describe()
        {
            string when = string.IsNullOrEmpty(savedAtUtc) ? Loc.S("unknown") : savedAtUtc;
            var hours = TimeSpan.FromSeconds(playSeconds);
            // A generated world is named, not translated.
            string where = string.IsNullOrEmpty(bodyName) ? Loc.S(BodyName((CelestialBodyId)body)) : bodyName;
            string robots = agents.Count == 1
                ? Loc.F("{0} robot", agents.Count)
                : Loc.F("{0} robots", agents.Count);
            return Loc.F("{0} · {1} modules · {2} · {3} · {4}",
                where, buildings.Count, robots, hours.ToString("hh\\:mm"), when);
        }

        private static string BodyName(CelestialBodyId id)
        {
            switch (id)
            {
                case CelestialBodyId.Earth: return "Earth";
                case CelestialBodyId.Luna: return "Luna";
                case CelestialBodyId.Mars: return "Mars";
                case CelestialBodyId.Belt: return "Belt";
                case CelestialBodyId.Europa: return "Europa";
                default: return id.ToString();
            }
        }
    }

    [Serializable]
    public sealed class SaveVillageGrowth
    {
        public float cooldown;
        public int plotSalt;
        public bool hasProject;
        public int category;
        public int x, y;
        public float progress;
    }

    [Serializable]
    public sealed class SaveCollectors
    {
        public List<SaveCollector> agents = new List<SaveCollector>();
        // Durations, not absolute simulation timestamps.
        public List<float> replacementSeconds = new List<float>();
    }

    [Serializable]
    public sealed class SaveCollectorBuilding
    {
        public int category;
        public float px, py, pz;
    }

    [Serializable]
    public sealed class SaveCollector
    {
        public float px, py, pz;
        public float health;
        public int carry;
        public int state;
        public float rest, robberyCooldown;
        public SaveCollectorBuilding home, target;
    }

    [Serializable]
    public sealed class SaveStockpile
    {
        public int regolith;
        public int waterIce;
        public int metals;
        public int power;
    }

    [Serializable]
    public sealed class SaveSettlementState
    {
        /// <summary>
        /// Worker drones housed at the charging stations (v8). Older saves hold 0 (gold-only builds)
        /// or the retired colonist census; either way it is clamped to the berths on load.
        /// </summary>
        public int population;
        public int populationGoal;
        /// <summary>Seconds until the next drone (v8); 0 means a full interval.</summary>
        public float droneSeconds;
        public int villageHabs;
        public int bonusBeds;
        public bool hasOutpost;
        public bool everHadHab;
    }

    [Serializable]
    public sealed class SaveResearchState
    {
        /// <summary>Unlocked tech ids as ints.</summary>
        public List<int> unlocked = new List<int>();
        public int activeTech;
        public float activeProgress;
        public float bankedScience;
        public List<SaveResearchProgress> progress = new List<SaveResearchProgress>();
    }

    [Serializable]
    public sealed class SaveResearchProgress
    {
        public int tech;
        public float science;
    }

    [Serializable]
    public sealed class SaveOrbital
    {
        /// <summary>Remaining cooldown seconds, indexed by OrbitalPowerId.</summary>
        public float[] cooldowns;
    }

    [Serializable]
    public sealed class SaveMissionState
    {
        public int state;
        public float elapsed;
        public float sustainHold;
        public bool densCleared;
        public bool sustainMet;
        public bool launchReady;
    }

    [Serializable]
    public sealed class SaveReplayState
    {
        public int mode;
        public int challenge;
        public int stance;
        /// <summary>Latched Ironman for this slot. Missing on v2 saves means open (false).</summary>
        public bool ironman;
    }

    [Serializable]
    public sealed class SaveBuilding
    {
        public int category;
        public int x;
        public int y;
        public int w;
        public int h;
        /// <summary>Construction progress in thousandths; 1000 means finished.</summary>
        public int progressMilli;
        public bool villageHab;
        public float health;
        /// <summary>Credits sitting on this HAB until a Courier walks them home.</summary>
        public int levyPurse;
        public bool laserArmed;
    }

    [Serializable]
    public sealed class SaveFlag
    {
        public int flagType;
        public float px;
        public float py;
        public float pz;
        public float bounty;
        public int escrowMetals;
        public float workDone;
        public float postedWork;
        /// <summary>Soft-claim count at save time. Restored by rebinding specialists, not copied blindly.</summary>
        public int claimCount;
        /// <summary>Player's written orders and their parsed rules. Empty text = none (older saves).</summary>
        public FlagOrders orders;
    }

    [Serializable]
    public sealed class SaveAgent
    {
        public bool hasVeteranRecord;
        public SpecialistRecord veteran;
        public int specialistClass;
        public float px;
        public float py;
        public float pz;
        public float health;
        public float fatigue;
        public int credits;
        public bool downed;
        public float downedTimer;
        public int downCount;
        /// <summary>Index into <see cref="SaveGame.flags"/> the robot was soft-claiming, or -1.</summary>
        public int claimedFlagIndex = -1;
        /// <summary>Stable robot id. Zero on older saves: the robot keeps the id it was spawned with.</summary>
        public int entityId;
        /// <summary>HAB tax the Courier is carrying to Commons. Distinct from personal credits.</summary>
        public int levyCarry;
        /// <summary>Guild tax carried but not yet handed in.</summary>
        public int dutyCarry;
        public int level = 1;
        public int xp;
        public int suit;
        public int reviveCount;
        /// <summary>Formed party id, or -1 when unpartied.</summary>
        public int partyId = -1;
    }

    [Serializable]
    public sealed class SaveParty
    {
        public int id;
        public int leaderIndex = -1;
        public List<int> memberIndices = new List<int>();
        public int leaderClass;
        public List<int> memberClasses = new List<int>();
    }

    [Serializable]
    public sealed class SaveRosterEntry
    {
        public int specialistClass;
        public int level = 1;
        public int xp;
        public int credits;
        public int reviveCount;
        public int suit;
        public bool corpse;
    }

    /// <summary>A re-fab under way at a workshop (its centre on the plane).</summary>
    [Serializable]
    public sealed class SaveRefab
    {
        public int specialistClass;
        public float px;
        public float pz;
        public float progressSeconds;
    }

    [Serializable]
    public sealed class SaveFauna
    {
        // Index into this snapshot's lairs; -1 for roaming fauna.
        public int lairIndex = -1;
        public int kind;
        public float px;
        public float py;
        public float pz;
        public float health;
    }

    [Serializable]
    public sealed class SaveNode
    {
        public int nodeType;
        public float px;
        public float py;
        public float pz;
        public int remaining;
    }

    [Serializable]
    public sealed class SaveLair
    {
        public float px;
        public float py;
        public float pz;
        public bool cleared;
        public bool scouted;
        public bool expansionSpawned;
    }
}
