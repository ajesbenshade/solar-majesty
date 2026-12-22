using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Authored Alpha Centauri-style tech tree for the campaign spine.
    /// The table below is the default. A <see cref="TechDatabase"/> at
    /// <c>Resources/Data/TechDatabase</c> overrides it entry by entry (see Docs/DATA_CATALOGS.md).
    /// </summary>
    public static class TechCatalog
    {
        private static TechDef[] _defaults;
        private static IReadOnlyList<TechDef> _all;

        public static IReadOnlyList<TechDef> All
        {
            get
            {
                if (_all != null) return _all;
                var db = CatalogDatabase.Load<TechDatabase>(TechDatabase.ResourcePath, out bool settled);
                var resolved = Resolve(db);
                if (settled) _all = resolved;
                return resolved;
            }
        }

        /// <summary>The built-in table, ignoring any database asset.</summary>
        public static IReadOnlyList<TechDef> Defaults => _defaults ??= Build();

        /// <summary>True when a database asset is supplying the tree.</summary>
        public static bool UsingDatabase { get; private set; }

        /// <summary>Use <paramref name="db"/> from now on; null pins the built-in table.</summary>
        public static void UseDatabase(TechDatabase db) => _all = Resolve(db);

        /// <summary>Forget the resolved tree; the next read loads the Resources asset again.</summary>
        public static void ReloadDatabase()
        {
            _all = null;
            UsingDatabase = false;
        }

        /// <summary>
        /// Phase 6 entry point over the same database: <paramref name="database"/> when given, else the
        /// Resources asset, else (with <paramref name="useAsset"/> false) the built-in table.
        /// </summary>
        public static void Reload(TechDatabase database = null, bool useAsset = true)
        {
            if (database != null) UseDatabase(database);
            else if (useAsset) ReloadDatabase();
            else UseDatabase(null);
        }

        private static IReadOnlyList<TechDef> Resolve(TechDatabase db)
        {
            UsingDatabase = db != null && db.techs != null && db.techs.Count > 0;
            if (!UsingDatabase) return Defaults;
            return CatalogDatabase.Merge(
                Defaults,
                db.ToDefs(DefaultFor),
                d => d.Id,
                id => id != TechId.None,
                "TechDatabase");
        }

        private static TechDef DefaultFor(TechId id)
        {
            var list = Defaults;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == id)
                    return list[i];
            }
            return null;
        }

        public static TechDef Get(TechId id)
        {
            var list = All;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == id)
                    return list[i];
            }
            return null;
        }

        private static TechDef[] Build()
        {
            return new[]
            {
                new TechDef(
                    TechId.FieldSurvey,
                    "Field Survey",
                    "Map the apron. Root of the research tree.",
                    18f),

                new TechDef(
                    TechId.HabOps,
                    "Charger Ops",
                    "More charging slots for growth.",
                    28f,
                    new[] { TechId.FieldSurvey }),

                new TechDef(
                    TechId.ExtractBasics,
                    "Extract Basics",
                    "Farm and mine doctrine for a living stockpile.",
                    28f,
                    new[] { TechId.FieldSurvey }),

                new TechDef(
                    TechId.LabScience,
                    "Lab Science",
                    "Protocols that speed further research.",
                    28f,
                    new[] { TechId.FieldSurvey },
                    researchRateBonus: 0.35f),

                new TechDef(
                    TechId.LifeSupport,
                    "Life Support",
                    "Closed-loop air and water for a lasting colony.",
                    40f,
                    new[] { TechId.HabOps }),

                new TechDef(
                    TechId.OreRefining,
                    "Ore Refining",
                    "Turn ore into structural metals at scale.",
                    40f,
                    new[] { TechId.ExtractBasics }),

                new TechDef(
                    TechId.PowerSystems,
                    "Power Systems",
                    "Stable power for launch prep and deep work.",
                    40f,
                    new[] { TechId.ExtractBasics }),

                new TechDef(
                    TechId.MedProtocols,
                    "Med Protocols",
                    "Field triage so parties return from the rim.",
                    36f,
                    new[] { TechId.LifeSupport }),

                new TechDef(
                    TechId.DeepSurvey,
                    "Deep Survey",
                    "Find richer nodes and quieter approaches.",
                    45f,
                    new[] { TechId.LabScience }),

                new TechDef(
                    TechId.LunarRocket,
                    "Colony Lifter",
                    "Craft strong enough to leave this body.",
                    70f,
                    new[] { TechId.LifeSupport, TechId.OreRefining, TechId.PowerSystems },
                    Wallet.Credits(550),
                    unlocksLaunch: true),

                new TechDef(
                    TechId.MarsShip,
                    "Colony Lifter Mk II",
                    "Heavier lifter for the hop to Mars.",
                    100f,
                    new[] { TechId.LunarRocket, TechId.DeepSurvey, TechId.MedProtocols },
                    ResearchCost(110, 20),
                    unlocksLaunch: true),

                new TechDef(
                    TechId.BeltHauler,
                    "Colony Lifter Mk III",
                    "Final lifter. Mars is the end of the campaign.",
                    120f,
                    new[] { TechId.MarsShip, TechId.OreRefining },
                    ResearchCost(90, 25),
                    unlocksLaunch: true),

                new TechDef(
                    TechId.Icebreaker,
                    "Icebreaker",
                    "Radiation-hardened lander. Not used in the campaign.",
                    140f,
                    new[] { TechId.BeltHauler, TechId.LifeSupport, TechId.PowerSystems },
                    ResearchCost(120, 30),
                    unlocksLaunch: true),

                new TechDef(
                    TechId.GuildCharter,
                    "Guild Charter",
                    "License Horizon Lodge, Anvil Lodge, Aegis Lodge, and Triage Lodge. Flags near a hall pull that class.",
                    32f,
                    new[] { TechId.HabOps }),

                new TechDef(
                    TechId.HarvestDoctrine,
                    "Harvest Doctrine",
                    "Strip-mine doctrine. Better haul and mine ticks. Unlocks Harvester shop.",
                    48f,
                    new[] { TechId.OreRefining }),

                new TechDef(
                    TechId.AegisDoctrine,
                    "Aegis Doctrine",
                    "Hardened grid. Colony power draw drops 15%. Pairs with Aegis Watch and Rim Watch.",
                    48f,
                    new[] { TechId.PowerSystems }),

                new TechDef(
                    TechId.SurveyDoctrine,
                    "Survey Doctrine",
                    "Deep mapping. Labs tick faster. Unlocks Surveyor shop.",
                    48f,
                    new[] { TechId.DeepSurvey },
                    researchRateBonus: 0.4f),

                new TechDef(
                    TechId.PlanetaryAnvil,
                    "Planetary Anvil",
                    "Secret Project. A foundry that never cools — mines and haul surge. Extract/haul rush.",
                    160f,
                    new[] { TechId.HarvestDoctrine, TechId.OreRefining },
                    Wallet.Credits(1200),
                    secretProject: true),

                new TechDef(
                    TechId.OrbitalSkyhook,
                    "Orbital Skyhook",
                    "Secret Project. Cheap freight and free Earth dockings. Extract/haul rush.",
                    160f,
                    new[] { TechId.AegisDoctrine, TechId.LunarRocket },
                    Wallet.Credits(1000),
                    secretProject: true),

                new TechDef(
                    TechId.GeneVault,
                    "Gene Vault",
                    "Secret Project. Spare charging berths, faster drone builds, greener farms. Growth path.",
                    150f,
                    new[] { TechId.LifeSupport, TechId.MedProtocols },
                    Wallet.Credits(1400),
                    secretProject: true),

                new TechDef(
                    TechId.TerraformCharter,
                    "Terraform Charter",
                    "License a Terraformer shop. Greener farms when they work Terraform flags.",
                    44f,
                    new[] { TechId.LifeSupport, TechId.ExtractBasics }),

                new TechDef(
                    TechId.FreightDoctrine,
                    "Freight Doctrine",
                    "Haul claims between campuses. Unlocks Courier shop.",
                    44f,
                    new[] { TechId.HabOps, TechId.ExtractBasics }),

                new TechDef(
                    TechId.CoreSampling,
                    "Core Sampling",
                    "Read the crust. Better mine ticks. Unlocks Geologist shop.",
                    42f,
                    new[] { TechId.ExtractBasics, TechId.LabScience }),

                new TechDef(
                    TechId.PerimeterDoctrine,
                    "Perimeter Doctrine",
                    "Watch the rim. Unlocks Sentinel shop — they take Defend cheap.",
                    52f,
                    new[] { TechId.AegisDoctrine }),

                new TechDef(
                    TechId.ClimateLoom,
                    "Climate Loom",
                    "Secret Project. Weave weather for the crust — farms surge. Place the Loom landmark.",
                    155f,
                    new[] { TechId.TerraformCharter, TechId.LifeSupport },
                    Wallet.Credits(1600),
                    secretProject: true),

                new TechDef(
                    TechId.AegisSpire,
                    "Aegis Spire",
                    "Secret Project. A tower that calms the grid and the rim. Place the Spire landmark.",
                    165f,
                    new[] { TechId.PerimeterDoctrine, TechId.AegisDoctrine },
                    Wallet.Credits(1100),
                    secretProject: true),

                new TechDef(
                    TechId.DeepArchive,
                    "Deep Archive",
                    "Secret Project. Labs remember every sample. Place the Archive landmark.",
                    150f,
                    new[] { TechId.SurveyDoctrine, TechId.DeepSurvey },
                    Wallet.Credits(800),
                    researchRateBonus: 0.55f,
                    secretProject: true),

                new TechDef(
                    TechId.HorizonPulse,
                    "Horizon Pulse",
                    "Activate at Horizon Lodge: scouts run hot and mark dens. Costs EU.",
                    36f,
                    new[] { TechId.GuildCharter },
                    Wallet.Credits(250)),

                new TechDef(
                    TechId.AnvilOvertime,
                    "Anvil Overtime",
                    "Activate at Anvil Lodge: engineers weld faster. Costs EU.",
                    36f,
                    new[] { TechId.GuildCharter },
                    Wallet.Credits(250)),

                new TechDef(
                    TechId.AegisWatchfire,
                    "Aegis Watchfire",
                    "Activate at Aegis Lodge: robots shrug bites, batteries hit harder. Costs EU.",
                    40f,
                    new[] { TechId.GuildCharter },
                    Wallet.Credits(500)),

                new TechDef(
                    TechId.TriageFieldAid,
                    "Triage Field Aid",
                    "Activate at Triage Lodge: everyone on the dirt patches HP. Costs EU.",
                    36f,
                    new[] { TechId.GuildCharter },
                    Wallet.Credits(250)),

                new TechDef(
                    TechId.OrbitalUplink,
                    "Orbital Uplink",
                    "Satellite link: Kinetic Lance, Med-Drop, Survey Sweep, Till Audit. Cheaper near an uplink.",
                    32f,
                    new[] { TechId.LabScience },
                    Wallet.Credits(300)),

                new TechDef(
                    TechId.OrbitalConstellation,
                    "Orbital Constellation",
                    "Full constellation: Orbital Barrage, EMP Snare, Aegis Field, Revive Beacon, Repair Swarm.",
                    60f,
                    new[] { TechId.OrbitalUplink, TechId.DeepSurvey },
                    Wallet.Credits(1000))
            };
        }

        /// <summary>Research is paid in CRED only. The power argument is from the retired grid.</summary>
        private static ResourceAmount[] ResearchCost(int metals, int power = 0)
        {
            _ = power;
            return new[] { new ResourceAmount(ResourceId.Metals, Gold(metals)) };
        }

        /// <summary>Research tables were authored on the old 1/10 scale.</summary>
        private static int Gold(int oldScale) => Mathf.RoundToInt(oldScale * MajestyEconomy.GoldScale);
    }
}
