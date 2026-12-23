using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    public enum StructureRole
    {
        Core = 0,
        VillageHab = 1,
        Inn = 2,
        Camp = 3,
        Workshop = 4,
        Guild = 5
    }

    /// <summary>
    /// Selectable colony piece. Village HABs take raids first.
    /// Workshops fabricate robots. Named guild halls (Horizon / Anvil / Aegis / Triage)
    /// lock a class; flags nearby pull that class via the same workshop-bonus path
    /// (no SpecialistBrain rewrite). A generic hall can still assign SCOUT/ENG/DEF/MED.
    /// Progression is via research / campaign gates, not per-building upgrade levels.
    /// </summary>
    public class ColonyStructure : MonoBehaviour
    {
        [SerializeField] private StructureRole role = StructureRole.Core;
        [SerializeField] private float maxHealth = 48f;

        private float _health;
        private float _siphonUntil;
        private float _nextStockpileSiphon;
        private VillageExpansion _village;
        private GameObject _selectRing;
        private bool _selected;
        private readonly List<SpecialistAgent> _workers = new List<SpecialistAgent>(4);

        public StructureRole Role => role;
        public BuildingCategory Category { get; private set; } = BuildingCategory.Utility;
        public BuildingData SourceData { get; private set; }
        /// <summary>
        /// The name the inspector, alerts and logs show. The Commons is stored as "Colony Commons"
        /// and reads as the civ's home, resolved when asked so a save that changes the civ is right too.
        /// </summary>
        public string DisplayName =>
            CivHomeCopy.BuildingName(Category, _storedName, ModularBuildingFactory.BoundModifiers);
        private string _storedName = "Module";
        public SpecialistClass PreferredClass { get; private set; } = SpecialistClass.EngineerBot;
        public bool ClassLocked { get; private set; }
        public bool HasPreferredClass { get; private set; }

        public bool IsFobotYard =>
            role == StructureRole.Inn ||
            Category == BuildingCategory.Inn ||
            Category == BuildingCategory.FobotYard;
        public bool IsLandingPad => Category == BuildingCategory.LandingPad;
        public bool IsVillageHab => role == StructureRole.VillageHab;
        public bool IsWorkshop => role == StructureRole.Workshop;
        public bool IsGuild => role == StructureRole.Guild || Category == BuildingCategory.GuildHall;
        public bool IsWatchtower => Category == BuildingCategory.Watchtower;
        public bool IsAidStation => Category == BuildingCategory.AidStation;
        public bool LaserArmed { get; private set; }
        public bool IsWonder => IsWonderCategory(Category);
        public bool IsResidential =>
            role == StructureRole.VillageHab || Category == BuildingCategory.Habitat;
        /// <summary>Houses are tax buildings; there is no census, so nobody moves in.</summary>
        public int ResidentCapacity => 0;
        public int Residents { get; private set; }
        public int LevyPurse { get; private set; }
        public float LevyIdleSeconds { get; private set; }
        public float LevySitSeconds => LevyIdleSeconds;
        public bool LevyStale =>
            IsResidential && IsAlive && LevyPurse > 0 &&
            LevyIdleSeconds >= OverseerRules.LevyHabStaleSeconds;
        public bool HasVacancy => IsResidential && IsAlive && Residents < ResidentCapacity;
        public bool IsAlive => _health > 0f;
        public float Health01 => maxHealth > 0f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        /// <summary>Hit points left (the HUD prints the Commons as current/max).</summary>
        public float Health => Mathf.Max(0f, _health);
        /// <summary>Full hit points, as configured (a Commons gets its civ's value, see CivRules.CommonsHealth).</summary>
        public float MaxHealth => maxHealth;
        public Vector3 WorldPosition => transform.position;
        public bool IsSelected => _selected;
        /// <summary>Watt leeches / wisps are on this node — gen is stolen until they leave.</summary>
        public bool IsPowerSiphoned => Time.time < _siphonUntil;
        public int WorkerSlots => IsWorkshop || IsGuild ? 2 : (IsWatchtower || IsAidStation) ? 1 : 1;
        public IReadOnlyList<SpecialistAgent> Workers => _workers;
        public int WorkerCount
        {
            get
            {
                PruneWorkers();
                return _workers.Count;
            }
        }

        /// <summary>Grade a pad under the building so it sits on level ground off the yards.</summary>
        private void Start()
        {
            ClearPropsUnder();
            TerrainGrading.LevelUnder(gameObject);
        }

        public void Configure(
            StructureRole structureRole,
            VillageExpansion village,
            float hp = 48f,
            BuildingCategory category = BuildingCategory.Utility,
            BuildingData data = null,
            string displayName = null)
        {
            role = structureRole;
            _village = village;
            Category = data != null ? data.category : category;
            SourceData = data;
            _storedName = !string.IsNullOrEmpty(displayName)
                ? displayName
                : (data != null ? data.displayName : DefaultName(Category, role));
            maxHealth = hp;
            _health = hp;
            ApplyDefaultClass();
            if (Category == BuildingCategory.Habitat)
            {
                HasPreferredClass = false;
                ClassLocked = false;
            }
            EnsureSelectProxy();
            EnsureSelectRing();
            if (_selectRing != null)
            {
                float ring = Category == BuildingCategory.Commons
                    ? ColonyLayout.FootprintMeters(BuildingCategory.Commons) * 1.08f
                    : Category == BuildingCategory.LandingPad || IsWonderCategory(Category)
                    ? 6.4f
                    : HeroBuildingKits.IsHero(Category) ? 4.4f : 3.2f;
                _selectRing.transform.localScale = new Vector3(ring, 0.025f, ring);
            }
            SetSelected(false);
        }

        public void SetResidents(int count)
        {
            Residents = Mathf.Clamp(count, 0, ResidentCapacity);
            RefreshResidentPips();
        }

        public bool TryAddResident()
        {
            if (!HasVacancy) return false;
            Residents++;
            RefreshResidentPips();
            return true;
        }

        public bool AcceptsGuard(SpecialistClass cls) =>
            IsWatchtower &&
            (cls == SpecialistClass.DefenseMech || cls == SpecialistClass.SentinelMech);

        public bool AcceptsHealer(SpecialistClass cls) =>
            IsAidStation && cls == SpecialistClass.Medic;

        public bool ArmLasers()
        {
            if (!IsWatchtower || !IsAlive || LaserArmed) return false;
            LaserArmed = true;
            HeroBuildingKits.ShowWatchtowerLasers(transform, true);
            return true;
        }

        public void RestoreLevy(int amount) => SetLevyPurse(amount);

        public void AddLevy(int amount) => AccrueLevy(amount);

        public int TakeLevy() => CollectLevy();

        /// <summary>
        /// Majesty till: every building banks the gold it earns (house tax, sales, guild tax,
        /// caravans) until a tax collector walks it to Commons or a Watchtower.
        /// </summary>
        public void AccrueLevy(int amount)
        {
            if (amount <= 0 || !IsAlive) return;
            LevyPurse += amount;
            LevyIdleSeconds = 0f;
            RefreshLevyPip();
        }

        /// <summary>Alias for <see cref="LevyPurse"/> — gold waiting in this building's till.</summary>
        public int Till => LevyPurse;

        /// <summary>Tills are chests too: Commons and Watchtowers bank deposits straight into the treasury.</summary>
        public bool IsTreasuryChest => IsAlive && (Category == BuildingCategory.Commons || IsWatchtower);

        public void TickLevy(float dt)
        {
            if (!IsAlive || LevyPurse <= 0)
            {
                LevyIdleSeconds = 0f;
                return;
            }

            LevyIdleSeconds += Mathf.Max(0f, dt);
        }

        public int CollectLevy()
        {
            int take = LevyPurse;
            LevyPurse = 0;
            LevyIdleSeconds = 0f;
            RefreshLevyPip();
            return take;
        }

        public int StealLevy(int amount)
        {
            int purse = LevyPurse;
            int take = LevyMath.Steal(ref purse, amount);
            LevyPurse = purse;
            if (LevyPurse <= 0)
                LevyIdleSeconds = 0f;
            RefreshLevyPip();
            return take;
        }

        public void TickLevySit(float dt) => TickLevy(dt);

        /// <summary>A pest nibble starts the sit clock over.</summary>
        public void ResetLevySit() => LevyIdleSeconds = 0f;

        public void SetLevyPurse(int amount)
        {
            LevyPurse = Mathf.Max(0, amount);
            if (LevyPurse <= 0)
                LevyIdleSeconds = 0f;
            RefreshLevyPip();
        }

        private void RefreshResidentPips()
        {
            Transform existing = transform.Find("ResidentPips");
            if (existing != null)
                Destroy(existing.gameObject);
            if (!IsResidential || Residents <= 0) return;

            var root = new GameObject("ResidentPips").transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(0f, 3.65f, 0f);
            for (int i = 0; i < Residents; i++)
            {
                var pip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                pip.name = $"Pip_{i}";
                pip.transform.SetParent(root, false);
                pip.transform.localPosition = new Vector3((i - (Residents - 1) * 0.5f) * 0.35f, 0f, 0f);
                pip.transform.localScale = Vector3.one * 0.18f;
                Object.Destroy(pip.GetComponent<Collider>());
                var rend = pip.GetComponent<Renderer>();
                if (rend != null)
                {
                    var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")
                                           ?? Shader.Find("Sprites/Default"));
                    var c = new Color(0.96f, 0.42f, 0.08f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                    else if (mat.HasProperty("_Color")) mat.color = c;
                    rend.sharedMaterial = mat;
                }
            }
        }

        private static Material _levyPipMat;

        /// <summary>Gold bead over the roof; it swells as the till fills so a fat till reads at a glance.</summary>
        private void RefreshLevyPip()
        {
            Transform existing = transform.Find("LevyPip");
            if (LevyPurse <= 0)
            {
                if (existing != null)
                    ColonyVisualUtility.DestroyNow(existing.gameObject);
                return;
            }

            if (existing == null)
            {
                var pip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                pip.name = "LevyPip";
                pip.transform.SetParent(transform, false);
                pip.transform.localPosition = new Vector3(0f, 4.15f, 0f);
                ColonyVisualUtility.DestroyNow(pip.GetComponent<Collider>());
                existing = pip.transform;

                if (_levyPipMat == null)
                {
                    _levyPipMat = new Material(Shader.Find("Universal Render Pipeline/Lit")
                                               ?? Shader.Find("Sprites/Default"));
                    var c = new Color(0.98f, 0.82f, 0.22f);
                    if (_levyPipMat.HasProperty("_BaseColor")) _levyPipMat.SetColor("_BaseColor", c);
                    else if (_levyPipMat.HasProperty("_Color")) _levyPipMat.color = c;
                }
                var rend = existing.GetComponent<Renderer>();
                if (rend != null) rend.sharedMaterial = _levyPipMat;
            }

            float s = Mathf.Clamp(0.22f + 0.1f * Mathf.Log10(1f + LevyPurse / 25f), 0.22f, 0.55f);
            existing.localScale = Vector3.one * s;
        }

        public void SetPreferredClass(SpecialistClass cls)
        {
            if (ClassLocked) return;
            PreferredClass = cls;
            HasPreferredClass = true;
            if (IsGuild)
                _storedName = GuildNameFor(cls);
        }

        public bool HasOpenSlot()
        {
            PruneWorkers();
            return _workers.Count < WorkerSlots;
        }

        public bool TryClockIn(SpecialistAgent agent)
        {
            if (agent == null || !IsAlive) return false;
            PruneWorkers();
            if (_workers.Contains(agent)) return true;
            if (_workers.Count >= WorkerSlots) return false;
            if (HasPreferredClass && agent.Data != null &&
                agent.Data.specialistClass != PreferredClass &&
                !AcceptsGuard(agent.Data.specialistClass) &&
                !AcceptsHealer(agent.Data.specialistClass))
                return false;
            _workers.Add(agent);
            return true;
        }

        public void ClockOut(SpecialistAgent agent)
        {
            if (agent == null) return;
            _workers.Remove(agent);
        }

        public void ApplyRaidDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            _health -= amount;
            RefreshDamageVisual();
            if (_health <= 0f)
                Collapse();
        }

        /// <summary>Leech/wisp is on this node this frame (HUD / latch lifetime). Gen drain is stacked in GameLoop.</summary>
        public void NotePowerSiphon(float seconds = 1.25f)
        {
            if (!IsAlive || Category != BuildingCategory.Power) return;
            _siphonUntil = Time.time + Mathf.Max(0.2f, seconds);
        }

        /// <summary>
        /// Stockpile snk while latched. Rate-limited per node so stacked leeches cannot
        /// dump the battery before a specialist walks over and posts Clear Threat.
        /// </summary>
        public void TrySiphonStockpile(ResourceManager resources)
        {
            if (resources == null || !IsAlive || Category != BuildingCategory.Power) return;
            if (Time.time < _nextStockpileSiphon) return;
            _nextStockpileSiphon = Time.time + OverseerRules.PowerSiphonStockpileInterval;
            resources.SpendUpTo(ResourceId.Power, OverseerRules.PowerSiphonStockpileAmount);
        }

        /// <summary>Engineer patch. Returns HP actually restored.</summary>
        public float Repair(float amount)
        {
            if (!IsAlive || amount <= 0f || !NeedsRepair) return 0f;
            float before = _health;
            _health = Mathf.Min(maxHealth, _health + amount);
            RefreshDamageVisual();
            return Mathf.Max(0f, _health - before);
        }

        public void RestoreHealth01(float value)
        {
            _health = Mathf.Clamp01(value) * maxHealth;
            RefreshDamageVisual();
        }

        public bool NeedsRepair => IsAlive && Health01 < 0.985f;

        /// <summary>Trees, rocks and grass under this building's footprint are removed when it goes up.</summary>
        private void ClearPropsUnder()
        {
            var world = FindFirstObjectByType<PlanetaryWorldGen>();
            if (world == null) return;
            float half = ColonyLayout.FootprintMeters(Category) * 0.5f + 0.6f;
            world.ClearPropsInRect(transform.position, half, half);
        }

        private Vector3 _baseScale = Vector3.one;
        private bool _capturedBaseScale;

        private void CaptureBaseScale()
        {
            if (_capturedBaseScale) return;
            _baseScale = transform.localScale;
            if (_baseScale.sqrMagnitude < 0.0001f)
                _baseScale = Vector3.one;
            _capturedBaseScale = true;
        }

        private void RefreshDamageVisual()
        {
            CaptureBaseScale();
            // Footprint-fitted kits must stay at authored scale; damage only nicks the silhouette.
            float n = 0.94f + Health01 * 0.06f;
            transform.localScale = _baseScale * n;
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            if (_selectRing != null)
                _selectRing.SetActive(selected);
        }

        public static FlagType AttractFlagFor(SpecialistClass cls)
        {
            switch (cls)
            {
                case SpecialistClass.EngineerBot: return FlagType.Build;
                case SpecialistClass.DefenseMech: return FlagType.DefendArea;
                case SpecialistClass.Medic: return FlagType.DefendArea;
                case SpecialistClass.HarvesterBot: return FlagType.Extract;
                case SpecialistClass.SurveyorBot: return FlagType.ResearchSite;
                case SpecialistClass.TerraformerBot: return FlagType.Terraform;
                case SpecialistClass.CourierBot: return FlagType.EstablishOutpost;
                case SpecialistClass.GeologistBot: return FlagType.Extract;
                case SpecialistClass.SentinelMech: return FlagType.DefendArea;
                default: return FlagType.Explore;
            }
        }

        public static string ClassLabel(SpecialistClass cls)
        {
            switch (cls)
            {
                case SpecialistClass.EngineerBot: return Loc.S("ENG");
                case SpecialistClass.DefenseMech: return Loc.S("DEF");
                case SpecialistClass.Medic: return Loc.S("REP");
                case SpecialistClass.HarvesterBot: return Loc.S("HARV");
                case SpecialistClass.SurveyorBot: return Loc.S("SURV");
                case SpecialistClass.TerraformerBot: return Loc.S("TERR");
                case SpecialistClass.CourierBot: return Loc.S("COUR");
                case SpecialistClass.GeologistBot: return Loc.S("GEO");
                case SpecialistClass.SentinelMech: return Loc.S("SENT");
                default: return Loc.S("SCOUT");
            }
        }

        public static bool IsWorkshopCategory(BuildingCategory cat) =>
            cat == BuildingCategory.ScoutWorkshop ||
            cat == BuildingCategory.EngineerWorkshop ||
            cat == BuildingCategory.DefenseWorkshop ||
            cat == BuildingCategory.MedicWorkshop ||
            cat == BuildingCategory.HarvesterWorkshop ||
            cat == BuildingCategory.SurveyorWorkshop ||
            cat == BuildingCategory.TerraformerWorkshop ||
            cat == BuildingCategory.CourierWorkshop ||
            cat == BuildingCategory.GeologistWorkshop ||
            cat == BuildingCategory.SentinelWorkshop;

        public static bool IsWonderCategory(BuildingCategory cat) =>
            cat == BuildingCategory.ClimateLoom ||
            cat == BuildingCategory.AegisSpire ||
            cat == BuildingCategory.DeepArchive;

        public static string GuildNameFor(SpecialistClass cls)
        {
            var starter = RobotGuildCatalog.ForClass(cls);
            if (starter != null)
                return starter.HallName;
            switch (cls)
            {
                case SpecialistClass.HarvesterBot: return "Harvest Lodge";
                case SpecialistClass.SurveyorBot: return "Chart Lodge";
                case SpecialistClass.TerraformerBot: return "Bloom Lodge";
                case SpecialistClass.CourierBot: return "Courier Workshop";
                case SpecialistClass.GeologistBot: return "Core Lodge";
                case SpecialistClass.SentinelMech: return "Rim Watch";
                default: return "Horizon Lodge";
            }
        }

        /// <summary>True after this workshop has fabricated its outdoor robot.</summary>
        public bool RobotFabricated { get; private set; }

        public void MarkRobotFabricated() => RobotFabricated = true;

        public void ClearRobotFabricated() => RobotFabricated = false;

        public static SpecialistClass? RobotClassForWorkshop(BuildingCategory cat)
        {
            switch (cat)
            {
                case BuildingCategory.ScoutWorkshop: return SpecialistClass.ScoutDrone;
                case BuildingCategory.EngineerWorkshop: return SpecialistClass.EngineerBot;
                case BuildingCategory.DefenseWorkshop: return SpecialistClass.DefenseMech;
                case BuildingCategory.MedicWorkshop: return SpecialistClass.Medic;
                case BuildingCategory.HarvesterWorkshop: return SpecialistClass.HarvesterBot;
                case BuildingCategory.SurveyorWorkshop: return SpecialistClass.SurveyorBot;
                case BuildingCategory.TerraformerWorkshop: return SpecialistClass.TerraformerBot;
                case BuildingCategory.CourierWorkshop: return SpecialistClass.CourierBot;
                case BuildingCategory.GeologistWorkshop: return SpecialistClass.GeologistBot;
                case BuildingCategory.SentinelWorkshop: return SpecialistClass.SentinelMech;
                default: return null;
            }
        }

        private void ApplyDefaultClass()
        {
            if (SourceData != null && SourceData.preferredOccupants != null &&
                SourceData.preferredOccupants.Length > 0)
            {
                PreferredClass = SourceData.preferredOccupants[0];
                HasPreferredClass = true;
                ClassLocked = IsWorkshop || IsGuild || IsWatchtower || IsAidStation;
                if (IsGuild)
                    _storedName = GuildNameFor(PreferredClass);
                return;
            }

            switch (Category)
            {
                case BuildingCategory.ScoutWorkshop:
                    PreferredClass = SpecialistClass.ScoutDrone;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.EngineerWorkshop:
                    PreferredClass = SpecialistClass.EngineerBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.DefenseWorkshop:
                    PreferredClass = SpecialistClass.DefenseMech;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.MedicWorkshop:
                    PreferredClass = SpecialistClass.Medic;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.HarvesterWorkshop:
                    PreferredClass = SpecialistClass.HarvesterBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.SurveyorWorkshop:
                    PreferredClass = SpecialistClass.SurveyorBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.TerraformerWorkshop:
                    PreferredClass = SpecialistClass.TerraformerBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.CourierWorkshop:
                    PreferredClass = SpecialistClass.CourierBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.GeologistWorkshop:
                    PreferredClass = SpecialistClass.GeologistBot;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.SentinelWorkshop:
                    PreferredClass = SpecialistClass.SentinelMech;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Workshop;
                    break;
                case BuildingCategory.Watchtower:
                    PreferredClass = SpecialistClass.DefenseMech;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Core;
                    break;
                case BuildingCategory.AidStation:
                    PreferredClass = SpecialistClass.Medic;
                    HasPreferredClass = true;
                    ClassLocked = true;
                    role = StructureRole.Core;
                    break;
                case BuildingCategory.GuildHall:
                    HasPreferredClass = false;
                    ClassLocked = false;
                    role = StructureRole.Guild;
                    break;
                case BuildingCategory.ClimateLoom:
                case BuildingCategory.AegisSpire:
                case BuildingCategory.DeepArchive:
                    HasPreferredClass = false;
                    ClassLocked = true;
                    role = StructureRole.Core;
                    break;
                case BuildingCategory.Farm:
                case BuildingCategory.Mine:
                case BuildingCategory.RegolithCamp:
                case BuildingCategory.Mining:
                    PreferredClass = SpecialistClass.EngineerBot;
                    HasPreferredClass = true;
                    break;
                case BuildingCategory.Defense:
                    PreferredClass = SpecialistClass.DefenseMech;
                    HasPreferredClass = true;
                    break;
                case BuildingCategory.Laboratory:
                case BuildingCategory.LandingPad:
                    PreferredClass = SpecialistClass.ScoutDrone;
                    HasPreferredClass = true;
                    break;
                case BuildingCategory.Habitat:
                    // Colonists' homes — no robot duty class.
                    HasPreferredClass = false;
                    break;
                default:
                    HasPreferredClass = false;
                    break;
            }
        }

        private static string DefaultName(BuildingCategory cat, StructureRole role)
        {
            if (role == StructureRole.VillageHab) return "Village Charger";
            if (role == StructureRole.Inn) return "Fobot Yard";
            switch (cat)
            {
                case BuildingCategory.Inn: return "Fobot Yard";
                case BuildingCategory.Commons: return "Colony Commons";
                case BuildingCategory.Habitat: return "Charging Station";
                case BuildingCategory.Farm: return "Greenhouse Farm";
                case BuildingCategory.Mine: return "Nuclear Mine";
                case BuildingCategory.RegolithCamp: return "Regolith Camp";
                case BuildingCategory.ScoutWorkshop: return "Scout Workshop";
                case BuildingCategory.EngineerWorkshop: return "Engineer Workshop";
                case BuildingCategory.DefenseWorkshop: return "Defense Workshop";
                case BuildingCategory.MedicWorkshop: return "Repair Workshop";
                case BuildingCategory.HarvesterWorkshop: return "Harvester Workshop";
                case BuildingCategory.SurveyorWorkshop: return "Surveyor Workshop";
                case BuildingCategory.TerraformerWorkshop: return "Terraformer Workshop";
                case BuildingCategory.CourierWorkshop: return "Courier Workshop";
                case BuildingCategory.GeologistWorkshop: return "Geologist Workshop";
                case BuildingCategory.SentinelWorkshop: return "Sentinel Workshop";
                case BuildingCategory.GuildHall: return "Guild Hall";
                case BuildingCategory.Market: return "Market Stall";
                case BuildingCategory.Blacksmith: return "Blacksmith";
                case BuildingCategory.FobotYard: return "Fobot Yard";
                case BuildingCategory.Watchtower: return "Watchtower";
                case BuildingCategory.AidStation: return "Aid Station";
                case BuildingCategory.ClimateLoom: return "Climate Loom";
                case BuildingCategory.AegisSpire: return "Aegis Spire";
                case BuildingCategory.DeepArchive: return "Deep Archive";
                case BuildingCategory.Power: return "Solar Farm";
                case BuildingCategory.Laboratory: return "Laboratory";
                case BuildingCategory.Defense: return "Laser Turret";
                case BuildingCategory.Mining: return "Ops Unit";
                case BuildingCategory.LandingPad: return "Landing Pad";
                default: return "Module";
            }
        }

        private void EnsureSelectProxy()
        {
            Transform existing = transform.Find("SelectProxy");
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                return;
            }

            var proxy = new GameObject("SelectProxy");
            proxy.transform.SetParent(transform, false);
            proxy.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            proxy.layer = gameObject.layer;
            var box = proxy.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            float span = Category == BuildingCategory.Commons
                ? ColonyLayout.FootprintMeters(BuildingCategory.Commons) * 0.9f
                : Category == BuildingCategory.LandingPad || IsWonderCategory(Category)
                ? 5.4f
                : HeroBuildingKits.IsHero(Category) ? 3.6f : 2.6f;
            float tall = Category == BuildingCategory.Commons ? 7f : 2.2f;
            box.size = new Vector3(span, tall, span);
            box.center = new Vector3(0f, (tall - 2.2f) * 0.5f, 0f);
        }

        private void EnsureSelectRing()
        {
            if (_selectRing != null) return;
            _selectRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _selectRing.name = "SelectRing";
            _selectRing.transform.SetParent(transform, false);
            _selectRing.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            _selectRing.transform.localScale = new Vector3(3.2f, 0.025f, 3.2f);
            ColonyVisualUtility.DestroyNow(_selectRing.GetComponent<Collider>());
            var rend = _selectRing.GetComponent<Renderer>();
            if (rend != null)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")
                                       ?? Shader.Find("Sprites/Default"));
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", new Color(0.96f, 0.42f, 0.08f, 0.85f));
                rend.sharedMaterial = mat;
            }
            _selectRing.SetActive(false);
        }

        private void PruneWorkers()
        {
            for (int i = _workers.Count - 1; i >= 0; i--)
            {
                var w = _workers[i];
                if (w == null || !w.IsAlive)
                    _workers.RemoveAt(i);
            }
        }

        private void Collapse()
        {
            for (int i = 0; i < _workers.Count; i++)
                _workers[i]?.SetWorkplace(null);
            _workers.Clear();
            _village?.NotifyCollapsed(this);
            DemoVfx.StructureWreck(transform.position);
            // Losing a module is the loudest thing that can happen to a colony; it should be felt.
            var loop = FindAnyObjectByType<GameLoop>();
            if (loop != null)
            {
                loop.ShakeCamera(0.85f, transform.position);
                // English for the Overseer voice (live line, "destroyed" picks the module-lost bark).
                loop.RaiseAlert("module_lost", $"{DisplayName} destroyed.",
                    AlertSeverity.Critical, transform.position, Loc.F("{0} destroyed.", DisplayName));
            }
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_village != null)
                _village.OnStructureDestroyed(this);
        }
    }
}
