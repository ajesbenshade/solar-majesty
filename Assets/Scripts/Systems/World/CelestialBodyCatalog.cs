using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Built-in world profiles. Campaign spine: Luna → Mars.
    /// Earth, Belt, and Europa are parked (debug / later expansion), not deleted.
    /// The profiles below are the defaults. A <see cref="CelestialBodyDatabase"/> at
    /// <c>Resources/Data/CelestialBodyDatabase</c> overrides them body by body (see Docs/DATA_CATALOGS.md).
    /// </summary>
    public static class CelestialBodyCatalog
    {
        private static CelestialBodyProfile _earth;
        private static CelestialBodyProfile _luna;
        private static CelestialBodyProfile _mars;
        private static CelestialBodyProfile _belt;
        private static CelestialBodyProfile _europa;
        private static readonly CelestialBodyId[] AllBodies =
        {
            CelestialBodyId.Earth,
            CelestialBodyId.Luna,
            CelestialBodyId.Mars,
            CelestialBodyId.Belt,
            CelestialBodyId.Europa
        };

        public static CelestialBodyId[] All => AllBodies;
        public static CelestialBodyId Last => AllBodies[AllBodies.Length - 1];

        public static CelestialBodyProfile Earth() => Get(CelestialBodyId.Earth);
        public static CelestialBodyProfile Luna() => Get(CelestialBodyId.Luna);
        public static CelestialBodyProfile Mars() => Get(CelestialBodyId.Mars);
        public static CelestialBodyProfile Belt() => Get(CelestialBodyId.Belt);
        public static CelestialBodyProfile Europa() => Get(CelestialBodyId.Europa);

        public static CelestialBodyProfile Get(CelestialBodyId id)
        {
            var overrides = Overrides;
            if (overrides.Count > 0 && overrides.TryGetValue(id, out var edited))
                return edited;
            return Default(id);
        }

        /// <summary>The built-in profile, ignoring any database asset.</summary>
        public static CelestialBodyProfile Default(CelestialBodyId id)
        {
            switch (id)
            {
                case CelestialBodyId.Earth: return _earth ??= BuiltIn(CelestialBodyId.Earth);
                case CelestialBodyId.Luna: return _luna ??= BuiltIn(CelestialBodyId.Luna);
                case CelestialBodyId.Mars: return _mars ??= BuiltIn(CelestialBodyId.Mars);
                case CelestialBodyId.Belt: return _belt ??= BuiltIn(CelestialBodyId.Belt);
                case CelestialBodyId.Europa: return _europa ??= BuiltIn(CelestialBodyId.Europa);
                default: return _luna ??= BuiltIn(CelestialBodyId.Luna);
            }
        }

        /// <summary>
        /// A fresh profile as written in code, with its key and traits: what <see cref="Default"/>
        /// caches, and what an exporter writes out.
        /// </summary>
        public static CelestialBodyProfile BuiltIn(CelestialBodyId id)
        {
            switch (id)
            {
                case CelestialBodyId.Earth:
                    return Sol(BuildEarth(), "sol.earth", new EnvironmentTraits(Atmosphere.Breathable, 1f, 15f, 0f));
                case CelestialBodyId.Mars:
                    return Sol(BuildMars(), "sol.mars", new EnvironmentTraits(Atmosphere.Thin, 0.38f, -60f, 0.4f));
                case CelestialBodyId.Belt:
                    return Sol(BuildBelt(), "sol.belt", new EnvironmentTraits(Atmosphere.None, 0.01f, -70f, 0.5f));
                case CelestialBodyId.Europa:
                    return Sol(BuildEuropa(), "sol.europa", new EnvironmentTraits(Atmosphere.None, 0.134f, -160f, 1f));
                default:
                    return Sol(BuildLuna(), "sol.luna", new EnvironmentTraits(Atmosphere.None, 0.165f, -20f, 0.6f));
            }
        }

        /// <summary>
        /// Phase 6 entry point: drop the resolved profiles and read them again, from the
        /// <see cref="CelestialBodyDatabase"/> asset or (false) from code only.
        /// </summary>
        public static void Reload(bool useAsset = true)
        {
            if (useAsset) ReloadDatabase();
            else UseDatabase(null);
        }

        private static Dictionary<CelestialBodyId, CelestialBodyProfile> _overrides;

        /// <summary>True when a database asset is supplying at least one profile.</summary>
        public static bool UsingDatabase { get; private set; }

        /// <summary>Use <paramref name="db"/> from now on; null pins the built-in profiles.</summary>
        public static void UseDatabase(CelestialBodyDatabase db) => _overrides = Resolve(db);

        /// <summary>Forget the resolved profiles; the next read loads the Resources asset again.</summary>
        public static void ReloadDatabase()
        {
            _overrides = null;
            UsingDatabase = false;
        }

        private static Dictionary<CelestialBodyId, CelestialBodyProfile> Overrides
        {
            get
            {
                if (_overrides != null) return _overrides;
                var db = CatalogDatabase.Load<CelestialBodyDatabase>(CelestialBodyDatabase.ResourcePath, out bool settled);
                var resolved = Resolve(db);
                if (settled) _overrides = resolved;
                return resolved;
            }
        }

        private static Dictionary<CelestialBodyId, CelestialBodyProfile> Resolve(CelestialBodyDatabase db)
        {
            var map = new Dictionary<CelestialBodyId, CelestialBodyProfile>();
            if (db != null)
            {
                for (int i = 0; i < AllBodies.Length; i++)
                {
                    var id = AllBodies[i];
                    var builtIn = Default(id);
                    var edited = db.Find(id, builtIn);
                    if (edited == null) continue;
                    // A database retunes a Sol world; it never renames it. An asset saved before
                    // profiles had keys comes back with none.
                    edited.Key = builtIn.Key;
                    if (edited.Traits.Equals(default(EnvironmentTraits))) edited.Traits = builtIn.Traits;
                    map[id] = edited;
                }
            }
            UsingDatabase = map.Count > 0;
            return map;
        }

        private static CelestialBodyProfile Sol(CelestialBodyProfile profile, string key, EnvironmentTraits traits)
        {
            profile.Key = key;
            profile.Traits = traits;
            return profile;
        }

        /// <summary>Keys under this prefix belong to the hand-authored worlds and cannot be registered over.</summary>
        public const string SolPrefix = "sol.";

        // Worlds added at run time (generated systems). The five Sol worlds are not in here.
        private static readonly Dictionary<string, CelestialBodyProfile> Registered =
            new Dictionary<string, CelestialBodyProfile>(System.StringComparer.Ordinal);

        public static string KeyOf(CelestialBodyId id) => Get(id).Key;

        /// <summary>Find a world by its text key: a Sol world or one added with <see cref="Register"/>.</summary>
        public static bool TryGet(string key, out CelestialBodyProfile profile)
        {
            profile = null;
            if (string.IsNullOrEmpty(key)) return false;
            for (int i = 0; i < AllBodies.Length; i++)
            {
                CelestialBodyProfile sol = Get(AllBodies[i]);
                if (sol.Key != key) continue;
                profile = sol;
                return true;
            }
            return Registered.TryGetValue(key, out profile);
        }

        /// <summary>
        /// Add a world that is not one of the five. False when it has no key, the key is taken, or
        /// the key is in the Sol namespace.
        /// </summary>
        public static bool Register(CelestialBodyProfile profile)
        {
            if (profile == null || string.IsNullOrEmpty(profile.Key)) return false;
            if (profile.Key.StartsWith(SolPrefix, System.StringComparison.Ordinal)) return false;
            if (Registered.ContainsKey(profile.Key)) return false;
            Registered.Add(profile.Key, profile);
            return true;
        }

        /// <summary>
        /// Find a world added with <see cref="Register"/>. Such a world is all data: its
        /// <see cref="CelestialBodyProfile.Id"/> names the Sol world whose authored content
        /// (dressing, sky, music, narrative) it borrows.
        /// </summary>
        public static bool TryGetRegistered(string key, out CelestialBodyProfile profile)
        {
            profile = null;
            return !string.IsNullOrEmpty(key) && Registered.TryGetValue(key, out profile);
        }

        public static int RegisteredCount => Registered.Count;

        /// <summary>Every world added with <see cref="Register"/>.</summary>
        public static IEnumerable<CelestialBodyProfile> RegisteredWorlds => Registered.Values;

        /// <summary>True for a world added with <see cref="Register"/> (its key is outside the Sol namespace).</summary>
        public static bool IsRegisteredKey(string key) =>
            !string.IsNullOrEmpty(key) && !key.StartsWith(SolPrefix, System.StringComparison.Ordinal);

        /// <summary>
        /// The name a world's files and prefs are stored under. A Sol world keeps its number, so
        /// existing saves still resolve; any other world uses its key, made safe for a file name.
        /// </summary>
        public static string StorageId(CelestialBodyProfile world) =>
            world == null ? "0" : StorageId(world.Key, world.Id);

        public static string StorageId(string key, CelestialBodyId borrowed)
        {
            if (!IsRegisteredKey(key)) return ((int)borrowed).ToString();
            var sb = new System.Text.StringBuilder("-", key.Length + 1);
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                bool safe = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-';
                sb.Append(safe ? c : '_');
            }
            return sb.ToString();
        }

        /// <summary>Forget every registered world (a new galaxy, or a test's cleanup).</summary>
        public static void ClearRegistered() => Registered.Clear();

        public static CelestialBodyId Next(CelestialBodyId id)
        {
            int n = ((int)id + 1) % AllBodies.Length;
            return AllBodies[n];
        }

        private static CelestialBodyProfile BuildEarth()
        {
            return new CelestialBodyProfile
            {
                Id = CelestialBodyId.Earth,
                DisplayName = "Earth",
                ShortCode = "EARTH",
                Briefing = "Commons is down on the claim. Place a charging station on open ground. Soil creepers chew farms (F5). Hold pop 8, then the Colony Lifter.",
                ArrivalLog = "Earth drop confirmed. Colony Commons is live. Place a charging station on open ground. Soil creepers follow the farms — Defend Area.",
                VictoryLog = "Earth secured. The Colony Lifter is on the pad. Next stop: Luna.",
                FailLog = "Earth outpost lost. Revive the robots or restart the drop.",
                EndlessLog = "Earth holds. Keep colonizing this crust — rating stands, no hop.",
                GroundLight = new Color(0.44f, 0.64f, 0.28f),
                GroundDark = new Color(0.18f, 0.30f, 0.12f),
                Horizon = new Color(0.62f, 0.76f, 0.86f),
                RockColor = new Color(0.40f, 0.36f, 0.30f),
                CraterRim = new Color(0.38f, 0.40f, 0.32f),
                CraterFloor = new Color(0.20f, 0.26f, 0.16f),
                DuneColor = new Color(0.52f, 0.48f, 0.26f),
                SoilNodeColor = new Color(0.44f, 0.32f, 0.16f),
                LairRim = new Color(0.20f, 0.10f, 0.08f),
                LairPit = new Color(0.08f, 0.05f, 0.04f),
                WaterDeep = new Color(0.08f, 0.28f, 0.48f),
                WaterShallow = new Color(0.22f, 0.58f, 0.64f),
                ForestCanopy = new Color(0.16f, 0.52f, 0.18f),
                ForestTrunk = new Color(0.32f, 0.18f, 0.08f),
                SkyTop = new Color(0.48f, 0.72f, 0.96f),
                SkyHorizon = new Color(0.88f, 0.92f, 0.97f),
                SunColor = new Color(1f, 0.97f, 0.90f),
                SunIntensity = 1.42f,
                SunEuler = new Vector3(38f, -32f, 0f),
                // Warm-neutral: was a cool (0.98, 1.00, 1.04), which read close to Luna's grade.
                GradeFilter = new Color(1.02f, 1.00f, 0.97f),
                AmbientHum = 72f,
                FillColor = new Color(0.58f, 0.70f, 0.90f),
                AmbientSky = new Color(0.46f, 0.62f, 0.88f),
                AmbientEquator = new Color(0.40f, 0.50f, 0.34f),
                AmbientGround = new Color(0.10f, 0.14f, 0.08f),
                FogColor = new Color(0.76f, 0.86f, 0.94f),
                FogStart = 26f,
                FogEnd = 200f,
                AtmosphereThickness = 1.28f,
                SkyExposure = 1.32f,
                CraterCount = 0,
                RockCount = 110,
                DuneCount = 0,
                LakeCount = 8,
                RiverCount = 5,
                ForestPatchCount = 56,
                RockFormationCount = 16,
                PoiCount = 14,
                GroundCover = EarthCover(),
                ResourceNodeCount = 10,
                LairCount = 3,
                CampusExclusion = 20f,
                MinSpacing = 8f,
                IcePolarBias = 0.25f,
                ResourceWeights = new[] { 4, 3, 3, 1 },
                LaunchTech = TechId.LunarRocket,
                PopulationGoal = 8,
                SustainHoldSeconds = 25f,
                ResearchRateMultiplier = 1.35f,
                StartRegolith = 110,
                StartWaterIce = 70,
                StartMetals = 3400,
                StartPower = 120,
                ResupplyIntervalScale = 0.78f,
                ResupplyDockFee = 0,
                FreightMetals = 8,
                FreightIce = 4,
                OutpostPowerDraw = 2,
                CampusFaunaCap = 5,
                MiteSpawnWeight = 0.65f,
                LeechSpawnWeight = 1f,
                TickSpawnWeight = 0.2f,
                WispSpawnWeight = 0f,
                CreeperSpawnWeight = 1.65f,
                HopperSpawnWeight = 0f,
                FaunaCreeperTint = new Color(0.28f, 0.42f, 0.16f, 1f)
            };
        }

        private static CelestialBodyProfile BuildLuna()
        {
            return new CelestialBodyProfile
            {
                Id = CelestialBodyId.Luna,
                DisplayName = "Luna",
                ShortCode = "LUNA",
                Briefing = "Cratered grey. Ash hoppers hit charging stations (F2). Dust ticks on ore (F5). Hold pop 12, then the Colony Lifter Mk II.",
                ArrivalLog = "Luna insertion complete. Ash hoppers hit the charging stations — Clear Threat. Dust ticks follow the mines.",
                VictoryLog = "Luna holds. Colony Lifter Mk II staged. Next stop: Mars.",
                FailLog = "The Luna yard is overrun. Revive the crew or reseed this crater field.",
                EndlessLog = "Luna holds. Keep colonizing the craters — rating stands, no hop.",
                GroundLight = new Color(0.62f, 0.58f, 0.52f),
                GroundDark = new Color(0.22f, 0.20f, 0.19f),
                Horizon = new Color(0.14f, 0.13f, 0.12f),
                RockColor = new Color(0.36f, 0.34f, 0.32f),
                CraterRim = new Color(0.70f, 0.66f, 0.60f),
                CraterFloor = new Color(0.16f, 0.15f, 0.14f),
                DuneColor = new Color(0.48f, 0.45f, 0.40f),
                SoilNodeColor = new Color(0.52f, 0.48f, 0.40f),
                LairRim = new Color(0.18f, 0.08f, 0.08f),
                LairPit = new Color(0.08f, 0.04f, 0.05f),
                SkyTop = new Color(0.03f, 0.04f, 0.09f),
                SkyHorizon = new Color(0.28f, 0.24f, 0.20f),
                // Vacuum light: near-white sun (no air to warm it), raking a little lower so
                // crater rims and modules throw readable shadows, and a thin cool ambient so
                // those shadows go deep. Earthshine (the blue fill) is what lifts them.
                SunColor = new Color(1f, 0.98f, 0.95f),
                SunIntensity = 1.45f,
                SunEuler = new Vector3(40f, -35f, 0f),
                GradeFilter = new Color(0.94f, 0.96f, 1f),
                AmbientHum = 48f,
                FillColor = new Color(0.35f, 0.48f, 0.72f),
                AmbientSky = new Color(0.22f, 0.26f, 0.36f),
                AmbientEquator = new Color(0.17f, 0.18f, 0.20f),
                AmbientGround = new Color(0.08f, 0.08f, 0.09f),
                FogColor = new Color(0.18f, 0.17f, 0.16f),
                FogStart = 90f,
                FogEnd = 420f,
                AtmosphereThickness = 0.15f,
                SkyExposure = 0.55f,
                CraterCount = 96,
                DuneCount = 0,
                RockCount = 70,
                RockFormationCount = 12,
                PoiCount = 9,
                GroundCover = LunaCover(),
                ResourceNodeCount = 24,
                LairCount = 8,
                CampusExclusion = 22f,
                MinSpacing = 9f,
                IcePolarBias = 0.55f,
                ResourceWeights = new[] { 5, 3, 2, 2 },
                LaunchTech = TechId.MarsShip,
                PopulationGoal = 12,
                SustainHoldSeconds = 40f,
                ResearchRateMultiplier = 1f,
                StartRegolith = 90,
                StartWaterIce = 55,
                StartMetals = 3000,
                StartPower = 110,
                ResupplyIntervalScale = 1.11f,
                ResupplyDockFee = 40,
                FreightMetals = 16,
                FreightIce = 8,
                OutpostPowerDraw = 2,
                CampusFaunaCap = 5,
                MiteSpawnWeight = 0.25f,
                LeechSpawnWeight = 0.65f,
                TickSpawnWeight = 1.15f,
                WispSpawnWeight = 0f,
                CreeperSpawnWeight = 0f,
                HopperSpawnWeight = 1.7f,
                FaunaHopperTint = new Color(0.52f, 0.50f, 0.46f, 1f)
            };
        }

        private static CelestialBodyProfile BuildMars()
        {
            return new CelestialBodyProfile
            {
                Id = CelestialBodyId.Mars,
                DisplayName = "Mars",
                ShortCode = "MARS",
                Briefing = "Red dust. Wisps raid solar farms (F2); dust creepers chew farms (F5). Hold pop 16, then the Colony Lifter Mk III.",
                ArrivalLog = "Mars descent. Dust wisps on the solar farms — Clear Threat. Dust creepers on farms — Defend Area.",
                VictoryLog = "Mars holds. The campaign is complete: Earth, Luna and Mars are running.",
                FailLog = "Mars outpost overwhelmed. Revive the crew to retake the yard.",
                EndlessLog = "Mars holds. Keep colonizing the red crust — rating stands, no hop.",
                // Dusty brown-orange, not blood-red: concept lit dirt is ~RGB 144/65/28 (G/R 0.45).
                // ACES + the warm sun pull G down, so the albedo carries extra G/B headroom.
                // Round 7 judge: lit dirt rendered 160/60/20 (B/R 0.12) — desaturate by lifting B.
                GroundLight = new Color(0.66f, 0.53f, 0.40f),
                GroundDark = new Color(0.44f, 0.29f, 0.20f),
                Horizon = new Color(0.56f, 0.32f, 0.20f),
                RockColor = new Color(0.36f, 0.24f, 0.16f),
                CraterRim = new Color(0.60f, 0.38f, 0.24f),
                CraterFloor = new Color(0.32f, 0.19f, 0.12f),
                DuneColor = new Color(0.52f, 0.28f, 0.14f),
                SoilNodeColor = new Color(0.62f, 0.32f, 0.16f),
                LairRim = new Color(0.22f, 0.07f, 0.05f),
                LairPit = new Color(0.10f, 0.03f, 0.02f),
                SkyTop = new Color(0.68f, 0.40f, 0.20f),
                SkyHorizon = new Color(0.94f, 0.62f, 0.32f),
                // Higher sun so flat dirt takes direct light and sun-facing rock walls stop
                // out-shining it (round 7 "beige cube" boulders); less orange so hull whites
                // read white rather than tan.
                // Yaw -20: the iso camera looks along +x+z, so the sun must light -x / -z faces
                // or every camera-facing hull side sits on its own terminator (round 9: HAB dark
                // tan, rocket 40 % brown core). Shadows fall left and slightly up-frame.
                SunColor = new Color(1f, 0.91f, 0.72f),
                SunIntensity = 1.12f,
                SunEuler = new Vector3(38f, -20f, 0f),
                GradeFilter = new Color(1.00f, 0.99f, 0.97f),
                AmbientHum = 58f,
                FillColor = new Color(0.92f, 0.90f, 0.88f),
                // Lifted sky/ground fill so shadowed dirt reads >= 60 % of lit dirt (concept
                // shadows are soft tints, not two-tone plates). Sun shadowStrength drops with it.
                AmbientSky = new Color(0.72f, 0.62f, 0.54f),
                AmbientEquator = new Color(0.58f, 0.46f, 0.38f),
                AmbientGround = new Color(0.34f, 0.22f, 0.14f),
                // Pale dusty haze: concept far-ground edge ~RGB 222/140/80 *after* the ACES
                // grade, which pulls 222/140/79 down to ~200/134/66, so the raw value sits higher.
                FogColor = new Color(0.98f, 0.61f, 0.40f),
                // Play-ortho 10 reference (pitch 30°, cam y 22): focus 44 m, ground 27–61 m.
                // FogEnd sits well past the top of that frame so the far dirt is a salmon *hint*
                // (~28 %), not an opaque wall. DemoAtmosphere.SyncFog stretches this ramp with
                // live ortho / camera height — a fixed FogEnd of 61 m filled zoomed-out shots.
                FogStart = 48f,
                FogEnd = 95f,
                AtmosphereThickness = 1.08f,
                SkyExposure = 1.10f,
                CraterCount = 56,
                DuneCount = 64,
                RockCount = 80,
                RockFormationCount = 16,
                PoiCount = 10,
                GroundCover = MarsCover(),
                ResourceNodeCount = 24,
                LairCount = 10,
                CampusExclusion = 22f,
                MinSpacing = 8.5f,
                IcePolarBias = 0.82f,
                ResourceWeights = new[] { 3, 5, 2, 2 },
                LaunchTech = TechId.BeltHauler,
                PopulationGoal = 16,
                SustainHoldSeconds = 50f,
                ResearchRateMultiplier = 0.9f,
                StartRegolith = 100,
                StartWaterIce = 65,
                StartMetals = 3200,
                StartPower = 120,
                ResupplyIntervalScale = 1.33f,
                ResupplyDockFee = 60,
                FreightMetals = 22,
                FreightIce = 10,
                OutpostPowerDraw = 2,
                CampusFaunaCap = 6,
                MiteSpawnWeight = 0.7f,
                LeechSpawnWeight = 0.4f,
                TickSpawnWeight = 0.2f,
                WispSpawnWeight = 1.25f,
                CreeperSpawnWeight = 1.15f,
                HopperSpawnWeight = 0.55f,
                FaunaCreeperTint = new Color(0.62f, 0.32f, 0.14f, 1f),
                FaunaHopperTint = new Color(0.72f, 0.38f, 0.16f, 1f),
                FaunaWispTint = new Color(0.82f, 0.52f, 0.28f, 1f)
            };
        }

        private static CelestialBodyProfile BuildBelt()
        {
            return new CelestialBodyProfile
            {
                Id = CelestialBodyId.Belt,
                DisplayName = "Asteroid Belt",
                ShortCode = "BELT",
                Briefing = "No soil. Metal rush. Rock mites and ticks swarm mines (F5). Shard hoppers test the Commons (F2). Then Icebreaker.",
                ArrivalLog = "Belt insertion. Tether the Commons. Rock mites and ticks follow the ore — Defend Area. Shard hoppers raid charging stations — Clear Threat.",
                VictoryLog = "Belt claim holds. Icebreaker staged.",
                FailLog = "The rocks took the outpost. Revive the robots or abandon this cluster.",
                EndlessLog = "Belt claim holds. Keep stripping the rocks — rating stands, no hop.",
                // Dark carbonaceous rock, but lit enough that rubble, craters and rigs read.
                GroundLight = new Color(0.40f, 0.37f, 0.33f),
                GroundDark = new Color(0.17f, 0.16f, 0.15f),
                Horizon = new Color(0.04f, 0.04f, 0.05f),
                RockColor = new Color(0.38f, 0.34f, 0.30f),
                CraterRim = new Color(0.28f, 0.26f, 0.24f),
                CraterFloor = new Color(0.12f, 0.11f, 0.10f),
                DuneColor = new Color(0.30f, 0.28f, 0.24f),
                SoilNodeColor = new Color(0.45f, 0.42f, 0.36f),
                LairRim = new Color(0.16f, 0.08f, 0.06f),
                LairPit = new Color(0.06f, 0.03f, 0.03f),
                SkyTop = new Color(0.01f, 0.01f, 0.02f),
                SkyHorizon = new Color(0.08f, 0.07f, 0.09f),
                SunColor = new Color(1f, 0.95f, 0.85f),
                SunIntensity = 1.55f,
                SunEuler = new Vector3(22f, 48f, 0f),
                GradeFilter = new Color(0.92f, 0.93f, 1f),
                AmbientHum = 38f,
                FillColor = new Color(0.36f, 0.38f, 0.48f),
                AmbientSky = new Color(0.20f, 0.22f, 0.30f),
                AmbientEquator = new Color(0.22f, 0.20f, 0.19f),
                AmbientGround = new Color(0.09f, 0.08f, 0.08f),
                FogColor = new Color(0.12f, 0.12f, 0.14f),
                FogStart = 40f,
                FogEnd = 220f,
                AtmosphereThickness = 0.04f,
                SkyExposure = 0.42f,
                CraterCount = 18,
                RockCount = 220,
                DuneCount = 0,
                RockFormationCount = 12,
                PoiCount = 9,
                GroundCover = BeltCover(),
                ResourceNodeCount = 28,
                LairCount = 7,
                CampusExclusion = 16f,
                MinSpacing = 6.5f,
                IcePolarBias = 0.2f,
                ResourceWeights = new[] { 2, 7, 2, 4 },
                Kit = TerrainKit.AsteroidField,
                LaunchTech = TechId.Icebreaker,
                ExtractYieldScale = 1.35f,
                FarmYieldScale = 0.35f,
                MineYieldScale = 1.45f,
                PowerDrawScale = 1.1f,
                AsteroidIsletCount = 22,
                PopulationGoal = 10,
                SustainHoldSeconds = 35f,
                ResearchRateMultiplier = 1.05f,
                StartRegolith = 70,
                StartWaterIce = 40,
                StartMetals = 3800,
                StartPower = 110,
                ResupplyIntervalScale = 1.67f,
                ResupplyDockFee = 80,
                FreightMetals = 30,
                FreightIce = 8,
                OutpostPowerDraw = 3,
                MoveSpeedScale = 1.18f,
                FaunaSpeedScale = 1.28f,
                FaunaAggroScale = 1.15f,
                CampusFaunaCap = 6,
                MiteSpawnWeight = 1.7f,
                LeechSpawnWeight = 0.35f,
                TickSpawnWeight = 1.6f,
                CreeperSpawnWeight = 0f,
                HopperSpawnWeight = 0.95f,
                PreferMineMites = true,
                LairStalkerBudget = 2,
                AmbientThreat = 0.10f,
                ExpansionThreat = 0.022f,
                FaunaMiteTint = new Color(0.38f, 0.32f, 0.28f, 1f),
                FaunaHopperTint = new Color(0.40f, 0.38f, 0.36f, 1f)
            };
        }

        private static CelestialBodyProfile BuildEuropa()
        {
            return new CelestialBodyProfile
            {
                Id = CelestialBodyId.Europa,
                DisplayName = "Europa",
                ShortCode = "EURO",
                Briefing = "Ice crust, radiation. Fissure leeches and ice wisps drain Power (F2). Ice creepers on farms (F5). Hold pop 14.",
                ArrivalLog = "Europa descent. Radiation outside the Commons. Fissure leeches and ice wisps on the solar farms — Clear Threat. Ice creepers chew greenhouses — Defend Area.",
                VictoryLog = "Europa holds. Keep building in sandbox or reseed this ice.",
                FailLog = "The crust took them. Revive, or the ice closes over the claim.",
                EndlessLog = "Europa holds. Keep colonizing the ice — rating stands, no hop.",
                GroundLight = new Color(0.78f, 0.88f, 0.92f),
                GroundDark = new Color(0.42f, 0.52f, 0.58f),
                Horizon = new Color(0.18f, 0.28f, 0.38f),
                RockColor = new Color(0.55f, 0.62f, 0.68f),
                CraterRim = new Color(0.62f, 0.72f, 0.78f),
                CraterFloor = new Color(0.32f, 0.42f, 0.52f),
                DuneColor = new Color(0.70f, 0.82f, 0.88f),
                SoilNodeColor = new Color(0.85f, 0.92f, 0.95f),
                LairRim = new Color(0.12f, 0.18f, 0.28f),
                LairPit = new Color(0.04f, 0.08f, 0.14f),
                WaterDeep = new Color(0.12f, 0.32f, 0.48f),
                WaterShallow = new Color(0.55f, 0.78f, 0.88f),
                SkyTop = new Color(0.06f, 0.10f, 0.22f),
                SkyHorizon = new Color(0.35f, 0.48f, 0.62f),
                SunColor = new Color(0.82f, 0.90f, 1f),
                SunIntensity = 0.85f,
                SunEuler = new Vector3(28f, 12f, 0f),
                GradeFilter = new Color(0.82f, 0.94f, 1f),
                AmbientHum = 44f,
                FillColor = new Color(0.35f, 0.55f, 0.75f),
                AmbientSky = new Color(0.22f, 0.32f, 0.48f),
                AmbientEquator = new Color(0.40f, 0.52f, 0.58f),
                AmbientGround = new Color(0.18f, 0.24f, 0.28f),
                FogColor = new Color(0.55f, 0.70f, 0.82f),
                FogStart = 35f,
                FogEnd = 200f,
                AtmosphereThickness = 0.22f,
                SkyExposure = 0.62f,
                CraterCount = 24,
                RockCount = 48,
                DuneCount = 0,
                RockFormationCount = 10,
                PoiCount = 9,
                GroundCover = EuropaCover(),
                // Europa's surface is frozen solid (~100 K): no open lakes or rivers. The ice
                // shell reads through lineae, chaos rafts and fresh craters in the height field.
                LakeCount = 0,
                RiverCount = 0,
                ResourceNodeCount = 22,
                LairCount = 9,
                CampusExclusion = 20f,
                MinSpacing = 8f,
                IcePolarBias = 0.12f,
                ResourceWeights = new[] { 2, 2, 7, 3 },
                Kit = TerrainKit.IceCrust,
                LaunchTech = TechId.None,
                ExtractYieldScale = 1.15f,
                FarmYieldScale = 1.4f,
                MineYieldScale = 0.6f,
                PowerDrawScale = 1.55f,
                IcePlateCount = 16,
                PopulationGoal = 14,
                SustainHoldSeconds = 45f,
                ResearchRateMultiplier = 0.8f,
                StartRegolith = 80,
                StartWaterIce = 95,
                StartMetals = 2600,
                StartPower = 150,
                ResupplyIntervalScale = 2f,
                ResupplyDockFee = 100,
                FreightMetals = 0,
                FreightIce = 0,
                OutpostPowerDraw = 3,
                MoveSpeedScale = 0.88f,
                RadiationDrainPerSecond = 0.012f,
                RadiationSafeRadius = 22f,
                FaunaSpeedScale = 0.92f,
                FaunaAggroScale = 1.22f,
                CampusFaunaCap = 6,
                MiteSpawnWeight = 0.3f,
                LeechSpawnWeight = 1.8f,
                TickSpawnWeight = 0f,
                WispSpawnWeight = 1.6f,
                CreeperSpawnWeight = 1.05f,
                HopperSpawnWeight = 0f,
                LairStalkerBudget = 3,
                AmbientThreat = 0.16f,
                ExpansionThreat = 0.02f,
                FaunaLeechTint = new Color(0.32f, 0.82f, 0.95f, 1f),
                FaunaCreeperTint = new Color(0.72f, 0.88f, 0.90f, 1f)
            };
        }
        // ------------------------------------------------------------------ ground cover
        // Instanced undergrowth per world. Density is per 100 m2 where the layer is fully welcome;
        // affinity weights the terrain splat (R dust/soil, G rock, B vegetation/feature, A wet/floor).

        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

        private static GroundCoverLayer L(GroundCoverKind kind, float density, float sMin, float sMax, Color a, Color b,
            Vector4 affinity, float cluster = 0f, float threshold = 0f, bool shadows = false, float sink = 0f) =>
            GroundCoverLayer.Of(kind, density, sMin, sMax, a, b, affinity, cluster, threshold, shadows, sink);

        private static GroundCoverLayer[] EarthCover() => new[]
        {
            L(GroundCoverKind.GrassTuft, 80f, 0.38f, 0.72f, C(0.30f, 0.50f, 0.17f), C(0.46f, 0.62f, 0.23f), new Vector4(0.5f, 0.05f, 1f, 0.6f), 9f, 0.18f),
            L(GroundCoverKind.GrassTuft, 12f, 0.4f, 0.7f, C(0.55f, 0.58f, 0.27f), C(0.66f, 0.62f, 0.34f), new Vector4(0.6f, 0.1f, 1f, 0.2f), 16f, 0.55f),
            L(GroundCoverKind.TallGrass, 8f, 0.55f, 0.85f, C(0.46f, 0.60f, 0.22f), C(0.66f, 0.64f, 0.32f), new Vector4(0.3f, 0f, 1f, 0.8f), 14f, 0.55f),
            L(GroundCoverKind.Flowers, 3.4f, 0.65f, 1.0f, C(0.95f, 0.30f, 0.28f), C(0.98f, 0.82f, 0.30f), new Vector4(0.2f, 0f, 1f, 0.3f), 7f, 0.62f),
            L(GroundCoverKind.Flowers, 3.0f, 0.65f, 1.0f, C(0.96f, 0.96f, 0.98f), C(0.68f, 0.56f, 0.96f), new Vector4(0.2f, 0f, 1f, 0.3f), 8f, 0.64f),
            L(GroundCoverKind.Fern, 1.4f, 0.5f, 0.95f, C(0.24f, 0.46f, 0.17f), C(0.38f, 0.58f, 0.20f), new Vector4(0.3f, 0.1f, 1f, 0.6f), 12f, 0.6f),
            L(GroundCoverKind.Bush, 0.8f, 0.7f, 1.5f, C(0.18f, 0.36f, 0.13f), C(0.32f, 0.50f, 0.18f), new Vector4(0.3f, 0.2f, 1f, 0.4f), 18f, 0.5f, true),
            L(GroundCoverKind.Reeds, 7f, 0.65f, 1.05f, C(0.40f, 0.55f, 0.24f), C(0.58f, 0.62f, 0.30f), new Vector4(0f, 0f, 0f, 1f)),
            L(GroundCoverKind.Pebbles, 2.6f, 0.5f, 1.0f, C(0.54f, 0.51f, 0.47f), C(0.68f, 0.64f, 0.58f), new Vector4(0.6f, 1f, 0.12f, 0.3f), 10f, 0.4f),
            L(GroundCoverKind.Mushrooms, 0.14f, 0.45f, 0.75f, C(0.80f, 0.20f, 0.14f), C(0.62f, 0.44f, 0.26f), new Vector4(0.4f, 0.1f, 1f, 0.5f), 10f, 0.7f),
            L(GroundCoverKind.Twigs, 0.7f, 0.8f, 1.2f, C(0.42f, 0.32f, 0.22f), C(0.56f, 0.44f, 0.28f), new Vector4(1f, 0.2f, 0.5f, 0f), 12f, 0.6f)
        };

        private static GroundCoverLayer[] LunaCover() => new[]
        {
            L(GroundCoverKind.Pebbles, 10f, 0.4f, 0.95f, C(0.50f, 0.49f, 0.47f), C(0.72f, 0.71f, 0.69f), new Vector4(1f, 1f, 0.6f, 1f), 10f, 0.3f),
            L(GroundCoverKind.Rubble, 4.5f, 0.6f, 1.3f, C(0.46f, 0.45f, 0.44f), C(0.64f, 0.63f, 0.61f), new Vector4(0.3f, 1f, 0.3f, 0.4f), 16f, 0.42f),
            L(GroundCoverKind.Boulder, 0.55f, 0.6f, 1.9f, C(0.50f, 0.49f, 0.47f), C(0.68f, 0.67f, 0.65f), new Vector4(0.4f, 1f, 0.3f, 0.4f), 0f, 0f, true, 0.12f)
        };

        private static GroundCoverLayer[] MarsCover() => new[]
        {
            L(GroundCoverKind.Pebbles, 11f, 0.4f, 0.95f, C(0.52f, 0.25f, 0.12f), C(0.68f, 0.36f, 0.19f), new Vector4(1f, 1f, 0.7f, 0.6f), 9f, 0.3f),
            L(GroundCoverKind.Rubble, 5f, 0.6f, 1.35f, C(0.42f, 0.20f, 0.10f), C(0.58f, 0.30f, 0.16f), new Vector4(0.3f, 1f, 0.4f, 0.2f), 15f, 0.42f),
            L(GroundCoverKind.Boulder, 0.65f, 0.6f, 2.0f, C(0.44f, 0.22f, 0.11f), C(0.60f, 0.32f, 0.17f), new Vector4(0.3f, 1f, 0.3f, 0.3f), 0f, 0f, true, 0.12f)
        };

        private static GroundCoverLayer[] BeltCover() => new[]
        {
            L(GroundCoverKind.Rubble, 9f, 0.5f, 1.2f, C(0.42f, 0.38f, 0.34f), C(0.60f, 0.54f, 0.46f), new Vector4(1f, 1f, 1f, 1f), 10f, 0.3f),
            L(GroundCoverKind.Pebbles, 6f, 0.45f, 0.9f, C(0.56f, 0.52f, 0.47f), C(0.72f, 0.64f, 0.50f), new Vector4(1f, 1f, 1f, 1f), 8f, 0.35f),
            L(GroundCoverKind.Boulder, 0.8f, 0.6f, 2.0f, C(0.40f, 0.37f, 0.34f), C(0.56f, 0.51f, 0.46f), new Vector4(0.5f, 1f, 0.5f, 0.5f), 0f, 0f, true, 0.12f),
            L(GroundCoverKind.Crystals, 0.55f, 0.6f, 1.4f, C(0.60f, 0.42f, 1.00f), C(0.32f, 0.86f, 0.92f), new Vector4(0.5f, 1f, 1f, 1f), 20f, 0.58f, true)
        };

        private static GroundCoverLayer[] EuropaCover() => new[]
        {
            L(GroundCoverKind.IceShards, 2.6f, 0.5f, 1.4f, C(0.82f, 0.92f, 1.00f), C(0.95f, 0.98f, 1.00f), new Vector4(1f, 1f, 0.3f, 0f), 14f, 0.45f, true),
            L(GroundCoverKind.Rubble, 6f, 0.5f, 1.1f, C(0.76f, 0.85f, 0.92f), C(0.92f, 0.96f, 1.00f), new Vector4(1f, 1f, 0.5f, 0.5f), 10f, 0.3f),
            L(GroundCoverKind.Pebbles, 4.5f, 0.45f, 0.9f, C(0.62f, 0.42f, 0.32f), C(0.76f, 0.56f, 0.45f), new Vector4(0f, 0.2f, 1f, 0f), 8f, 0.3f),
            L(GroundCoverKind.Crystals, 0.12f, 0.6f, 1.2f, C(0.55f, 0.85f, 1.00f), C(0.76f, 0.95f, 1.00f), new Vector4(1f, 1f, 1f, 1f), 18f, 0.6f, true)
        };
    }
}
