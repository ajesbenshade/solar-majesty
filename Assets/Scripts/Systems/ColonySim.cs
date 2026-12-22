// The colony simulation core — pure C#, no MonoBehaviour.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// What the scene contributes to a simulation step: the parts that still live on
    /// MonoBehaviours (village, robots, fauna, visuals). A sim stepped without a host runs the
    /// pure systems alone, which is what tests and replays do.
    /// </summary>
    public interface IColonySimHost
    {
        /// <summary>After the settlement ticks.</summary>
        void TickVillage(float dt);

        void ResearchInputs(out int labs, out int workers, out float rateMultiplier, out float extraRate);

        /// <summary>After research ticks, before guild benefits.</summary>
        void AfterResearch();

        /// <summary>After guild benefits, before orbital cooldowns: roster, flag interest, ecology, threat.</summary>
        void TickWorld(float dt);

        /// <summary>After orbital cooldowns.</summary>
        void TickBoard(float dt);

        /// <summary>Orders that finished on this economy beat. The list is reused; do not hold it.</summary>
        void OnConstructionCompleted(List<ConstructionOrder> completed);

        /// <summary>Called before the economy ticks on a beat; returns the robots drawing upkeep.</summary>
        IReadOnlyList<SpecialistData> PrepareEconomyBeat();

        void AfterEconomyBeat();
    }

    /// <summary>
    /// One colony's simulation state and its fixed step. Owns the clock, the seeded random stream,
    /// the command queue and the pure systems, so a colony can run without a scene: in a test, in
    /// a replay, or as a second overseer in the same process.
    /// </summary>
    public sealed class ColonySim : IOverseerCommandExecutor
    {
        /// <summary>Construction and the economy advance on this beat, not every step.</summary>
        public const float EconomyBeatSeconds = 0.25f;

        /// <summary>Whose colony this is. Commands carry the same id (<see cref="OverseerCommand.overseer"/>).</summary>
        public int OverseerId { get; set; } = OverseerCommand.LocalOverseer;

        /// <summary>The world seed the random stream started from.</summary>
        public int Seed { get; }

        /// <summary>Which world this colony stands on (<see cref="CelestialBodyProfile.Key"/>).</summary>
        public string BodyKey { get; set; } = "";

        /// <summary>The run's rules as they stood when the colony began, so a replay can check it runs under the same ones.</summary>
        public RunRules Rules { get; set; }

        public SimClock Clock { get; } = new SimClock();
        public SimRng Rng { get; }
        public EntityIds EntityIds { get; } = new EntityIds();
        public OverseerCommandQueue Commands { get; } = new OverseerCommandQueue();

        public ResourceManager Resources { get; }
        public FlagManager Flags { get; }
        public BuildingPlacer Placer { get; }
        public SimpleEconomy Economy { get; }
        public Settlement Settlement { get; }
        public ResearchManager Research { get; }
        public GuildBenefitDirector GuildBenefits { get; }
        public OrbitalDirector Orbital { get; }

        /// <summary>Finished buildings, kept here only when no scene holds them (see <see cref="StructureBoard"/>).</summary>
        public StructureBoard Structures { get; } = new StructureBoard();

        /// <summary>Build menu, in the order <see cref="OverseerCommandKind.PlaceBuilding"/> indexes it.</summary>
        public IReadOnlyList<BuildingData> BuildCatalog { get; set; }

        /// <summary>Flag palette lookup for <see cref="OverseerCommandKind.PostFlag"/>.</summary>
        public Func<FlagType, FlagData> FlagCatalog { get; set; }

        /// <summary>Whether a guild's hall stands. The scene answers; without one, no hall does.</summary>
        public Func<RobotGuildId, bool> HasGuildHall { get; set; }

        /// <summary>Distance from a point to the nearest casting building. The scene answers; without one, zero.</summary>
        public Func<Vector3, float> UplinkDistance { get; set; }

        private readonly List<ConstructionOrder> _completed = new List<ConstructionOrder>(8);
        private float _beat;

        public ColonySim(int seed, EconomyTuning economyTuning = null, OrbitalTuning orbitalTuning = null)
        {
            Seed = seed;
            Rng = new SimRng(seed);
            Resources = new ResourceManager();
            Flags = new FlagManager();
            Placer = new BuildingPlacer(Resources);
            Economy = new SimpleEconomy(Resources, economyTuning);
            Settlement = new Settlement(Resources);
            Research = new ResearchManager(Resources);
            GuildBenefits = new GuildBenefitDirector();
            Orbital = new OrbitalDirector(orbitalTuning ?? new OrbitalTuning());
        }

        /// <summary>
        /// One fixed simulation step. Safe to run several times in a frame (catch-up) and zero
        /// times in a frame (paused or a very fast frame).
        /// </summary>
        public void Step(float dt, IColonySimHost host = null)
        {
            Settlement.Tick(dt);
            host?.TickVillage(dt);

            int labs = 0, workers = 0;
            float rate = 1f, extra = 0f;
            host?.ResearchInputs(out labs, out workers, out rate, out extra);
            Research.Tick(dt, labs, workers, rate, extra);
            host?.AfterResearch();

            GuildBenefits.Tick(dt);
            host?.TickWorld(dt);
            Orbital.Tick(dt);
            host?.TickBoard(dt);

            _beat += dt;
            if (_beat < EconomyBeatSeconds) return;

            _completed.Clear();
            Placer.TickConstruction(_beat, _completed);
            if (host != null)
                host.OnConstructionCompleted(_completed);
            else
            {
                // No scene will raise these buildings, so the sim keeps its own record of them.
                for (int i = 0; i < _completed.Count; i++)
                {
                    ConstructionOrder done = _completed[i];
                    if (done != null && !done.IsRefab) Structures.Note(done.WorldPosition, done.Data);
                }
            }
            Economy.Tick(_beat, host?.PrepareEconomyBeat());
            host?.AfterEconomyBeat();
            _beat = 0f;
        }

        /// <summary>
        /// Run whole steps with no scene: drain the command queue, step, repeat. Commands are
        /// applied by this class, so only the scene-free part of each one takes effect.
        /// </summary>
        public void RunSteps(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                Commands.Drain(Clock.TotalSteps, this);
                Clock.Restore(Clock.TotalSteps + 1);
                Step(Clock.StepSeconds);
            }
        }

        /// <summary>
        /// Re-run a recorded command log from the current state up to <paramref name="untilTick"/>.
        /// Each command is applied on the tick it was recorded on.
        /// </summary>
        public void Replay(IReadOnlyList<OverseerCommand> log, long untilTick)
        {
            int next = 0;
            while (Clock.TotalSteps < untilTick)
            {
                while (log != null && next < log.Count && log[next].tick <= Clock.TotalSteps)
                    Commands.Enqueue(log[next++]);
                RunSteps(1);
            }
        }

        /// <summary>
        /// Write the scene-free state into a save: clock, random stream, ids, stockpile, research,
        /// outpost, orbital recharge, rules and open flags. The scene adds the rest.
        /// </summary>
        public void CaptureInto(SaveGame save)
        {
            save.simSteps = Clock.TotalSteps;
            save.rngState = Rng.State;
            save.nextEntityId = EntityIds.NextId;
            save.seed = Seed;
            save.bodyKey = BodyKey ?? "";
            save.stockpile.regolith = Resources.Get(ResourceId.Regolith);
            save.stockpile.waterIce = Resources.Get(ResourceId.WaterIce);
            save.stockpile.metals = Resources.Get(ResourceId.Metals);
            save.stockpile.power = Resources.Get(ResourceId.Power);
            save.settlement.villageHabs = Settlement.VillageHabs;
            save.settlement.hasOutpost = Settlement.HasOutpost;
            save.settlement.everHadHab = Settlement.EverHadHab;

            save.research.unlocked.Clear();
            foreach (TechId id in Research.Unlocked)
                save.research.unlocked.Add((int)id);
            save.research.activeTech = (int)Research.ActiveTech;
            save.research.activeProgress = Research.ActiveProgress;
            save.research.bankedScience = Research.BankedScience;
            save.research.progress = Research.CaptureProgress();

            save.replay.mode = Rules.mode;
            save.replay.challenge = Rules.challenge;
            save.replay.stance = Rules.stance;
            save.replay.ironman = Rules.ironman;
            save.orbital = new SaveOrbital { cooldowns = Orbital.CaptureCooldowns() };

            save.flags.Clear();
            IReadOnlyList<FlagHandle> open = Flags.Flags;
            for (int i = 0; i < open.Count; i++)
            {
                FlagHandle f = open[i];
                if (f?.Data == null) continue;
                save.flags.Add(new SaveFlag
                {
                    flagType = (int)f.Data.flagType,
                    px = f.WorldPosition.x,
                    py = f.WorldPosition.y,
                    pz = f.WorldPosition.z,
                    bounty = f.CurrentBounty,
                    escrowMetals = f.EscrowMetals,
                    postedWork = f.PostedWork,
                    workDone = Mathf.Max(0f, f.PostedWork - Flags.GetWorkRemaining(f)),
                    claimCount = Mathf.Max(0, f.ClaimCount),
                    orders = f.Orders
                });
            }
        }

        /// <summary>
        /// Put back what <see cref="CaptureInto"/> wrote. Flags need <see cref="FlagCatalog"/>.
        /// Buildings, robots and fauna are the scene's to restore, so a sim restored alone
        /// carries on from the saved treasury, research and board, on an empty campus.
        /// </summary>
        public void RestoreFrom(SaveGame save)
        {
            if (save == null) return;
            Resources.Set(ResourceId.Regolith, save.stockpile.regolith);
            Resources.Set(ResourceId.WaterIce, save.stockpile.waterIce);
            Resources.Set(ResourceId.Metals, save.stockpile.metals);
            Resources.Set(ResourceId.Power, save.stockpile.power);
            Research.RestoreFrom(
                save.research.unlocked,
                (TechId)save.research.activeTech,
                save.research.activeProgress,
                save.research.bankedScience, save.research.progress);
            if (save.settlement.hasOutpost) Settlement.ClaimOutpost();
            Orbital.RestoreCooldowns(save.orbital?.cooldowns);
            Rules = new RunRules
            {
                mode = save.replay.mode,
                challenge = save.replay.challenge,
                stance = save.replay.stance,
                ironman = save.replay.ironman
            };

            Flags.ClearAll();
            for (int i = 0; save.flags != null && i < save.flags.Count; i++)
            {
                SaveFlag s = save.flags[i];
                FlagData data = FlagCatalog?.Invoke((FlagType)s.flagType);
                if (data == null) continue;
                float posted = s.postedWork > 0.01f ? s.postedWork : data.workRequired;
                float remaining = posted - Mathf.Max(0f, s.workDone);
                if (remaining <= 0.01f) continue;
                FlagHandle handle = Flags.Post(data, new Vector3(s.px, s.py, s.pz), s.bounty);
                handle.EscrowMetals = s.escrowMetals;
                FlagBountySync.AdoptReserved(handle);
                if (s.orders != null && !string.IsNullOrWhiteSpace(s.orders.text))
                    handle.Orders = s.orders;
                Flags.RestoreProgress(handle, posted, remaining);
            }
            Economy.MatchReserved(FlagBountySync.Sum(Flags.Flags));

            Clock.Restore(save.simSteps);
            if (save.rngState != 0) Rng.State = save.rngState;
            EntityIds.Reserve(save.nextEntityId - 1);
        }

        /// <summary>Return a flag's escrow and take it down. Returns the metals refunded.</summary>
        public int CancelFlag(FlagHandle flag)
        {
            if (flag == null) return 0;
            int refund = flag.EscrowMetals;
            Economy.RefundBountyEscrow(refund);
            Flags.Cancel(flag);
            Economy.MatchReserved(FlagBountySync.Sum(Flags.Flags));
            return refund;
        }

        /// <summary>
        /// The scene-free part of each command: treasury, flags, construction orders and the
        /// buildings on <see cref="Structures"/>. Robots exist only in a scene, so the four
        /// commands that act on them find nothing to act on here.
        /// </summary>
        public void Execute(in OverseerCommand command)
        {
            switch (command.kind)
            {
                case OverseerCommandKind.PlaceBuilding:
                    BuildingData building = BuildCatalog != null && command.content >= 0 &&
                                            command.content < BuildCatalog.Count
                        ? BuildCatalog[command.content]
                        : null;
                    if (building != null)
                        Placer.TryPlace(building, command.Cell, command.World, out _, out _);
                    break;
                case OverseerCommandKind.PostFlag:
                    FlagData flagData = FlagCatalog?.Invoke((FlagType)command.content);
                    if (flagData == null) break;
                    FlagHandle posted = FlagBountySync.TryPost(Flags, Economy, flagData, command.World, command.amount);
                    if (posted != null && !string.IsNullOrWhiteSpace(command.text))
                        posted.Orders = FlagOrdersParser.Parse(command.text);
                    break;
                case OverseerCommandKind.CancelFlag:
                    if (Flags.TryGet(command.target, out FlagHandle cancelled))
                        CancelFlag(cancelled);
                    break;
                case OverseerCommandKind.StepBounty:
                    if (Flags.TryGet(command.target, out FlagHandle stepped))
                        FlagClick.TryStepBounty(Flags, Economy, stepped, command.amount);
                    break;
                case OverseerCommandKind.ActivateGuildBenefit:
                    var guild = (RobotGuildId)command.content;
                    GuildBenefits.TryActivate(guild, Research, Resources,
                        HasGuildHall != null && HasGuildHall(guild), out _);
                    break;
                case OverseerCommandKind.CastOrbital:
                    TryChargeOrbital((OrbitalPowerId)command.content, command.World, out _);
                    break;
                case OverseerCommandKind.ArmWatchtower:
                    TryArmWatchtower(command.World);
                    break;
                case OverseerCommandKind.SetWorkplaceClass:
                    StructureBoard.Entry workplace = Structures.Find(command.World);
                    if (workplace == null || workplace.Category == BuildingCategory.Habitat) break;
                    workplace.PreferredClass = (SpecialistClass)command.content;
                    workplace.HasPreferredClass = true;
                    break;
                case OverseerCommandKind.PostAttractFlag:
                    PostAttractFlag(command.World, command.amount);
                    break;
                case OverseerCommandKind.ChangeSpeed:
                    // Speed sets how many steps a frame runs, never what a step does.
                    break;
                case OverseerCommandKind.PayFobotYard:
                case OverseerCommandKind.RefabRookie:
                case OverseerCommandKind.FormParty:
                case OverseerCommandKind.DisbandParty:
                    // These act on robots. A sim without a scene has none: nobody is down, there
                    // is no wreck to re-fab and no one to form up.
                    break;
            }
        }

        /// <summary>Pay to arm the watchtower standing at <paramref name="at"/>. False when there is none, it is armed, or the treasury is short.</summary>
        public bool TryArmWatchtower(Vector3 at)
        {
            StructureBoard.Entry tower = Structures.Find(at);
            if (tower == null || tower.Category != BuildingCategory.Watchtower || tower.LaserArmed) return false;
            if (!Resources.TrySpend(ResourceId.Metals, CivRules.WatchtowerArmingCost(Placer.Civ))) return false;
            tower.LaserArmed = true;
            return true;
        }

        /// <summary>Post the flag that draws the building's preferred class to it. Returns the flag, or null.</summary>
        public FlagHandle PostAttractFlag(Vector3 at, float panelBounty)
        {
            StructureBoard.Entry st = Structures.Find(at);
            if (st == null || FlagCatalog == null) return null;
            FlagType type = StructureBoard.AttractFlagFor(st.Category, st.HasPreferredClass, st.PreferredClass);
            FlagData data = FlagCatalog(type) ?? FlagCatalog(FlagType.Explore);
            if (data == null) return null;
            float bounty = panelBounty >= MajestyEconomy.FlagMinBounty ? panelBounty : data.defaultBounty;
            return FlagBountySync.TryPost(Flags, Economy, data, st.At, bounty);
        }

        /// <summary>
        /// The treasury and cooldown half of an orbital cast: check, pay, start the recharge. What
        /// the power does to the map needs a scene.
        /// </summary>
        public bool TryChargeOrbital(OrbitalPowerId id, Vector3 at, out int cost)
        {
            cost = 0;
            if (!Orbital.Tuning.TryGet(id, out OrbitalPowerDef def)) return false;
            float uplink = def.target == OrbitalTarget.Colony || UplinkDistance == null ? 0f : UplinkDistance(at);
            cost = Orbital.CostAt(id, uplink);
            OrbitalCastCheck check = Orbital.Check(id, Research.IsUnlocked, Resources.Get(ResourceId.Metals), uplink);
            if (check != OrbitalCastCheck.Ok) return false;
            if (cost > 0 && !Resources.TrySpend(ResourceId.Metals, cost)) return false;
            Orbital.StartCooldown(id);
            return true;
        }

        /// <summary>
        /// A fingerprint of the scene-free state. Two sims that agree on it agree on the clock, the
        /// random stream, the stockpile, every flag and every construction order.
        /// </summary>
        public ulong StateHash()
        {
            ulong h = 14695981039346656037UL; // FNV-1a
            Mix(ref h, Clock.TotalSteps);
            Mix(ref h, Rules.mode);
            Mix(ref h, Rules.challenge);
            Mix(ref h, Rules.stance);
            Mix(ref h, Rules.ironman ? 1 : 0);
            Mix(ref h, Rng.State);
            Mix(ref h, EntityIds.NextId);
            Mix(ref h, Resources.Get(ResourceId.Regolith));
            Mix(ref h, Resources.Get(ResourceId.WaterIce));
            Mix(ref h, Resources.Get(ResourceId.Metals));
            Mix(ref h, Resources.Get(ResourceId.Power));
            Mix(ref h, Economy.EscrowedMetals);

            IReadOnlyList<FlagHandle> flags = Flags.Flags;
            Mix(ref h, flags.Count);
            for (int i = 0; i < flags.Count; i++)
            {
                FlagHandle f = flags[i];
                Mix(ref h, f.RuntimeId is int id ? id : 0);
                Mix(ref h, f.Data != null ? (int)f.Data.flagType : -1);
                Mix(ref h, f.WorldPosition.x);
                Mix(ref h, f.WorldPosition.z);
                Mix(ref h, f.CurrentBounty);
                Mix(ref h, f.EscrowMetals);
                Mix(ref h, Flags.GetWorkRemaining(f));
            }

            IReadOnlyList<ConstructionOrder> orders = Placer.Orders;
            Mix(ref h, orders.Count);
            for (int i = 0; i < orders.Count; i++)
            {
                ConstructionOrder o = orders[i];
                Mix(ref h, o.Id);
                Mix(ref h, o.GridCell.x);
                Mix(ref h, o.GridCell.y);
                Mix(ref h, o.ProgressSeconds);
            }
            Mix(ref h, Placer.Pieces.Count);

            IReadOnlyList<StructureBoard.Entry> built = Structures.Entries;
            Mix(ref h, built.Count);
            for (int i = 0; i < built.Count; i++)
            {
                StructureBoard.Entry e = built[i];
                Mix(ref h, e.At.x);
                Mix(ref h, e.At.z);
                Mix(ref h, (int)e.Category);
                Mix(ref h, e.LaserArmed ? 1 : 0);
                Mix(ref h, e.HasPreferredClass ? (int)e.PreferredClass + 1 : 0);
            }
            return h;
        }

        /// <summary>Fold one more value into a hash, for callers that extend <see cref="StateHash"/>.</summary>
        public static ulong Combine(ulong h, long value)
        {
            Mix(ref h, value);
            return h;
        }

        private static void Mix(ref ulong h, long value)
        {
            for (int i = 0; i < 8; i++)
            {
                h ^= (byte)(value >> (i * 8));
                h *= 1099511628211UL;
            }
        }

        private static void Mix(ref ulong h, float value) => Mix(ref h, BitConverter.SingleToInt32Bits(value));
    }
}
