using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SolarMajesty
{
    /// <summary>
    /// Thin runtime driver for one autonomous specialist.
    /// Decisions come only from SpecialistBrain — the player never path-commands this unit.
    /// </summary>
    public class SpecialistAgent : MonoBehaviour, ITauntTarget
    {
        [Header("Data")]
        [SerializeField] private SpecialistData data;

        [Header("Think")]
        [SerializeField] private float thinkIntervalMin = 0.4f;
        [SerializeField] private float thinkIntervalMax = 0.6f;
        [SerializeField] private float bodyDanger = 0.3f;
        [SerializeField] private bool logDecisions = true;

        [Header("Movement / work")]
        [SerializeField] private float arriveDistance = 1.1f;
        [SerializeField] private float idleWanderRadius = 2.5f;
        [SerializeField] private bool useNavMesh = true;

        [Header("Needs (0-1)")]
        [SerializeField] [Range(0f, 1f)] private float fatigue;
        [SerializeField] [Range(0f, 1f)] private float healthNormalized = 1f;
        [SerializeField] [Range(0f, 1f)] private float greedHunger = 0.5f;

        [Header("Personal wallet / gear")]
        [SerializeField] private float credits;
        [SerializeField] private ShopItemId equippedSuit = ShopItemId.None;
        [SerializeField] private ShopItemId equippedAccessory = ShopItemId.None;
        [SerializeField] private ShopItemId equippedWeapon = ShopItemId.None;
        [SerializeField] private int level = 1;
        [SerializeField] private int xp;
        [SerializeField] private int reviveCount;

        [Header("Phase 2A combat")]
        [SerializeField] private float incapacitateThreshold = 0.02f;
        [SerializeField] private float recoverySeconds = 12f;
        [SerializeField] private float restHealPerSecond = 0.08f;

        [Header("Debug force (playtesting only — not player commands)")]
        [SerializeField] private bool debugForceFatigue;
        [SerializeField] [Range(0f, 1f)] private float debugFatigueValue = 0.9f;

        [Header("Presentation")]
        [SerializeField] private Color bodyTint = Color.white;

        private FlagManager _flags;
        private SpecialistBrain _brain;
        private readonly HeroMotives _motives = new HeroMotives();
        private readonly StatusEffects _statuses = new StatusEffects();
        private readonly AbilityBook _abilities = new AbilityBook();

        /// <summary>Timed conditions on this robot: regen, armor, haste, stun immunity.</summary>
        public StatusEffects Statuses => _statuses;
        public string LastAbility { get; private set; }

        // ITauntTarget: fauna forced onto this robot bite it like any other prey.
        public Vector3 TauntPosition => transform.position;
        public bool TauntAlive => !IsUntargetable;
        public void TakeTauntBite(float amount) => ApplyDamage(amount);
        public HeroMotives Motives => _motives;
        private SimpleEconomy _economy;
        private BuildingPlacer _placer;
        private CampusNavMesh _navMesh;
        private PlanetaryWorldGen _world;
        private NavMeshAgent _agent;
        private UnitMotion _motion;
        private UnitClipPlayer _clips;
        private float _clipsLookup;
        private GameLoop _loop;

        // The rules of the colony on screen; the process-wide settings when there is none.
        private RunRules Rules => _loop != null ? _loop.Rules : RunRules.Current();

        // Simulation rolls draw from the world stream. An agent built without a game loop (tests) has none.
        private float SimRange(float min, float max) =>
            _loop != null ? _loop.Rng.Range(min, max) : Random.Range(min, max);

        private float _thinkTimer;
        private BrainDecision _lastDecision;
        private LayaHeroDriver _laya;
        private FlagHandle _activeFlag;
        private bool _claimedActive;
        private readonly ClearThreatStuckWatch _stuckWatch = new ClearThreatStuckWatch();
        private Vector3 _watchSample;
        private bool _watchReady;
        private float _combatCredit;
        private float _invulnLeft;
        private float _retreatLeft;
        private float _navStall;
        private bool _navStallReady;
        private bool _directTravel;
        private Vector3 _navStallSample;
        private Vector3[] _route;
        private int _routeCorner;
        private Vector3 _routeGoal;
        private int _approachAttempt;
        private float _bestGoalDist = float.MaxValue;
        private float _noCloser;
        /// <summary>EditMode: extra blocked cells, such as a river the navmesh does not carve.</summary>
        internal System.Func<Vector3, bool> TravelBlocked;
        /// <summary>EditMode: a nav path that stays pending and never moves the body.</summary>
        internal bool PretendStalledNav;
        private bool _forceRepath;
        private object _yieldThreatId;
        private float _yieldThreatSeconds;

        /// <summary>EditMode stand-in for <see cref="GameLoop.Stalkers"/>. Production leaves this null.</summary>
        internal IReadOnlyList<DustStalkerAgent> ThreatsOverride;

        /// <summary>EditMode: travel orders do not move the transform, so a stuck claim can be tested.</summary>
        internal bool SuppressTravelForTests;
        private FlagHandle _claimAnnounced;
        private float _claimAnnouncedAt = -999f;
        private const float ClaimAnnounceWindow = 20f;
        private Vector3 _idleTarget;
        private bool _hasIdleTarget;
        private float _restTimer;
        private string _status = "boot";
        private bool _incapacitated;
        private float _recoverTimer;

        private Vector3 _baseScale = Vector3.one;
        private float _workPulse;
        private SpecialistStatusDisplay _statusDisplay;
        private GameObject _selectRing;
        private bool _selected;
        private float _geneTimer;
        private float _geneCourage;
        private float _geneSpeed;
        private float _geneWork;
        private float _shopCooldown;
        private ColonyStructure _repairTarget;
        private bool _radExposed;
        private float _radFlash;
        private bool _radToast;
        private float _stoodUpAt = -999f;
        private bool _scrapRiskLogged;
        private bool _buildLaborHit;
        private float _refusalUntil;
        private float _refusalGate;
        private string _refusalChip;
        private float _terraformerPulseTimer;
        private bool _scrapped;
        private float _innFeeTimer;
        private float _workshopRepairCooldown;
        private bool _innPaid;
        private int _levyCarry;
        private readonly DutyPurse _duty = new DutyPurse();

        public SpecialistData Data => data;
        public BrainDecision LastDecision => _lastDecision;
        public string LastReason => _lastDecision.Reason ?? "none";
        /// <summary>True when the current decision came from the local Laya model.</summary>
        public bool LastDecisionFromLaya => _laya != null && _laya.LastFromLaya;
        public float LastScore => _lastDecision.Score;
        public float Fatigue => fatigue;
        public float HealthNormalized => healthNormalized;
        public float GreedHunger => greedHunger;
        public float Credits => credits;
        public int LevyCarry => _levyCarry;
        public ShopItemId EquippedSuit => equippedSuit;
        public ShopItemId EquippedAccessory => equippedAccessory;
        public ShopItemId EquippedWeapon => equippedWeapon;
        public int LevyCarried => _levyCarry;
        /// <summary>Guild tax carried but not yet handed in.</summary>
        public int DutyCarry => _duty.Carry;
        public void RestoreDutyCarry(int amount) => _duty.Restore(amount);
        public int Level => Mathf.Clamp(level, 1, OverseerRules.LevelCap);
        public int Xp => Mathf.Max(0, xp);
        public int ReviveCount => Mathf.Max(0, reviveCount);
        public float LevelHpMul => OverseerRules.LevelHpMul(Level);
        public float LevelDpsMul => OverseerRules.LevelDpsMul(Level);
        public float GeneSecondsLeft => _geneTimer;
        public string SuitLabel =>
            equippedSuit == ShopItemId.None
                ? Loc.S("no suit")
                : (ShopCatalog.Get(equippedSuit)?.DisplayNameText ?? Loc.S("suit"));
        public string Status => _status;
        public string FlavorLine { get; private set; } = Loc.S("Booting.");

        private SpecialistServiceRecord _record;

        /// <summary>This robot's name and service record, drawn once — who the player talks to.</summary>
        public SpecialistServiceRecord Record =>
            _record ??= SpecialistIdentity.Create(data != null ? data.specialistClass : SpecialistClass.ScoutDrone);

        /// <summary>Bumps on every decision change, so a late narration line can tell it is stale.</summary>
        public int NarrationStamp { get; private set; }

        /// <summary>Names this robot in overseer commands and saves (<see cref="EntityIds"/>). Zero until spawned by the game loop.</summary>
        public int EntityId { get; set; }
        private float _nextWeldSfx;

        /// <summary>A line from <see cref="HeroNarrator"/> replaces the template flavour line.</summary>
        public void SetNarratedLine(string line)
        {
            if (!string.IsNullOrEmpty(line)) FlavorLine = line;
        }
        public SpecialistAction CurrentAction => _lastDecision.Action;
        public FlagHandle ActiveFlag => _activeFlag;
        public float BodyDanger => bodyDanger;
        public bool IsIncapacitated => _incapacitated;
        public bool IsScrapped => _scrapped;
        /// <summary>Down, scrapped, or walking home after a recovery. Fauna leave them alone.</summary>
        public bool IsUntargetable => _scrapped || _incapacitated || _invulnLeft > 0f || _retreatLeft > 0f;
        public bool IsAlive => !_scrapped && (!_incapacitated || healthNormalized > incapacitateThreshold);
        public bool IsClaiming => _claimedActive;
        public int HireMin => OverseerRules.GreedAsk(data);
        public float RecoverSecondsLeft => _incapacitated ? Mathf.Max(0f, _recoverTimer) : 0f;
        public bool ScrapRisk =>
            !_incapacitated && _stoodUpAt > 0f &&
            Time.time - _stoodUpAt < OverseerRules.ScrapWindow &&
            healthNormalized < 0.55f;
        public string RefusalChip =>
            Time.time < _refusalUntil ? _refusalChip : null;
        public bool IsSelected => _selected;
        public HeroParty Party { get; private set; }
        public bool IsPartyLeader => Party != null && Party.IsLeader(this);
        public ColonyStructure Workplace { get; private set; }

        public float EffectiveMoveSpeed =>
            (data != null ? CivRules.HeroMoveSpeed(_loop != null ? _loop.Civ : null, data.moveSpeed) : 3.5f) *
            (1f + _geneSpeed + SuitSpeedBonus()) *
            BodyMoveScale() *
            _terrainMove *
            _statuses.SpeedMul;

        // What the ground under the robot does to it, read once per simulation step.
        private float _terrainMove = 1f;
        private float _lavaFlash;
        private bool _lavaToast;

        public float EffectiveWorkRate
        {
            get
            {
                float r = (data != null ? data.workRate : 1f) *
                    (1f + _geneWork + SuitWorkBonus() + WeaponWorkBonus());
                if (_loop != null &&
                    _loop.GuildBenefits != null &&
                    _loop.GuildBenefits.IsActive(RobotGuildId.Anvil) &&
                    data != null &&
                    data.specialistClass == SpecialistClass.EngineerBot)
                    r *= 1.4f;
                return r;
            }
        }

        public float EffectiveCourage =>
            Mathf.Clamp01(((data != null ? data.courage : 0.5f) + _geneCourage) * Rules.CourageScale);

        public float ArmorMitigation
        {
            get
            {
                var suit = ShopCatalog.Get(equippedSuit);
                return suit != null ? Mathf.Clamp01(suit.ArmorMitigation) : 0f;
            }
        }

        public void SetParty(HeroParty party) => Party = party;

        public void SetWorkplace(ColonyStructure workplace)
        {
            if (Workplace == workplace) return;
            Workplace?.ClockOut(this);
            Workplace = workplace;
            Workplace?.TryClockIn(this);
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            if (_selectRing != null)
                _selectRing.SetActive(selected);
        }

        public void SetBodyDanger(float danger01) => bodyDanger = Mathf.Clamp01(danger01);

        private float _aegisUntil;

        /// <summary>Under an orbital Aegis Field: takes no damage.</summary>
        public bool IsShielded => Time.time < _aegisUntil;

        public void ApplyAegisField(float seconds)
        {
            if (seconds <= 0f || _scrapped) return;
            _aegisUntil = Mathf.Max(_aegisUntil, Time.time + seconds);
        }

        public void ApplyDamage(float amount01, bool feedback = true)
        {
            if (amount01 <= 0f || _incapacitated) return;
            if (_invulnLeft > 0f) return;
            if (IsShielded) return;
            float mitigated = amount01 * (1f - ArmorMitigation) / LevelHpMul * _statuses.IncomingMul;
            if (_loop != null &&
                _loop.GuildBenefits != null &&
                _loop.GuildBenefits.IsActive(RobotGuildId.Aegis))
                mitigated *= 0.7f;
            healthNormalized = Mathf.Clamp01(healthNormalized - mitigated);
            if (feedback)
            {
                DemoAudio.PlayBite(transform.position);
                DemoVfx.HitFlash(transform, new Color(1f, 0.25f, 0.2f));
                if (healthNormalized > incapacitateThreshold)
                    CharacterVoice.Cue(this, VoiceCue.Hurt);
            }
            if (healthNormalized <= incapacitateThreshold)
                EnterIncapacitated();
        }

        /// <summary>
        /// Hero earns gold. Majesty 2: half of every earning is guild tax. With tax carry on the
        /// hero holds it until the purse is full, then walks it to the guild (workshop) till —
        /// Commons if the workshop is gone — for a tax collector to carry home.
        /// </summary>
        public void EarnCredits(float amount, string reason = null, bool taxed = true)
        {
            if (amount <= 0f) return;
            int tax = taxed ? MajestyEconomy.HeroTax(amount) : 0;
            if (tax > 0)
            {
                var till = GuildTill();
                if (till == null)
                    tax = 0;
                else if (MajestyEconomy.Tuning.taxCarryEnabled)
                    _duty.Add(tax);
                else
                {
                    till.AccrueLevy(tax);
                    _loop?.NoteGuildTax(tax);
                }
            }
            float kept = amount - tax;
            credits += kept;
            greedHunger = Mathf.Clamp01(greedHunger - Mathf.Clamp01(MajestyEconomy.ToBrain(amount) / 120f) * 0.35f);
            if (!string.IsNullOrEmpty(reason))
                Debug.Log(FormatCreditGain(data != null ? data.displayName : null, amount, kept, tax, credits, reason));
        }

        /// <summary>
        /// Flag bounties name the full purse and both shares. A bare "+kept (flag_ClearThreat)"
        /// reads as if half the bounty vanished.
        /// </summary>
        private static string FormatCreditGain(string who, float amount, float kept, int tax, float balance, string reason)
        {
            if (TryFlagLabel(reason, out string label))
            {
                int gross = Mathf.RoundToInt(amount);
                int share = gross - tax;
                string name = string.IsNullOrEmpty(who) ? "mech" : who;
                return $"[Credits] Bounty {gross:N0} EU: {share:N0} EU to {name}, {tax:N0} EU to the till — {label}";
            }

            return $"[Credits] {who} +{kept:N0} EU ({reason}; {tax:N0} EU to the till) → {balance:N0}";
        }

        private static bool TryFlagLabel(string reason, out string label)
        {
            label = null;
            const string prefix = "flag_";
            if (string.IsNullOrEmpty(reason) || !reason.StartsWith(prefix)) return false;
            string raw = reason.Substring(prefix.Length);
            if (System.Enum.TryParse(raw, out FlagType type))
                label = SpecialistFlavor.FlagLabel(type);
            else
                label = raw;
            return true;
        }

        /// <summary>The till this hero's guild tax lands in: workshop / guild hall, else Commons.</summary>
        private ColonyStructure GuildTill()
        {
            if (Workplace != null && Workplace.IsAlive && (Workplace.IsWorkshop || Workplace.IsGuild))
                return Workplace;
            return _loop?.Village?.CommonsHub();
        }

        /// <summary>Hero spending lands in the vendor's till (Majesty: shops keep the gold until collected).</summary>
        private bool SpendAt(ColonyStructure vendor, int amount, string reason)
        {
            if (!TrySpendCredits(amount, reason)) return false;
            if (amount > 0)
            {
                var till = vendor != null && vendor.IsAlive ? vendor : _loop?.Village?.CommonsHub();
                till?.AccrueLevy(amount);
            }
            return true;
        }

        public bool TrySpendCredits(int amount, string reason = null)
        {
            if (amount <= 0) return true;
            if (credits < amount) return false;
            credits -= amount;
            if (!string.IsNullOrEmpty(reason))
                Debug.Log($"[Credits] {data?.displayName} −{amount} MET ({reason}) → {credits:F0}");
            return true;
        }

        public int StealCredits(int amount)
        {
            if (amount <= 0 || credits <= 0f) return 0;
            int take = Mathf.Min(amount, Mathf.FloorToInt(credits));
            credits -= take;
            return take;
        }

        public void AddLevyCarry(int amount)
        {
            if (amount <= 0 || _scrapped) return;
            _levyCarry += amount;
        }

        public int TakeLevyCarry()
        {
            int take = _levyCarry;
            _levyCarry = 0;
            return take;
        }

        public int StealLevyCarry(int amount)
        {
            int purse = _levyCarry;
            int take = LevyMath.Steal(ref purse, amount);
            _levyCarry = purse;
            return take;
        }

        public void RestoreLevyCarry(int amount) => _levyCarry = Mathf.Max(0, amount);

        public void GrantXp(int amount, string reason = null)
        {
            if (amount <= 0 || _scrapped) return;
            xp = Mathf.Max(0, xp + amount);
            int gained = 0;
            while (level < OverseerRules.LevelCap && xp >= OverseerRules.XpToReach(level + 1))
            {
                level++;
                gained++;
            }
            if (gained > 0)
            {
                DemoVfx.ClaimRing(transform.position, new Color(0.95f, 0.78f, 0.22f));
                DemoAudio.PlayLevelUp(transform.position);
                _loop?.LogOverseer(Loc.F("{0} reached L{1}.", Loc.S(data?.displayName), level));
                Debug.Log($"[XP] {data?.displayName} level {level} ({reason}) xp={xp}");
                CharacterVoice.Cue(this, VoiceCue.LevelUp, HeroNarrator.Report(this, NarrationKind.LevelUp));
            }
        }

        public void NoteRevivePaid() => reviveCount = Mathf.Max(0, reviveCount + 1);

        public void ApplyRecord(SpecialistRecord record)
        {
            level = Mathf.Clamp(record.Level, 1, OverseerRules.LevelCap);
            xp = Mathf.Max(0, record.Xp);
            credits = Mathf.Max(0, record.Credits);
            reviveCount = Mathf.Max(0, record.ReviveCount);
            equippedSuit = record.Suit;
            equippedAccessory = record.Accessory;
            equippedWeapon = record.Weapon;
            if (!string.IsNullOrEmpty(record.Name))
            {
                var service = Record;
                service.Name = record.Name;
                service.Class = record.Class;
            }
        }

        /// <summary>Continue restore of combat state. No death VFX — the down already happened.</summary>
        public void RestoreCombatState(float health01, float fatigue01, int purse, bool downed, float downedTimer)
        {
            healthNormalized = Mathf.Clamp01(health01);
            fatigue = Mathf.Clamp01(fatigue01);
            credits = Mathf.Max(0, purse);
            // A walk-home after standing up is not saved. Continue must not resume it.
            _invulnLeft = 0f;
            _retreatLeft = 0f;
            _directTravel = false;
            _navStall = 0f;
            _navStallReady = false;
            if (!downed)
            {
                _incapacitated = false;
                _recoverTimer = 0f;
                return;
            }

            _incapacitated = true;
            _recoverTimer = Mathf.Max(0.1f, downedTimer);
            _status = "incapacitated";
            ReleaseClaim();
            _activeFlag = null;
            _lastDecision = BrainDecision.Idle(0f, "incapacitated");
            SetAgentStopped(true);
            IndustrialArtDressing.SetTintOverlay(gameObject, new Color(0.38f, 0.38f, 0.4f));
        }

        /// <summary>Place a restored robot without a new fabrication burst.</summary>
        public void RestoreWorldPose(Vector3 world)
        {
            if (TerrainDataBake.Current != null)
                world.y = TerrainDataBake.GroundHeight(world);
            transform.position = world;
            ColonyVisualUtility.SnapToGround(gameObject, world.y);
            // Sample on the flat nav plane. A saved y under the terrain misses the mesh.
            Vector3 probe = new Vector3(world.x, 0.02f, world.z);
            if (_agent != null && _agent.enabled && _navMesh != null && _navMesh.IsReady &&
                _navMesh.SamplePosition(probe, out Vector3 onMesh, 8f))
                _agent.Warp(onMesh);
            else if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.Warp(probe);
            else
                BindNavMesh(_navMesh);
        }

        /// <summary>Rebind a soft claim after Continue. Silent — no claim SFX.</summary>
        public void RestoreActiveFlag(FlagHandle flag)
        {
            if (flag == null || _flags == null || _incapacitated || _scrapped) return;
            ReleaseClaim();
            _activeFlag = flag;
            _flags.AddClaim(flag);
            _claimedActive = true;
            _idleTarget = flag.WorldPosition;
            _hasIdleTarget = true;
            _lastDecision = BrainDecision.Pursue(flag, 0.45f, "continue_claim");
            _status = flag.Data != null ? $"pursue_{flag.Data.flagType}" : "pursue";
        }

        public SpecialistRecord ToRecord(bool corpse)
        {
            return new SpecialistRecord
            {
                Class = data != null ? data.specialistClass : SpecialistClass.ScoutDrone,
                Level = Level,
                Xp = xp,
                Credits = Mathf.FloorToInt(credits),
                ReviveCount = reviveCount,
                Suit = equippedSuit,
                Accessory = equippedAccessory,
                Weapon = equippedWeapon,
                Corpse = corpse,
                Name = Record.Name
            };
        }

        private float SuitSpeedBonus()
        {
            var suit = ShopCatalog.Get(equippedSuit);
            float bonus = suit != null ? suit.SpeedBonus : 0f;
            var wep = ShopCatalog.Get(equippedWeapon);
            if (wep != null) bonus += wep.SpeedBonus;
            if (_loop != null &&
                _loop.GuildBenefits != null &&
                _loop.GuildBenefits.IsActive(RobotGuildId.Horizon) &&
                data != null &&
                data.specialistClass == SpecialistClass.ScoutDrone)
                bonus += 0.35f;
            return bonus;
        }

        private float SuitWorkBonus()
        {
            var suit = ShopCatalog.Get(equippedSuit);
            return suit != null ? suit.WorkBonus : 0f;
        }

        private float WeaponWorkBonus()
        {
            var w = ShopCatalog.Get(equippedWeapon);
            return w != null ? w.WorkBonus : 0f;
        }

        private float WeaponDamageBonus()
        {
            var w = ShopCatalog.Get(equippedWeapon);
            return w != null ? w.DamageBonus : 0f;
        }

        private float GearRegenPerSecond()
        {
            float r = 0f;
            var suit = ShopCatalog.Get(equippedSuit);
            if (suit != null) r += suit.RegenPerSecond;
            var acc = ShopCatalog.Get(equippedAccessory);
            if (acc != null) r += acc.RegenPerSecond;
            var wep = ShopCatalog.Get(equippedWeapon);
            if (wep != null) r += wep.RegenPerSecond;
            if (_loop != null &&
                _loop.GuildBenefits != null &&
                _loop.GuildBenefits.IsActive(RobotGuildId.Triage))
                r += 0.08f;
            return r;
        }

        public void ReceiveHeal(float amount01)
        {
            if (amount01 <= 0f) return;
            healthNormalized = Mathf.Clamp01(healthNormalized + amount01);
        }

        public void ReviveFull()
        {
            if (_scrapped) return;
            _incapacitated = false;
            _recoverTimer = 0f;
            healthNormalized = 1f;
            fatigue = 0.1f;
            _motives.Reset();
            _statuses.Clear();
            _abilities.Reset();
            _status = "revived";
            _stoodUpAt = Time.time;
            IndustrialArtDressing.ClearTintOverlay(gameObject);
            ApplyTeamStripe();
            SetAgentStopped(false);
            BeginRecoverySafety();
        }

        public void FieldRevive()
        {
            if (_scrapped) return;
            _incapacitated = false;
            _recoverTimer = 0f;
            healthNormalized = OverseerRules.ReviveHp;
            fatigue = OverseerRules.ReviveFatigue;
            _motives.Reset();
            _status = "field_revive";
            _stoodUpAt = Time.time;
            IndustrialArtDressing.ClearTintOverlay(gameObject);
            ApplyTeamStripe();
            SetAgentStopped(false);
            BeginRecoverySafety();
        }

        public void ShowRefusal(string chip)
        {
            if (string.IsNullOrEmpty(chip)) return;
            if (Time.time < _refusalGate) return;
            _refusalChip = chip;
            _refusalUntil = Time.time + OverseerRules.RefusalChipSeconds;
            _refusalGate = Time.time + OverseerRules.RefusalRetrigger;
        }

        public int CollectTithe()
        {
            if (_scrapped || _incapacitated) return 0;
            int tithe = SimpleEconomy.TitheFromPurse(credits);
            if (tithe <= 0) return 0;
            credits -= tithe;
            return tithe;
        }

        public void AccelerateRecover(float dt)
        {
            if (!_incapacitated || dt <= 0f) return;
            _recoverTimer -= dt;
        }

        /// <summary>
        /// Scout drones wear the colony's team stripe. Standing back up clears the downed tint,
        /// which also clears the stripe's property block, so this runs again after that clear.
        /// </summary>
        private void ApplyTeamStripe()
        {
            if (data == null) return;
            CivTeamStripe.ApplyToUnit(gameObject, data.specialistClass, _loop != null ? _loop.Civ : null);
        }

        public void Initialize(
            SpecialistData specialistData,
            FlagManager flagManager,
            SpecialistBrain brain,
            SimpleEconomy economy = null,
            Color? tint = null,
            BuildingPlacer placer = null,
            CampusNavMesh navMesh = null,
            PlanetaryWorldGen world = null)
        {
            data = specialistData;
            _flags = flagManager;
            _brain = brain;
            _economy = economy;
            _placer = placer;
            _navMesh = navMesh;
            _world = world;
            _loop = FindAnyObjectByType<GameLoop>();
            fatigue = 0.1f;
            _motives.Reset();
            _statuses.Clear();
            _abilities.Reset();
            healthNormalized = 1f;
            greedHunger = 0.55f;
            credits = 20f;
            equippedSuit = ShopItemId.None;
            equippedAccessory = ShopItemId.None;
            equippedWeapon = ShopItemId.None;
            level = OverseerRules.LevelStart;
            xp = 0;
            reviveCount = 0;
            _geneTimer = 0f;
            _geneCourage = _geneSpeed = _geneWork = 0f;
            _incapacitated = false;
            _recoverTimer = 0f;
            _thinkTimer = SimRange(0f, thinkIntervalMax);
            _lastDecision = BrainDecision.Idle(0f, "spawn");
            _status = "idle";
            FlavorLine = SpecialistFlavor.CardLine(data.specialistClass, SpecialistAction.Idle, "spawn", null);
            gameObject.name = $"Specialist_{data.displayName}";

            _baseScale = transform.localScale;
            if (tint.HasValue) bodyTint = tint.Value;
            IndustrialArtDressing.ClearTintOverlay(gameObject);
            ApplyTeamStripe();
            EnsureNavAgent();

            // Attach before rings, labels, and orbs exist so only the body mesh gets adopted.
            // The team stripe is already a child, so it rides with the body.
            _motion = UnitMotion.Attach(gameObject, UnitMotion.KindFor(data.specialistClass), 1f);
            TerrainFollow.Attach(gameObject);

            _statusDisplay = GetComponent<SpecialistStatusDisplay>();
            if (_statusDisplay == null)
                _statusDisplay = gameObject.AddComponent<SpecialistStatusDisplay>();
            _statusDisplay.Bind(this);

            EnsureSelectProxy();
            EnsureSelectRing();
            SetSelected(false);
        }

        /// <summary>
        /// Dedicated pick volume — FBX imports strip colliders, and child meshes are unreliable to click.
        /// </summary>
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
            proxy.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            proxy.layer = gameObject.layer;

            var cap = proxy.AddComponent<CapsuleCollider>();
            cap.center = Vector3.zero;
            cap.height = 2.4f;
            cap.radius = 0.85f;
            cap.isTrigger = false;
            cap.direction = 1; // Y-axis
        }

        private void EnsureSelectRing()
        {
            if (_selectRing != null) return;
            _selectRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _selectRing.name = "SelectRing";
            _selectRing.transform.SetParent(transform, false);
            _selectRing.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            _selectRing.transform.localScale = new Vector3(1.35f, 0.02f, 1.35f);
            Object.Destroy(_selectRing.GetComponent<Collider>());
            var rend = _selectRing.GetComponent<Renderer>();
            if (rend != null)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")
                                       ?? Shader.Find("Universal Render Pipeline/Unlit")
                                       ?? Shader.Find("Sprites/Default"));
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", new Color(0.96f, 0.42f, 0.08f, 0.85f));
                else if (mat.HasProperty("_Color"))
                    mat.color = new Color(0.96f, 0.42f, 0.08f, 0.85f);
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _selectRing.SetActive(false);
        }

        /// <summary>Called after CampusNavMesh.Build so agents warp onto the mesh.</summary>
        public void BindNavMesh(CampusNavMesh navMesh)
        {
            _navMesh = navMesh;
            EnsureNavAgent();
            if (_agent != null && _navMesh != null && _navMesh.IsReady &&
                _navMesh.SamplePosition(transform.position, out Vector3 onMesh))
            {
                _agent.Warp(onMesh);
            }
        }

        private void EnsureNavAgent()
        {
            if (!useNavMesh) return;
            _agent = GetComponent<NavMeshAgent>();
            if (_agent == null) _agent = gameObject.AddComponent<NavMeshAgent>();
            _agent.speed = data != null ? CivRules.HeroMoveSpeed(_loop != null ? _loop.Civ : null, data.moveSpeed) : 3.5f;
            _agent.angularSpeed = 720f;
            _agent.acceleration = 18f;
            _agent.stoppingDistance = arriveDistance * 0.85f;
            _agent.radius = 0.4f;
            _agent.height = 2.2f;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            _agent.updateRotation = false;
        }

        private void Update()
        {
            if (data == null || _brain == null || _flags == null)
                return;

            if (debugForceFatigue)
                fatigue = debugFatigueValue;

            float dt = Time.deltaTime;
            // In play the game loop runs the robot on the fixed step (SimTick); only the work
            // pulse, which is dressing, runs per frame. A robot with no loop driving it (tests)
            // runs everything here, as it always did.
            if (_loop == null || !_loop.Steps(this))
            {
                TickDecide(dt);
                TickAct(dt);
            }
            TickWorkPulse(dt);
        }

        // Where this robot is on the fixed step, and where it is drawn between steps.
        private SimPose _pose;

        /// <summary>
        /// One fixed simulation step of this robot: it decides, then acts on the decision
        /// (travel, work, combat, shopping). Runs from the game loop so a robot does the same
        /// work at any frame rate. Travel along a NavMesh path is still carried by Unity's
        /// agent frame by frame; steps the robot takes itself happen here and are drawn
        /// smoothly by <see cref="SimPresent"/>.
        /// </summary>
        public void SimTick(float dt)
        {
            if (data == null || _brain == null || _flags == null)
                return;

            Vector3 before = transform.position;
            TickDecide(dt);
            TickAct(dt);
            _pose.Stepped(transform, before);
        }

        /// <summary>Before a frame's commands and steps: stand on the simulated position.</summary>
        public void SimBegin() => _pose.Begin(transform);

        /// <summary>After a frame's steps: draw this robot part-way through its last step.</summary>
        public void SimPresent(float alpha) => _pose.Present(transform, alpha);

        private void TickAct(float dt)
        {
            if (_incapacitated)
            {
                SetAgentStopped(true);
                return;
            }

            TickBehaviour(dt);
            if (_agent != null && _agent.enabled)
                _agent.speed = EffectiveMoveSpeed;
        }

        /// <summary>
        /// The decision half of a robot's tick: recovery, needs, statuses, motives and thinking,
        /// with the rolls they make.
        /// </summary>
        private void TickDecide(float dt)
        {
            if (_fordDetached && !TravelWet(transform.position)) ReattachAfterFord();
            TickYield(dt);
            TickRecovery(dt);
            if (_incapacitated)
            {
                TickIncapacitated(dt);
                return;
            }

            TickNeeds(dt);
            TickStatuses(dt);
            if (bodyDanger >= (_loop?.Abilities?.threatLine ?? 2f))
                TrySelfAbility(AbilityTrigger.Engage); // summons and battle buffs when trouble is near
            TickPayDuty();
            _motives.Tick(dt, _brain.Tuning, data.specialistClass, healthNormalized, bodyDanger,
                _loop != null ? _loop.SafetyFieldAt(transform.position) : 0f);
            TickRadiation(dt);
            TickGround(dt);
            TickGene(dt);
            TickMedic(dt);
            TickThink(dt);
        }

        private void TickGene(float dt)
        {
            _shopCooldown = Mathf.Max(0f, _shopCooldown - dt);
            if (_geneTimer <= 0f)
            {
                _geneCourage = 0f;
                _geneSpeed = 0f;
                _geneWork = 0f;
                return;
            }

            _geneTimer = Mathf.Max(0f, _geneTimer - dt);
            if (_geneTimer <= 0f)
            {
                _geneCourage = 0f;
                _geneSpeed = 0f;
                _geneWork = 0f;
                Debug.Log($"[Shop] {data.displayName} gene therapy wore off.");
            }
        }

        private void EnterIncapacitated()
        {
            if (_scrapped) return;
            bool secondDown = _stoodUpAt > 0f && Time.time - _stoodUpAt < OverseerRules.ScrapWindow;
            if (secondDown && SimRange(0f, 1f) < OverseerRules.ScrapChance)
            {
                ScrapSelf();
                return;
            }

            DropLevy("downed");
            DropDuty("downed", MajestyEconomy.Tuning.taxDropOnDown);
            _statuses.Clear();
            _incapacitated = true;
            float recover = recoverySeconds > 0.01f ? recoverySeconds : OverseerRules.RecoverSeconds;
            _recoverTimer = recover;
            ReleaseClaim();
            _activeFlag = null;
            _lastDecision = BrainDecision.Idle(0f, "incapacitated");
            _status = "incapacitated";
            SetAgentStopped(true);
            IndustrialArtDressing.SetTintOverlay(gameObject, new Color(0.38f, 0.38f, 0.4f));
            DemoVfx.DeathBurst(transform.position, bodyTint);
            DemoAudio.PlayRobotDown(transform.position);
            CharacterVoice.Cue(this, VoiceCue.Down);
            _loop?.NoteMechDeath(transform.position);
            Debug.Log($"[Specialist] {data.displayName} incapacitated — recovering in {recover:F0}s");
        }

        private void ScrapSelf()
        {
            if (_scrapped) return;
            _scrapped = true;
            _incapacitated = true;
            ReleaseClaim();
            _activeFlag = null;
            SetWorkplace(null);
            DropLevy("scrapped");
            DropDuty("scrapped", 1f);
            int salvage = Mathf.FloorToInt(credits * OverseerRules.SalvageCreditFrac);
            credits = 0f;
            if (_levyCarry > 0)
            {
                var hab = _loop?.Village?.NearestResidential(transform.position, 80f);
                if (hab != null)
                    hab.AccrueLevy(_levyCarry);
                _levyCarry = 0;
            }
            if (salvage > 0)
                _loop?.Resources?.Add(ResourceId.Metals, salvage);
            string label = ColonyStructure.ClassLabel(data != null ? data.specialistClass : SpecialistClass.ScoutDrone);
            _loop?.OnRobotScrapped(this, salvage);
            DemoVfx.DeathBurst(transform.position, bodyTint);
            DemoAudio.PlayRobotDown(transform.position);
            Debug.Log($"[Specialist] {data?.displayName} scrapped — salvage {salvage} EU to the till");
            Destroy(gameObject);
        }

        private void TickIncapacitated(float dt)
        {
            _recoverTimer -= dt;
            _status = $"down {_recoverTimer:F1}s";
            healthNormalized = Mathf.Clamp01(healthNormalized + dt * 0.04f);
            if (_recoverTimer <= 0f && healthNormalized > 0.25f)
            {
                _incapacitated = false;
                healthNormalized = OverseerRules.RecoverHp;
                fatigue = Mathf.Max(fatigue, OverseerRules.RecoverFatigue);
                _stoodUpAt = Time.time;
                _scrapRiskLogged = false;
                _status = "recovered";
                IndustrialArtDressing.ClearTintOverlay(gameObject);
                ApplyTeamStripe();
                SetAgentStopped(false);
                BeginRecoverySafety();
                if (!_scrapRiskLogged)
                {
                    _scrapRiskLogged = true;
                    _loop?.LogOverseer(Loc.F("SCRAP RISK — {0} just stood up. Another down in 90 s can scrap them.", data.displayName));
                }
                Debug.Log($"[Specialist] {data.displayName} recovered");
            }
        }

        private void TickNeeds(float dt)
        {
            switch (_lastDecision.Action)
            {
                case SpecialistAction.PursueFlag:
                case SpecialistAction.Hunt:
                case SpecialistAction.Repair:
                    fatigue = Mathf.Clamp01(fatigue + dt * 0.035f);
                    greedHunger = Mathf.Clamp01(greedHunger + dt * 0.01f);
                    break;
                case SpecialistAction.Flee:
                    fatigue = Mathf.Clamp01(fatigue + dt * 0.02f);
                    break;
                case SpecialistAction.Rest:
                    bool atInn = KingdomLife.AtRest(transform.position, OutpostClaimed);
                    float innBoost = atInn && _innPaid ? 1.45f : 0.55f;
                    fatigue = Mathf.Clamp01(fatigue - dt * 0.12f * innBoost);
                    healthNormalized = Mathf.Clamp01(healthNormalized + dt * restHealPerSecond * innBoost);
                    break;
                case SpecialistAction.Wander:
                    greedHunger = Mathf.Clamp01(greedHunger + dt * 0.018f);
                    fatigue = Mathf.Clamp01(fatigue - dt * 0.01f);
                    break;
                default:
                    greedHunger = Mathf.Clamp01(greedHunger + dt * 0.012f);
                    fatigue = Mathf.Clamp01(fatigue - dt * 0.015f);
                    break;
            }

            float regen = GearRegenPerSecond();
            if (regen > 0f && !_incapacitated)
                healthNormalized = Mathf.Clamp01(healthNormalized + dt * regen);
        }

        private void TickThink(float dt)
        {
            if (_retreatLeft > 0f)
            {
                // The inn building carves the mesh, so the door is about 9 m from the beacon.
                // Wake-up health is 28%. Hand that flee off to rest before the next think
                // can claim a flag, and latch rest until the leave line.
                if (KingdomLife.AtRefuge(transform.position, OutpostClaimed))
                {
                    _retreatLeft = 0f;
                    var rest = _motives.Commit(
                        BrainDecision.Rest(0.9f, "recovering_at_inn", RestPosition),
                        _brain.Tuning, healthNormalized, Time.time, true);
                    ApplyDecision(rest);
                }
                else
                {
                    ApplyDecision(BrainDecision.Flee(RestPosition, 0.95f, "flee_to_inn"));
                }
                _thinkTimer = SimRange(thinkIntervalMin, thinkIntervalMax);
                return;
            }

            _thinkTimer -= dt;
            if (_thinkTimer > 0f) return;
            _thinkTimer = SimRange(thinkIntervalMin, thinkIntervalMax);

            // Optional local Laya model picks among the options the utility gates allow.
            BrainDecision decision;
            if (LayaBridge.Instance != null)
            {
                _laya ??= new LayaHeroDriver();
                decision = _laya.Decide(_brain, BuildContext(), _flags.Flags, bodyDanger);
            }
            else
            {
                decision = _brain.Evaluate(BuildContext(), _flags.Flags, bodyDanger);
            }
            Party?.PromoteIfNeeded();
            if (Party != null && !Party.IsLeader(this) &&
                decision.Action != SpecialistAction.Flee)
            {
                var lead = Party.Leader;
                if (lead != null && lead.IsAlive)
                    decision = FollowLeader(lead);
            }
            // The inn door is outside the 3.2 m disc. Commit treats that door as the inn:
            // Flee at wake-up HP hands off to Rest, Rest holds until restLeaveHealth, and a
            // Defend flag cannot be reclaimed until the post-rest cooldown. The old 0.82 disc
            // release and 0.85 refuge pull fought across the 1.75 s dwell and flipped every ~2 s.
            bool atDoor = KingdomLife.AtRefuge(transform.position, OutpostClaimed);
            decision = _motives.Commit(decision, _brain.Tuning, healthNormalized, Time.time, atDoor);

            // A stuck Clear Threat was let go. Do not pick the same flag straight back up,
            // or the release log fires again and the warrant never frees.
            if (IsYieldingThreat(decision.TargetFlag))
                decision = BrainDecision.Wander(transform.position, 0.15f, "clear_threat_yield");

            _motives.NoteDecision(_brain.Tuning, decision.Action, decision.TargetFlag?.RuntimeId, Time.time);
            ApplyDecision(decision);
            SyncWorkplace(decision);
        }

        private void SyncWorkplace(BrainDecision decision)
        {
            var duty = FindDutyBuilding();
            bool fieldJob = decision.Action == SpecialistAction.PursueFlag ||
                            decision.Action == SpecialistAction.Flee ||
                            decision.Action == SpecialistAction.Hunt ||
                            decision.Action == SpecialistAction.Repair;
            if (fieldJob)
            {
                if (decision.Action == SpecialistAction.PursueFlag &&
                    decision.TargetFlag != null && duty != null &&
                    FlatDistance(decision.TargetFlag.WorldPosition, duty.WorldPosition) < 12f)
                {
                    SetWorkplace(duty);
                    return;
                }
                SetWorkplace(null);
                return;
            }

            if (duty != null && FlatDistance(transform.position, duty.WorldPosition) < 5f)
                SetWorkplace(duty);
            else if (Workplace != null &&
                     FlatDistance(transform.position, Workplace.WorldPosition) > 14f)
                SetWorkplace(null);
        }

        private ColonyStructure FindDutyBuilding()
        {
            if (_loop?.Village == null || data == null) return null;
            if (Workplace != null && Workplace.IsAlive &&
                (!Workplace.HasPreferredClass || Workplace.PreferredClass == data.specialistClass))
                return Workplace;
            return _loop.Village.NearestDutyFor(data.specialistClass, transform.position, 42f);
        }

        public SpecialistContext PeekContext() => BuildContext();

        private BrainDecision FollowLeader(SpecialistAgent lead)
        {
            Vector3 inn = RestPosition;
            switch (lead.CurrentAction)
            {
                case SpecialistAction.Rest:
                    return BrainDecision.Rest(0.55f, "party_rest", inn);
                case SpecialistAction.Flee:
                    return BrainDecision.Flee(inn, 0.9f, "party_flee");
                case SpecialistAction.Hunt:
                    return BrainDecision.Wander(lead.transform.position, 0.45f, "party_hunt");
                case SpecialistAction.PursueFlag:
                    if (lead.ActiveFlag != null)
                        return BrainDecision.Wander(lead.ActiveFlag.WorldPosition, 0.45f, "party_follow_flag");
                    break;
            }
            return BrainDecision.Wander(lead.transform.position, 0.4f, "party_follow");
        }

        private SpecialistContext BuildContext()
        {
            Vector3 hunt = Vector3.zero;
            float huntDist = 99f;
            bool hasHunt = TryNearestStalker(out hunt, out huntDist);

            Vector3? site = NearestConstruction();
            Vector3? node = null;
            if (_world != null)
            {
                var n = _world.FindNearestNodeAny(transform.position, 40f);
                if (n != null && !n.IsDepleted)
                    node = n.WorldPosition;
            }

            int salt = GetEntityId().GetHashCode();
            var duty = FindDutyBuilding();
            Vector3 vocation;
            Vector3 workshopPos = Vector3.zero;
            bool hasWorkshop = false;
            if (duty != null)
            {
                vocation = duty.WorldPosition;
                workshopPos = duty.WorldPosition;
                hasWorkshop = duty.IsWorkshop || duty.IsGuild;
            }
            else
            {
                vocation = KingdomLife.VocationAnchor(
                    data.specialistClass, transform.position, site, node, salt);
            }

            if (data.specialistClass == SpecialistClass.ScoutDrone && _world != null)
            {
                var lair = NearestUnscoutedLair();
                if (lair != null)
                    vocation = lair.WorldPosition;
            }

            Vector3 patient = Vector3.zero;
            bool hasPatient = data.specialistClass == SpecialistClass.Medic &&
                              TryNearestWounded(out patient, out _);

            ColonyStructure damaged = null;
            if (_loop != null && _loop.Village != null &&
                data.specialistClass == SpecialistClass.EngineerBot)
            {
                damaged = _loop.Village.NearestDamaged(transform.position, 42f);
            }

            bool hasRepair = damaged != null;
            Vector3 repairPos = hasRepair ? damaged.WorldPosition : Vector3.zero;
            float repairDist = hasRepair ? FlatDistance(transform.position, repairPos) : 99f;
            float repairNeed = hasRepair ? (1f - damaged.Health01) : 0f;

            bool carryingLevy = _levyCarry > 0;
            bool hasLevy = false;
            Vector3 levyPos = vocation;
            if (data.specialistClass == SpecialistClass.CourierBot && _loop?.Village != null)
            {
                if (carryingLevy)
                {
                    var commons = _loop.Village.NearestByCategory(
                        transform.position, 80f, BuildingCategory.Commons);
                    if (commons != null)
                    {
                        hasLevy = true;
                        levyPos = commons.WorldPosition;
                    }
                }
                else
                {
                    var hab = _loop.Village.RichestLevyHab(transform.position);
                    if (hab != null)
                    {
                        hasLevy = true;
                        levyPos = hab.WorldPosition;
                    }
                }
            }

            var dutyTill = _duty.WantsToPay(MajestyEconomy.Tuning, Time.time) ? GuildTill() : null;
            if (dutyTill != null && !dutyTill.IsAlive) dutyTill = null;

            float hunger = Mathf.Clamp01(greedHunger + Rules.GreedHungerBias);
            if (_loop != null && _loop.Resources != null &&
                _loop.Resources.Get(ResourceId.Metals) < OverseerRules.ThinMetals)
                hunger = Mathf.Clamp01(hunger + OverseerRules.ThinMetalsHunger);

            return new SpecialistContext
            {
                Data = data,
                Position = transform.position,
                Fatigue = fatigue,
                GreedHunger = hunger,
                CurrentFlag = _activeFlag,
                HealthNormalized = healthNormalized,
                SafetyPosition = KingdomLife.RestNear(transform.position, OutpostClaimed),
                AtInn = KingdomLife.AtRest(transform.position, OutpostClaimed),
                VocationPosition = vocation,
                HuntPosition = hunt,
                HuntDistance = huntDist,
                HasHunt = hasHunt,
                CurrentAction = _lastDecision.Action,
                WorkshopPosition = workshopPos,
                HasWorkshop = hasWorkshop,
                FlagWorkshopBonus = hasWorkshop
                    ? 0.22f + (_loop != null && _loop.Settlement != null && _loop.Settlement.HasGuild ? 0.16f : 0f)
                      + Rules.WorkshopBonusExtra
                    : 0f,
                HasPatient = hasPatient,
                PatientPosition = patient,
                HasRepair = hasRepair,
                RepairPosition = repairPos,
                RepairDistance = repairDist,
                RepairNeed = repairNeed,
                CourageEffective = EffectiveCourage,
                Motives = _motives,
                HasDutyWalk = dutyTill != null,
                DutyPosition = dutyTill != null ? dutyTill.WorldPosition : Vector3.zero,
                Level = Level,
                HasLevyWalk = hasLevy,
                LevyPosition = levyPos,
                LevyCarrying = carryingLevy
            };
        }

        /// <summary>
        /// One claim line per flag per window. A warrant that flickers would otherwise
        /// reprint "Hunting the den" and a flag_claimed event on every think.
        /// </summary>
        private void AnnounceFlagClaim(FlagHandle flag)
        {
            if (flag?.Data == null || data == null) return;
            if (ReferenceEquals(_claimAnnounced, flag) && Time.time - _claimAnnouncedAt < ClaimAnnounceWindow)
                return;
            _claimAnnounced = flag;
            _claimAnnouncedAt = Time.time;
            _loop?.LogOverseer(SpecialistFlavor.ClaimLine(data.displayName, data.specialistClass, flag.Data.flagType));
            _loop?.NotifyFlagClaimed(flag);
        }

        private void ApplyDecision(BrainDecision decision)
        {
            bool changed = decision.Action != _lastDecision.Action ||
                           decision.Reason != _lastDecision.Reason ||
                           !ReferenceEquals(decision.TargetFlag, _lastDecision.TargetFlag);

            if (changed && decision.Reason == "pay_duty")
                _duty.ResetWalk();
            _lastDecision = decision;

            if (decision.Action == SpecialistAction.PursueFlag && decision.TargetFlag != null)
            {
                if (!ReferenceEquals(_activeFlag, decision.TargetFlag))
                {
                    ReleaseClaim();
                    _activeFlag = decision.TargetFlag;
                    _flags.AddClaim(_activeFlag);
                    _claimedActive = true;
                    _buildLaborHit = false;
                    _stuckWatch.Reset();
                    _approach.Reset();
                    _approachFlag = _activeFlag;
                    _forceRepath = false;
                    _directTravel = false;
                    _navStall = 0f;
                    _navStallReady = false;
                    _route = null;
                    _approachAttempt = 0;
                    _bestGoalDist = float.MaxValue;
                    _noCloser = 0f;
                    _watchReady = false;
                    _combatCredit = 0f;
                    DemoAudio.PlayClaim(transform.position);
                    DemoVfx.ClaimRing(_activeFlag.WorldPosition, new Color(1f, 0.85f, 0.2f));
                    AnnounceFlagClaim(decision.TargetFlag);
                }
                bool clearThreat = IsClearThreat(_activeFlag);
                Vector3 dest = clearThreat ? ClearThreatDestination(_activeFlag) : _activeFlag.WorldPosition;
                _idleTarget = dest;
                _hasIdleTarget = true;
                _status = $"pursue_{decision.TargetFlag.Data.flagType}";
                FlavorLine = SpecialistFlavor.CardLine(
                    data.specialistClass, SpecialistAction.PursueFlag, decision.Reason,
                    decision.TargetFlag.Data != null ? decision.TargetFlag.Data.flagType : (FlagType?)null);
                SetDestination(dest, _forceRepath, clearThreat ? OverseerRules.DenFootprintMeters : 0f);
                _forceRepath = false;
            }
            else
            {
                ReleaseClaim();
                _activeFlag = null;
                _idleTarget = decision.TargetPosition;
                _hasIdleTarget = _idleTarget.sqrMagnitude > 0.01f;
                _status = decision.Reason ?? decision.Action.ToString().ToLowerInvariant();
                FlavorLine = SpecialistFlavor.CardLine(
                    data != null ? data.specialistClass : SpecialistClass.ScoutDrone,
                    decision.Action, decision.Reason, null);
                if (decision.Action == SpecialistAction.Repair && _loop?.Village != null)
                    _repairTarget = _loop.Village.NearestDamaged(transform.position, 48f);
                else if (decision.Action != SpecialistAction.Repair)
                    _repairTarget = null;
                if (decision.Action != SpecialistAction.Rest || !KingdomLife.AtRest(transform.position, OutpostClaimed))
                    SetAgentStopped(false);
                if (_hasIdleTarget)
                    SetDestination(_idleTarget);
            }

            if (changed)
            {
                NarrationStamp++;
                NarrationKind kind = HeroNarrator.KindFor(decision);
                CharacterVoice.Cue(this, VoiceBank.CueFor(kind), HeroNarrator.Report(this, kind));
            }

            if (changed && logDecisions)
            {
                Debug.Log(
                    $"[Specialist] {data.displayName} → {decision.Action} " +
                    $"score={decision.Score:F2} reason={decision.Reason}{(LastDecisionFromLaya ? " [laya]" : "")} " +
                    $"fatigue={fatigue:F2} hp={healthNormalized:F2}");
            }
        }

        private void TickBehaviour(float dt)
        {
            if (!_incapacitated && !_scrapped)
                TryLevyExchange();

            // Couriers keep the till fed while working flags: carried levy goes in first, and an
            // empty courier checks the stops at least every CourierLevyCadence seconds.
            if (data != null && data.specialistClass == SpecialistClass.CourierBot)
            {
                _sinceLevyHandIn += dt;
                if (LevyRun.CourierLevyDue(_lastDecision.Action, _levyCarry, _sinceLevyHandIn) &&
                    !_incapacitated && !_scrapped && TickLevy(dt, true))
                    return;
            }

            switch (_lastDecision.Action)
            {
                case SpecialistAction.PursueFlag:
                    TickPursue(dt);
                    break;
                case SpecialistAction.Rest:
                    TickRest(dt);
                    break;
                case SpecialistAction.Flee:
                    TickFlee(dt);
                    break;
                case SpecialistAction.Hunt:
                    TickHunt(dt);
                    break;
                case SpecialistAction.Repair:
                    TickRepair(dt);
                    break;
                case SpecialistAction.Wander:
                    TickWanderTown(dt);
                    break;
                default:
                    TickIdle(dt);
                    break;
            }
        }

        private void TickPursue(float dt)
        {
            if (_activeFlag == null)
            {
                _status = "pursue_lost_flag";
                return;
            }

            if (!_flags.TryGet(_activeFlag.RuntimeId, out _))
            {
                ReleaseClaim();
                _activeFlag = null;
                _status = "flag_gone";
                return;
            }

            // The pole is the den centre. Pathing there fails inside the mound and the
            // on-mesh fallback then does nothing, so a committed hero stands in the colony.
            if (IsClearThreat(_activeFlag))
            {
                TickClearThreat(dt);
                return;
            }

            Vector3 target = _activeFlag.WorldPosition;
            float dist = FlatDistance(transform.position, target);

            if (dist > arriveDistance && !BlockedAtFlag(dist, dt))
            {
                SetDestination(target);
                MoveFallback(target, EffectiveMoveSpeed * dt);
                _status = $"moving_to_{_activeFlag.Data.flagType}";
                return;
            }

            WorkArrivedFlag(dt);
        }

        private readonly FlagApproachWatch _approach = new FlagApproachWatch();
        private FlagHandle _approachFlag;

        /// <summary>
        /// A pole inside a building (a pest on the Commons, a flag dropped on a roof) is as close as
        /// a hero can get from the wall: the footprint's NavMesh is carved. Work it from there
        /// instead of walking into the wall for good. Clear Threat has its own approach and watch.
        /// </summary>
        private bool BlockedAtFlag(float dist, float dt)
        {
            if (!ReferenceEquals(_approachFlag, _activeFlag))
            {
                _approachFlag = _activeFlag;
                _approach.Reset();
            }
            return _approach.Note(dist, dt);
        }

        private void TickClearThreat(float dt)
        {
            if (_activeFlag == null) return;
            bool chipped = TryChipDen(dt);
            if (_activeFlag == null) return;

            Vector3 den = ClearThreatDenCenter();
            float toDen = FlatDistance(transform.position, den);
            Vector3 before = _watchReady ? _watchSample : transform.position;

            if (toDen > OverseerRules.ClearThreatAttackRange)
            {
                bool engaged = TryEngageThreatInReach(dt);
                if (!engaged)
                {
                    AdvanceToward(den, dt, _forceRepath);
                    _forceRepath = false;
                }

                bool moved = _watchReady && FlatDistance(transform.position, before) > 0.2f;
                _watchSample = transform.position;
                _watchReady = true;
                bool inCombat = engaged || chipped || _combatCredit > 0f;
                _stuckWatch.Note(
                    toDen, dt, moved, inCombat,
                    out bool repath, out bool release);
                if (_combatCredit > 0f)
                    _combatCredit = Mathf.Max(0f, _combatCredit - dt);
                if (repath)
                {
                    _forceRepath = true;
                    if (!engaged)
                        AdvanceToward(den, dt, true);
                }
                if (release)
                {
                    ReleaseClearThreatStuck();
                    return;
                }

                _status = engaged ? "engaging" : "moving_to_ClearThreat";
                return;
            }

            _stuckWatch.ClearTimer();
            _watchReady = false;
            TryEngageThreatInReach(dt);
            WorkArrivedFlag(dt);
        }

        /// <summary>Chip the mound while standing in its attack radius. The swarm is not the objective.</summary>
        private bool TryChipDen(float dt)
        {
            if (_world == null || _activeFlag == null || dt <= 0f) return false;
            var lair = _world.FindNearestLair(_activeFlag.WorldPosition, OverseerRules.ClearThreatAttackRange);
            if (lair == null || lair.IsCleared)
            {
                if (lair != null && lair.IsCleared)
                {
                    ReleaseClaim();
                    _activeFlag = null;
                    _status = "den_cleared";
                }
                return false;
            }

            if (FlatDistance(transform.position, lair.WorldPosition) > OverseerRules.ClearThreatAttackRange)
                return false;

            NoteClearThreatCombat();
            bool fell = lair.ApplyStructureDamage(OverseerRules.DenStructureDps * dt, this);
            if (fell || (_flags != null && !_flags.TryGet(_activeFlag.RuntimeId, out _)))
            {
                ReleaseClaim();
                _activeFlag = null;
                _status = "den_cleared";
            }
            return true;
        }

        private void NoteClearThreatCombat() => _combatCredit = Mathf.Max(_combatCredit, 1.5f);

        /// <summary>A fight on the way to a den is progress, including a companion's hits.</summary>
        public void NotifyCombatProgress() => NoteClearThreatCombat();

        private void StrikeFauna(DustStalkerAgent stalker, float amount)
        {
            if (stalker == null || amount <= 0f) return;
            NoteClearThreatCombat();
            stalker.ApplyCombatDamage(amount, this);
        }

        private void TickRecovery(float dt)
        {
            if (dt <= 0f) return;
            if (_invulnLeft > 0f)
                _invulnLeft = Mathf.Max(0f, _invulnLeft - dt);
            if (_retreatLeft <= 0f) return;
            _retreatLeft = Mathf.Max(0f, _retreatLeft - dt);
        }

        /// <summary>Just stood up. Brief immunity, then a walk home before the next fight.</summary>
        private void BeginRecoverySafety()
        {
            _invulnLeft = OverseerRules.RecoverInvulnSeconds;
            _retreatLeft = OverseerRules.RecoverRetreatSeconds;
            _directTravel = false;
            _navStall = 0f;
            _navStallReady = false;
            SeatOnTerrain();
            _combatCredit = 0f;
            _watchReady = false;
            ReleaseClaim();
            _activeFlag = null;
        }

        private void WorkArrivedFlag(float dt)
        {
            SetAgentStopped(true);
            _status = $"working_{_activeFlag.Data.flagType}";
            _workPulse = 1f;
            float share = _loop != null ? _loop.FlagStackShare(_activeFlag, this) : 1f;
            float work = EffectiveWorkRate * share * dt;
            if (data != null && _activeFlag.Data.flagType == FlagType.EstablishOutpost)
                work *= CivRules.OutpostFlagWork(_loop != null ? _loop.Civ : null, data.specialistClass);
            bool done = _flags.ApplyWork(_activeFlag, work);

            if (_activeFlag.Data.flagType == FlagType.Build && _placer != null)
                ContributeBuildLabor(work);

            if (done)
            {
                int bounty = FlagBountySync.Amount(_activeFlag);
                var completedType = _activeFlag.Data.flagType;
                EarnCredits(bounty, $"flag_{completedType}");
                GrantXp(OverseerRules.XpForFlag(completedType), completedType.ToString());
                _economy?.ReleaseBountyEscrow(_activeFlag.EscrowMetals);
                if (completedType == FlagType.Extract)
                {
                    ResourceNode node = _world != null
                        ? _world.FindNearestNode(transform.position, 10f)
                        : null;
                    if (_loop != null)
                    {
                        _loop.ApplyExtractYield(transform.position, node, this);
                        EarnCredits(SimpleEconomy.PersonalExtractMetals(node), "extract");
                    }
                    else
                    {
                        int campus = ColonyLayout.NearestCampusIndex(transform.position);
                        _economy?.GrantExtractYield(campus, node);
                    }
                }
                else if (completedType == FlagType.ClearThreat && _world != null)
                {
                    var lair = _world.FindNearestLair(transform.position, 12f);
                    if (lair != null && !lair.IsCleared)
                    {
                        GrantXp(OverseerRules.XpDen, "den");
                        lair.ClearFromFlagWork(this);
                    }
                }
                else if (completedType == FlagType.Explore)
                {
                    _loop?.NotifySpecialFlag(completedType, transform.position, this);
                }
                else if (completedType == FlagType.DefendArea)
                {
                    _loop?.NotifySpecialFlag(completedType, transform.position, this);
                }
                else if (completedType == FlagType.Build)
                {
                    if (!_buildLaborHit)
                        _loop?.LogOverseer(Loc.S("No site in 28 m — paid for showing up."));
                }
                else if (completedType == FlagType.ResearchSite ||
                         completedType == FlagType.EstablishOutpost ||
                         completedType == FlagType.Terraform)
                {
                    _loop?.NotifySpecialFlag(completedType, transform.position, this);
                }
                greedHunger = Mathf.Clamp01(greedHunger - 0.25f);
                if (completedType == FlagType.Extract)
                {
                    DemoAudio.PlayExtract(transform.position);
                    DemoVfx.ExtractPing(transform.position);
                }
                else
                {
                    DemoAudio.PlayCredits(transform.position);
                    DemoVfx.ClaimRing(transform.position, new Color(0.3f, 1f, 0.5f));
                }
                Debug.Log($"[Specialist] {data.displayName} completed {SpecialistFlavor.FlagShort(completedType)} bounty={bounty:N0} EU");
                ReleaseClaim();
                _activeFlag = null;
                _status = "completed_flag";
                _workPulse = 1.5f;
            }
        }

        private void TickRepair(float dt)
        {
            if (_loop?.Village == null)
            {
                _status = "repair_no_village";
                return;
            }

            if (_repairTarget == null || !_repairTarget.NeedsRepair)
                _repairTarget = _loop.Village.NearestDamaged(transform.position, 48f);

            if (_repairTarget == null)
            {
                _status = "repair_done";
                return;
            }

            Vector3 target = _repairTarget.WorldPosition;
            if (FlatDistance(transform.position, target) > arriveDistance + 0.6f)
            {
                SetDestination(target);
                MoveFallback(target, EffectiveMoveSpeed * dt);
                _status = "moving_to_repair";
                return;
            }

            SetAgentStopped(true);
            _status = "repairing";
            _workPulse = 1f;
            float healed = _repairTarget.Repair(EffectiveWorkRate * 6.5f * dt);
            if (healed > 0f)
                EarnCredits(Mathf.Clamp(healed * 5.5f, 1.5f, 25f), "repair");

            if (!_repairTarget.NeedsRepair)
            {
                DemoAudio.PlayRepair(target);
                DemoVfx.ClaimRing(target, new Color(0.45f, 0.85f, 1f));
                _status = "repaired";
                _repairTarget = null;
            }
        }

        private void ContributeBuildLabor(float workSeconds)
        {
            if (_placer == null || _activeFlag == null) return;
            var orders = _placer.Orders;
            ConstructionOrder best = null;
            float bestDist = data != null
                ? CivRules.BuildLabourReach(_loop != null ? _loop.Civ : null, data.specialistClass)
                : OverseerRules.BuildLabourRadius;
            Vector3 me = transform.position;
            for (int i = 0; i < orders.Count; i++)
            {
                var o = orders[i];
                if (o == null || o.IsComplete) continue;
                float d = Vector3.Distance(me, o.WorldPosition);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = o;
                }
            }
            if (best != null)
            {
                _placer.ApplyLabor(best, workSeconds);
                _buildLaborHit = true;
                if (Time.time >= _nextWeldSfx)
                {
                    _nextWeldSfx = Time.time + Random.Range(0.35f, 0.6f);
                    DemoAudio.PlayConstructionTick(best.WorldPosition);
                }
            }
        }

        private void TickRest(float dt)
        {
            Vector3 inn = RestPosition;
            if (FlatDistance(transform.position, inn) > KingdomLife.RefugeArrive)
            {
                AdvanceToward(inn, dt, false);
                _status = "seeking_inn";
                return;
            }

            SetAgentStopped(true);
            _restTimer += dt;
            _status = "resting_at_inn";
            TickInnStay(dt);
            if (_restTimer > 3f && fatigue < 0.35f)
                _restTimer = 0f;
        }

        private void TickFlee(float dt)
        {
            TrySelfAbility(AbilityTrigger.Flee);
            Vector3 inn = RestPosition;
            if (FlatDistance(transform.position, inn) > KingdomLife.RefugeArrive)
            {
                AdvanceToward(inn, dt, false);
                _status = "fleeing";
                return;
            }

            SetAgentStopped(true);
            _status = "refuge_inn";
            TickInnStay(dt);
            fatigue = Mathf.Clamp01(fatigue - dt * 0.08f);
            healthNormalized = Mathf.Clamp01(healthNormalized + dt * restHealPerSecond);
        }

        private void TickInnStay(float dt)
        {
            var inn = _loop?.Village?.NearestByCategory(
                transform.position, 12f, BuildingCategory.Inn, BuildingCategory.FobotYard);
            if (!_innPaid)
                _innPaid = SpendAt(inn, OverseerRules.InnStayMet, "inn");
            _innFeeTimer += dt;
            if (_innFeeTimer < OverseerRules.InnStaySeconds) return;
            _innFeeTimer = 0f;
            _innPaid = SpendAt(inn, OverseerRules.InnStayMet, "inn");
            if (!_innPaid)
                _status = "inn_broke";
        }

        private void TickWorkshopRepair(float dt)
        {
            _workshopRepairCooldown = Mathf.Max(0f, _workshopRepairCooldown - dt);
            if (_workshopRepairCooldown > 0f) return;
            if (Workplace == null || !Workplace.IsAlive) return;
            if (!Workplace.IsWorkshop && !Workplace.IsGuild) return;
            if (FlatDistance(transform.position, Workplace.WorldPosition) > 5f) return;
            if (healthNormalized >= 0.92f && fatigue <= 0.22f) return;
            if (!SpendAt(Workplace, OverseerRules.WorkshopRepairMet, "workshop"))
            {
                _status = "workshop_broke";
                _workshopRepairCooldown = 4f;
                return;
            }

            healthNormalized = Mathf.Clamp01(healthNormalized + OverseerRules.WorkshopRepairHp);
            fatigue = Mathf.Clamp01(fatigue - OverseerRules.WorkshopRepairFatigue);
            _workshopRepairCooldown = 6f;
            _status = "workshop_repair";
            DemoVfx.ClaimRing(transform.position, new Color(0.55f, 0.82f, 1f));
            ConsiderGuildUpgrade();
        }

        private float _sinceLevyHandIn;

        /// <summary>Test rig: where the levy chest is (null = none). Set together with <see cref="LevyDeliveredForTest"/>.</summary>
        internal System.Func<Vector3, Vector3?> LevyChestForTest;
        /// <summary>Test rig: receives the delivered line instead of the colony log.</summary>
        internal System.Action<int, string> LevyDeliveredForTest;

        /// <summary>Walkable spot nearest a levy chest; the chest centre itself when there is no mesh.</summary>
        private static Vector3 ChestApproach(Vector3 chest)
        {
            return NavMesh.SamplePosition(chest, out NavMeshHit hit, LevyRun.ChestApproachSample, NavMesh.AllAreas)
                ? hit.position
                : chest;
        }

        private bool TickLevy(float dt, bool duringFlag = false)
        {
            if (data == null || data.specialistClass != SpecialistClass.CourierBot) return false;
            if (_incapacitated || _scrapped) return false;
            bool rig = LevyChestForTest != null;
            if (!rig && _loop?.Village == null) return false;
            if ((!duringFlag && _lastDecision.Action == SpecialistAction.PursueFlag) ||
                _lastDecision.Action == SpecialistAction.Hunt ||
                _lastDecision.Action == SpecialistAction.Flee ||
                _lastDecision.Action == SpecialistAction.Rest)
                return false;

            if (_levyCarry > 0)
            {
                Vector3 chestPos;
                bool tower = false;
                if (rig)
                {
                    Vector3? p = LevyChestForTest(transform.position);
                    if (!p.HasValue) return false;
                    chestPos = p.Value;
                }
                else
                {
                    var chest = _loop.Village.NearestLevyChest(transform.position);
                    if (chest == null) return false;
                    chestPos = chest.WorldPosition;
                    tower = chest.IsWatchtower;
                }
                Vector3 approach = ChestApproach(chestPos);
                if (!LevyRun.AtChest(FlatDistance(transform.position, chestPos), FlatDistance(transform.position, approach)))
                {
                    SetDestination(approach);
                    MoveFallback(approach, EffectiveMoveSpeed * dt);
                    _status = tower ? "levy_tower" : "levy_home";
                    return true;
                }

                int n = _levyCarry;
                _levyCarry = 0;
                _sinceLevyHandIn = 0f;
                if (rig) LevyDeliveredForTest?.Invoke(n, CompactJex.LevyDelivered(n));
                else _loop.DeliverLevy(n);
                _status = "levy_delivered";
                DemoVfx.ClaimRing(transform.position, new Color(0.96f, 0.78f, 0.22f));
                return true;
            }

            if (rig) return false;
            var stop = _loop.Village.NearestLevyStop(transform.position, 80f);
            if (stop == null) { _sinceLevyHandIn = 0f; return false; }
            if (FlatDistance(transform.position, stop.WorldPosition) > LevyRun.CollectArrive)
            {
                SetDestination(stop.WorldPosition);
                MoveFallback(stop.WorldPosition, EffectiveMoveSpeed * dt);
                _status = "levy_collect";
                return true;
            }

            int take = stop.TakeLevy();
            if (take <= 0) { _sinceLevyHandIn = 0f; return false; }
            _levyCarry += take;
            _status = "levy_loaded";
            return true;
        }

        private bool TickAidStation(float dt)
        {
            if (_incapacitated || _scrapped || data == null) return false;
            if (healthNormalized > 0.72f) return false;
            if (_loop?.Village == null) return false;
            if (_lastDecision.Action == SpecialistAction.PursueFlag ||
                _lastDecision.Action == SpecialistAction.Hunt ||
                _lastDecision.Action == SpecialistAction.Flee)
                return false;

            var aid = _loop.Village.NearestByCategory(
                transform.position, 70f, BuildingCategory.AidStation);
            if (aid == null || !aid.IsAlive) return false;
            if (FlatDistance(transform.position, aid.WorldPosition) > OverseerRules.AidArrive)
            {
                SetDestination(aid.WorldPosition);
                MoveFallback(aid.WorldPosition, EffectiveMoveSpeed * dt);
                _status = "seeking_aid";
                return true;
            }

            if (credits < OverseerRules.AidStationHealCost)
            {
                _status = "aid_broke";
                return true;
            }

            if (!SpendAt(aid, OverseerRules.AidStationHealCost, "aid"))
                return true;
            healthNormalized = Mathf.Clamp01(healthNormalized + OverseerRules.AidStationHealHp);
            fatigue = Mathf.Clamp01(fatigue - 0.15f);
            _status = "aid_patched";
            DemoVfx.ClaimRing(transform.position, new Color(0.45f, 0.95f, 0.62f));
            DemoAudio.PlayHeal(transform.position);
            return true;
        }

        private void TickWatchPost()
        {
            if (Workplace == null || !Workplace.IsAlive || !Workplace.IsWatchtower) return;
            if (data == null || !Workplace.AcceptsGuard(data.specialistClass)) return;
            if (FlatDistance(transform.position, Workplace.WorldPosition) > 6f) return;
            _status = Workplace.LaserArmed ? "tower_lasers" : "posted_watch";
        }

        private void DropDuty(string reason, float fraction)
        {
            int lost = _duty.Drop(fraction);
            if (lost > 0)
            {
                // reason is an id ("downed" / "scrapped"); show the word, not the id.
                string shown = reason == "downed" ? Loc.S("downed") : reason == "scrapped" ? Loc.S("scrapped") : reason;
                _loop?.LogOverseer(Loc.F("{0} {1} — {2:N0} EU dropped.", Record.Name, shown, lost));
            }
        }

        /// <summary>
        /// Hand carried tax in at the guild till. Happens on a pay-duty walk, or whenever the
        /// hero passes its guild with tax in hand.
        /// </summary>
        private void TickPayDuty()
        {
            if (_duty.Carry <= 0 || _incapacitated || _scrapped) return;
            var t = MajestyEconomy.Tuning;
            var till = GuildTill();
            if (till == null || !till.IsAlive) return;
            if (FlatDistance(transform.position, till.WorldPosition) > TillReach(till.Category, t.taxPayArrive))
                return;
            int paid = _duty.Pay();
            till.AccrueLevy(paid);
            _loop?.NoteGuildTax(paid);
            _status = "duty_paid";
            DemoVfx.ClaimRing(transform.position, new Color(0.96f, 0.78f, 0.22f));
            if (_lastDecision.Reason == "pay_duty")
                _thinkTimer = 0f; // decide what to do next right away
        }

        /// <summary>
        /// How near the till's centre a hero hands its tax in: at the building, not at its centre.
        /// The walls (and the NavMesh carved around them) stop a hero a few metres out, further at a corner.
        /// </summary>
        internal static float TillReach(BuildingCategory till, float taxPayArrive) =>
            Mathf.Max(1f, taxPayArrive) + 1.5f + ColonyLayout.FootprintMeters(till) * 0.5f;

        /// <summary>
        /// How far from the till's centre the tax walk looks for ground to stand on; always inside
        /// <see cref="TillReach"/>. A hero away from its workshop pays at the Commons, which is 18 m
        /// across: the 5 m an ordinary walk samples found no NavMesh there, the agent got no path,
        /// and the walk stopped where long-walk travel hands over, 30 m out. Defense Mechs, always in
        /// the field, carried 450-1,500 EU of tax for whole worlds (autoplay).
        /// </summary>
        internal static float TillSampleRadius(BuildingCategory till) =>
            ColonyLayout.FootprintMeters(till) * 0.5f + 4f;

        private void DropLevy(string reason)
        {
            if (_levyCarry <= 0) return;
            int n = _levyCarry;
            _levyCarry = 0;
            _loop?.NoteLevyStolen(n, transform.position, false, null, LevyLossCause.Destroyed);
        }

        private void TickGuildAndMarket(float dt)
        {
            _shopCooldown = Mathf.Max(0f, _shopCooldown - dt);
            ConsiderGuildUpgrade();
            ConsiderMarketBuy();
            ConsiderBlacksmithBuy();
        }

        private void ConsiderGuildUpgrade()
        {
            if (_shopCooldown > 0f || data == null) return;
            if (Workplace == null || !Workplace.IsAlive || !Workplace.IsGuild) return;
            if (FlatDistance(transform.position, Workplace.WorldPosition) > 6f) return;
            if (MajestyEconomy.Tuning.ShopPriorityFor(data.specialistClass).armor == ShopNeed.Min) return;
            var item = ShopCatalog.BestGuildUpgrade(data.specialistClass, Mathf.FloorToInt(credits), equippedSuit);
            if (item != null)
                TryBuy(item, Workplace);
        }

        private void ConsiderMarketBuy()
        {
            if (_shopCooldown > 0f || data == null) return;
            if (_loop?.Village == null) return;
            var market = _loop.Village.NearestByCategory(transform.position, 6f, BuildingCategory.Market);
            if (market == null) return;
            var item = ShopCatalog.PreferredMarketBuy(
                data.specialistClass, Mathf.FloorToInt(credits), healthNormalized, equippedAccessory,
                MajestyEconomy.Tuning.ShopPriorityFor(data.specialistClass));
            if (item != null)
                TryBuy(item, market);
        }

        private void ConsiderBlacksmithBuy()
        {
            if (_shopCooldown > 0f || data == null) return;
            if (_loop?.Village == null) return;
            var smith = _loop.Village.NearestByCategory(transform.position, 6f, BuildingCategory.Blacksmith);
            if (smith == null) return;
            var item = ShopCatalog.BestBlacksmithBuy(
                data.specialistClass, Mathf.FloorToInt(credits), equippedSuit, equippedWeapon,
                MajestyEconomy.Tuning.ShopPriorityFor(data.specialistClass));
            if (item != null)
                TryBuy(item, smith);
        }

        private bool TryBuy(ShopItemDef item, ColonyStructure vendor)
        {
            if (item == null || credits < item.Cost) return false;
            if (!SpendAt(vendor, item.Cost, null)) return false;
            _shopCooldown = 8f;

            if (item.Kind == ShopItemKind.PermanentSuit)
            {
                equippedSuit = item.Id;
                DemoVfx.ClaimRing(transform.position, new Color(0.7f, 0.85f, 1f));
                DemoAudio.PlayEquip(transform.position);
                Debug.Log($"[Shop] {data.displayName} bought {item.DisplayName} for {item.Cost} EU");
                return true;
            }

            if (item.Kind == ShopItemKind.Accessory)
            {
                equippedAccessory = item.Id;
                DemoVfx.ClaimRing(transform.position, new Color(0.95f, 0.82f, 0.28f));
                DemoAudio.PlayEquip(transform.position);
                Debug.Log($"[Shop] {data.displayName} bought {item.DisplayName} for {item.Cost} EU");
                return true;
            }

            if (item.Kind == ShopItemKind.Weapon)
            {
                equippedWeapon = item.Id;
                DemoVfx.ClaimRing(transform.position, new Color(0.92f, 0.55f, 0.18f));
                DemoAudio.PlayEquip(transform.position);
                Debug.Log($"[Shop] {data.displayName} bought {item.DisplayName} for {item.Cost} EU");
                return true;
            }

            if (item.HealAmount > 0f)
                healthNormalized = Mathf.Clamp01(healthNormalized + item.HealAmount);

            _geneTimer = Mathf.Max(_geneTimer, item.DurationSeconds);
            _geneCourage = Mathf.Max(_geneCourage, item.CourageBonus);
            _geneSpeed = Mathf.Max(_geneSpeed, item.SpeedBonus);
            _geneWork = Mathf.Max(_geneWork, item.WorkBonus);
            DemoVfx.ClaimRing(transform.position, new Color(0.55f, 1f, 0.45f));
            DemoAudio.PlayHeal(transform.position);
            Debug.Log($"[Shop] {data.displayName} bought {item.DisplayName} for {item.Cost} EU");
            return true;
        }

        private void TickHunt(float dt)
        {
            if (!TryNearestStalker(out Vector3 prey, out float dist))
            {
                _status = "hunt_lost";
                return;
            }

            if (dist > KingdomLife.HuntRange)
            {
                SetDestination(prey);
                MoveFallback(prey, EffectiveMoveSpeed * dt);
                _status = "hunting";
                return;
            }

            SetAgentStopped(true);
            _status = "engaging";
            _workPulse = 1f;
            var strikeClips = Clips;
            if (strikeClips != null) strikeClips.NotifyStrike();
            var stalker = NearestStalkerAgent();
            if (stalker != null)
            {
                float dps = StrikeDps(stalker.Kind);
                StrikeFauna(stalker, dps * dt);
                TrySelfAbility(AbilityTrigger.Engage);
                if (healthNormalized < (_loop?.Abilities?.hurtLine ?? 0.6f))
                    TrySelfAbility(AbilityTrigger.Hurt);
                if (stalker.IsAlive)
                    TryStrikeAbility(stalker);
            }
        }

        // ------------------------------------------------------------------ abilities (Majesty 2 unit actions)

        /// <summary>Normal strike damage per second against this kind of fauna.</summary>
        private float StrikeDps(FaunaKind kind) =>
            EffectiveWorkRate * 8f * HuntDpsMul(kind) * LevelDpsMul * (1f + WeaponDamageBonus()) * _statuses.OutgoingMul *
            CivStrikeMul();

        /// <summary>
        /// The civ's near-home bonus on strikes (the Mandate's Bulwark and Picket). Exactly 1 for
        /// any other unit and away from home; the distance is only checked for units that have it.
        /// </summary>
        private float CivStrikeMul()
        {
            var civ = _loop != null ? _loop.Civ : null;
            if (data == null || !CivRules.HasNearHomeBonus(civ, data.specialistClass)) return 1f;
            return CivRules.StrikeDamageMul(civ, data.specialistClass, _loop.IsNearHome(transform.position));
        }

        private void TickStatuses(float dt)
        {
            if (_statuses.Count == 0) return;
            float dh = _statuses.Tick(dt);
            if (dh > 0f) ReceiveHeal(dh);
            else if (dh < 0f) ApplyDamage(-dh, false);
        }

        public bool ApplyStatus(StatusKind kind, float magnitude, float duration, float period = 0f)
        {
            if (_scrapped || _incapacitated) return false;
            if (_invulnLeft > 0f && StatusEffects.IsHarmful(kind)) return false;
            if (IsShielded && StatusEffects.IsHarmful(kind)) return false; // Aegis Field blocks afflictions
            return _statuses.Apply(kind, magnitude, duration, period);
        }

        /// <summary>A creature's bite put a status on this robot.</summary>
        public bool Afflict(in FaunaAffliction a)
        {
            if (!ApplyStatus(a.status, a.magnitude, a.duration, a.period)) return false;
            if (!string.IsNullOrEmpty(a.label)) ShowRefusal(a.label);
            return true;
        }

        private void TryStrikeAbility(DustStalkerAgent target)
        {
            var t = _loop?.Abilities;
            if (t == null || data == null || _statuses.Stunned) return;
            if (!_abilities.TryPick(t, data.specialistClass, Level, AbilityTrigger.Strike, target.Kind, Time.time, out var a))
                return;

            Vector3 at = target.transform.position;
            HitWithAbility(target, a);
            if (a.aoeRadius > 0f && _loop != null)
            {
                var all = _loop.Stalkers;
                for (int i = 0; i < all.Count; i++)
                {
                    var s = all[i];
                    if (s == null || s == target || !s.IsAlive) continue;
                    if (FlatDistance(at, s.transform.position) > a.aoeRadius) continue;
                    HitWithAbility(s, a);
                }
            }
            UsedAbility(t, a, at, new Color(1f, 0.6f, 0.2f));
        }

        private void HitWithAbility(DustStalkerAgent s, ClassAbilityDef a)
        {
            if (a.damageMul > 0f)
                StrikeFauna(s, StrikeDps(s.Kind) * a.damageMul);
            if (a.appliesStatus && s.IsAlive)
                s.ApplyStatus(a.status, a.statusMagnitude, a.statusDuration, a.statusPeriod);
            if (a.taunts && s.IsAlive)
                s.Taunt(this, a.tauntDuration);
        }

        private void TrySelfAbility(AbilityTrigger trigger)
        {
            var t = _loop?.Abilities;
            if (t == null || data == null || _incapacitated || _statuses.Stunned) return;
            if (!_abilities.TryPick(t, data.specialistClass, Level, trigger, null, Time.time, out var a, CanUseSelf))
                return;
            if (a.appliesStatus)
                _statuses.Apply(a.status, a.statusMagnitude, a.statusDuration, a.statusPeriod);
            if (!string.IsNullOrEmpty(a.summonId) && t.TryGetCompanion(a.summonId, out var companion))
                CompanionDrone.Spawn(_loop, this, companion);
            UsedAbility(t, a, transform.position, new Color(0.55f, 0.85f, 1f));
        }

        /// <summary>Summons respect their cap (Majesty i_cap): no new escort while one is still out.</summary>
        private bool CanUseSelf(ClassAbilityDef a) =>
            string.IsNullOrEmpty(a.summonId) ||
            CompanionDrone.CountFor(this, a.summonId) < Mathf.Max(1, a.summonCap);

        private void TryAllyAbility(SpecialistAgent ally)
        {
            var t = _loop?.Abilities;
            if (t == null || data == null || ally == null || _statuses.Stunned) return;
            if (!_abilities.TryPick(t, data.specialistClass, Level, AbilityTrigger.Ally, null, Time.time, out var a)) return;
            if (a.appliesStatus && !ally.ApplyStatus(a.status, a.statusMagnitude, a.statusDuration, a.statusPeriod))
                return;
            UsedAbility(t, a, ally.transform.position, new Color(0.45f, 1f, 0.55f));
        }

        private void UsedAbility(AbilityTuning t, ClassAbilityDef a, Vector3 at, Color color)
        {
            _abilities.NoteUsed(t, a, Time.time);
            LastAbility = a.displayName;
            DemoVfx.WorkSpark(at, color);
            if (!string.IsNullOrEmpty(a.displayName))
                ShowRefusal(a.DisplayNameText.ToUpperInvariant());
        }

        private void TickWanderTown(float dt)
        {
            Vector3 dest = _lastDecision.TargetPosition;
            if (dest.sqrMagnitude < 0.01f)
                dest = KingdomLife.Plaza(ColonyLayout.NearestCampusIndex(transform.position));

            if (_lastDecision.Reason == "pay_duty" &&
                _duty.NoteWalk(FlatDistance(transform.position, dest), dt, Time.time))
            {
                Debug.Log($"[Specialist] {data?.displayName} cannot reach its guild till — keeps {_duty.Carry} EU of tax for later.");
                _thinkTimer = 0f; // back to bounties and hunting now
                return;
            }

            float arrive = Mathf.Max(0.8f, idleWanderRadius * 0.55f);
            if (FlatDistance(transform.position, dest) < arrive)
            {
                _status = _lastDecision.Reason ?? "wandering";
                SetAgentStopped(true);
                TryPartyFollowWork(dt);
                TickTerraformerVocation(dt);
                TickWorkshopRepair(dt);
                TickGuildAndMarket(dt);
                TickLevy(dt);
                TickWatchPost();
                TickAidStation(dt);
                return;
            }

            if (TickLevy(dt))
                return;
            if (TickAidStation(dt))
                return;

            // A walk across the map (home from a den, to the guild till) travels the way Rest and
            // Flee do. The agent's own path ends at the river a Clear Threat walk forded on the way
            // out, and the hero stood there for the rest of the world (autoplay, Earth: Defense
            // Mechs "patrolling" / "pay_duty" 100-250 m out on a partial path).
            if (FlatDistance(transform.position, dest) > LongWalkMeters)
                AdvanceToward(dest, dt, false);
            else
            {
                var dutyTill = _lastDecision.Reason == "pay_duty" ? GuildTill() : null;
                SetDestination(dest, false, dutyTill != null ? TillSampleRadius(dutyTill.Category) : 0f);
                MoveFallback(dest, EffectiveMoveSpeed * 0.72f * dt);
            }
            _status = _lastDecision.Reason ?? "wandering";
            TryPartyFollowWork(dt);
            TickTerraformerVocation(dt);
            TickWorkshopRepair(dt);
            TickGuildAndMarket(dt);
        }

        /// <summary>Wander walks longer than this use route travel (fords included) instead of the agent path.</summary>
        internal const float LongWalkMeters = 30f;

        private void TickIdle(float dt)
        {
            TickWanderTown(dt);
        }

        private void TryLevyExchange()
        {
            if (data == null || data.specialistClass != SpecialistClass.CourierBot) return;
            _loop?.Village?.TryCourierLevy(this);
        }

        private bool TryNearestStalker(out Vector3 pos, out float dist)
        {
            pos = Vector3.zero;
            dist = 99f;
            var stalker = NearestStalkerAgent();
            if (stalker == null || !stalker.IsAlive) return false;
            pos = stalker.transform.position;
            dist = FlatDistance(transform.position, pos);
            return dist < 28f;
        }

        private void TickMedic(float dt)
        {
            if (data == null || data.specialistClass != SpecialistClass.Medic) return;
            if (!IsAlive) return;
            var agents = _loop != null ? _loop.Agents : null;
            if (agents == null) return;

            const float range = 3.6f;
            for (int i = 0; i < agents.Count; i++)
            {
                var ally = agents[i];
                if (ally == null || ally == this) continue;
                if (FlatDistance(transform.position, ally.transform.position) > range) continue;
                if (ally.IsIncapacitated)
                    ally.AccelerateRecover(dt);
                else if (ally.HealthNormalized < 0.98f)
                {
                    ally.ReceiveHeal(dt * 0.14f);
                    TryAllyAbility(ally);
                }
            }
        }

        private bool TryNearestWounded(out Vector3 pos, out float dist)
        {
            pos = Vector3.zero;
            dist = 99f;
            var agents = _loop != null ? _loop.Agents : null;
            if (agents == null) return false;

            Vector3 me = transform.position;
            bool found = false;
            for (int i = 0; i < agents.Count; i++)
            {
                var ally = agents[i];
                if (ally == null || ally == this) continue;
                if (!ally.IsIncapacitated && ally.HealthNormalized >= 0.82f) continue;
                float d = FlatDistance(me, ally.transform.position);
                if (d >= 28f || d >= dist) continue;
                dist = d;
                pos = ally.transform.position;
                found = true;
            }

            return found;
        }

        private DustStalkerAgent NearestStalkerAgent() => NearestStalkerWithin(28f);

        private DustStalkerAgent NearestStalkerWithin(float range)
        {
            IReadOnlyList<DustStalkerAgent> list = ThreatsOverride;
            if (list == null)
                list = _loop != null ? _loop.Stalkers : null;
            if (list == null || list.Count == 0) return null;
            DustStalkerAgent best = null;
            float bestD = range;
            Vector3 me = transform.position;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s == null || !s.IsAlive) continue;
                float d = FlatDistance(me, s.transform.position);
                if (d < bestD)
                {
                    bestD = d;
                    best = s;
                }
            }
            return best;
        }

        private Vector3? NearestConstruction()
        {
            if (_placer == null || _placer.Orders == null) return null;
            ConstructionOrder best = null;
            float bestD = 22f;
            Vector3 me = transform.position;
            for (int i = 0; i < _placer.Orders.Count; i++)
            {
                var o = _placer.Orders[i];
                if (o == null || o.IsComplete) continue;
                float d = Vector3.Distance(me, o.WorldPosition);
                if (d < bestD)
                {
                    bestD = d;
                    best = o;
                }
            }
            return best != null ? best.WorldPosition : (Vector3?)null;
        }

        private void TryPartyFollowWork(float dt)
        {
            if (Party == null || Party.IsLeader(this)) return;
            var lead = Party.Leader;
            if (lead == null || lead.ActiveFlag == null || _flags == null) return;
            if (FlatDistance(transform.position, lead.ActiveFlag.WorldPosition) > OverseerRules.PartyFollowerRange)
                return;

            float work = EffectiveWorkRate * OverseerRules.PartyFollowerWork * dt;
            if (data != null && lead.ActiveFlag.Data != null &&
                lead.ActiveFlag.Data.flagType == FlagType.EstablishOutpost)
                work *= CivRules.OutpostFlagWork(_loop != null ? _loop.Civ : null, data.specialistClass);
            if (_flags.ApplyWork(lead.ActiveFlag, work))
                _status = "party_work";
        }

        private void TickTerraformerVocation(float dt)
        {
            if (data == null || data.specialistClass != SpecialistClass.TerraformerBot) return;
            if (_loop?.Village == null || _loop.Settlement == null) return;
            var farm = _loop.Village.NearestByCategory(transform.position, OverseerRules.TerraformerFarmRange, BuildingCategory.Farm);
            if (farm == null) return;
            _terraformerPulseTimer += dt;
            if (_terraformerPulseTimer < OverseerRules.TerraformerPulseInterval) return;
            _terraformerPulseTimer = 0f;
            _loop.Settlement.AddTerraformPulse(OverseerRules.TerraformerPulse);
        }

        private float HuntDpsMul(FaunaKind kind)
        {
            if (data == null) return 1f;
            if (data.specialistClass == SpecialistClass.DefenseMech &&
                (kind == FaunaKind.Stalker || kind == FaunaKind.Hopper))
                return OverseerRules.DefenseStalkerDpsMul;
            if (data.specialistClass == SpecialistClass.SentinelMech && kind == FaunaKind.Stalker)
                return OverseerRules.SentinelStalkerDpsMul;
            return 1f;
        }

        private StalkerLair NearestUnscoutedLair()
        {
            if (_world == null) return null;
            var lairs = _world.Lairs;
            StalkerLair best = null;
            float bestD = 80f;
            for (int i = 0; i < lairs.Count; i++)
            {
                var l = lairs[i];
                if (l == null || l.IsCleared || l.IsScouted) continue;
                float d = FlatDistance(transform.position, l.WorldPosition);
                if (d < bestD)
                {
                    bestD = d;
                    best = l;
                }
            }
            return best;
        }

        /// <summary>
        /// EditMode seam. No visuals, nav agent, or GameLoop. Movement is the direct step.
        /// </summary>
        internal void BindForTravelTest(SpecialistData specialistData, FlagManager flagManager, SpecialistBrain brain)
        {
            data = specialistData;
            _flags = flagManager;
            _brain = brain;
            useNavMesh = false;
            _agent = null;
            _navMesh = null;
            _world = null;
            _loop = null;
            fatigue = 0f;
            healthNormalized = 1f;
            greedHunger = 0.15f;
            _incapacitated = false;
            _scrapped = false;
            _thinkTimer = 0f;
            logDecisions = false;
            _lastDecision = BrainDecision.Idle(0f, "idle");
            _status = "idle";
            _activeFlag = null;
            _claimedActive = false;
            _stuckWatch.Reset();
            _forceRepath = false;
            _watchReady = false;
            _combatCredit = 0f;
            _invulnLeft = 0f;
            _retreatLeft = 0f;
            _directTravel = false;
            _navStall = 0f;
            _navStallReady = false;
            PretendStalledNav = false;
            _yieldThreatId = null;
            _yieldThreatSeconds = 0f;
            ThreatsOverride = null;
            SuppressTravelForTests = false;
            if (transform.localScale.sqrMagnitude < 0.0001f)
                transform.localScale = Vector3.one;
            _baseScale = transform.localScale;
        }

        /// <summary>One simulated tick. EditMode has no player loop, so tests call this.</summary>
        internal void Simulate(float dt)
        {
            if (data == null || _brain == null || _flags == null || _scrapped)
                return;
            if (dt < 0f) dt = 0f;
            if (_fordDetached && !TravelWet(transform.position)) ReattachAfterFord();
            TickYield(dt);
            TickRecovery(dt);
            if (_incapacitated)
            {
                TickIncapacitated(dt);
                return;
            }
            TickNeeds(dt);
            TickThink(dt);
            TickBehaviour(dt);
        }

        private void TickYield(float dt)
        {
            if (_yieldThreatSeconds <= 0f) return;
            _yieldThreatSeconds = Mathf.Max(0f, _yieldThreatSeconds - dt);
            if (_yieldThreatSeconds <= 0f)
                _yieldThreatId = null;
        }

        private bool IsYieldingThreat(FlagHandle flag)
        {
            if (flag == null || _yieldThreatSeconds <= 0f || _yieldThreatId == null || flag.RuntimeId == null)
                return false;
            return ReferenceEquals(_yieldThreatId, flag.RuntimeId) || _yieldThreatId.Equals(flag.RuntimeId);
        }

        private static bool IsClearThreat(FlagHandle flag) =>
            flag != null && flag.Data != null && flag.Data.flagType == FlagType.ClearThreat;

        private Vector3 ClearThreatDestination(FlagHandle flag)
        {
            Vector3 den = flag != null ? flag.WorldPosition : transform.position;
            Vector3 mouth = ClearThreatTravel.DefaultMouthDirection;
            if (_world != null)
            {
                var lair = _world.FindNearestLair(den, 12f);
                if (lair != null)
                {
                    den = lair.WorldPosition;
                    mouth = lair.MouthDirection;
                }
            }
            return ClearThreatTravel.ApproachPoint(den, mouth);
        }

        private void AdvanceToward(Vector3 target, float dt, bool force)
        {
            if (SuppressTravelForTests) return;
            if (dt < 0f) dt = 0f;
            float step = EffectiveMoveSpeed * dt;
            float arrive = IsClearThreat(_activeFlag) && _lastDecision.Action == SpecialistAction.PursueFlag
                ? OverseerRules.ClearThreatAttackRange
                : arriveDistance;
            if (FlatDistance(transform.position, target) <= arrive)
            {
                _route = null;
                _directTravel = false;
                _navStall = 0f;
                _noCloser = 0f;
                return;
            }

            if (PretendStalledNav)
            {
                StepRegardless(target, step);
                return;
            }

            bool denWalk = IsClearThreat(_activeFlag) && _lastDecision.Action == SpecialistAction.PursueFlag;
            bool goalMoved = FlatDistance(_routeGoal, target) > 3f;
            bool stalled = _noCloser >= NavCornerPath.StallReplanSeconds;
            if (force || _route == null || goalMoved || stalled)
            {
                if (stalled) _approachAttempt++;
                RebuildRoute(target, denWalk);
                _noCloser = 0f;
            }

            Vector3 corner = NextCorner(target);
            StepAlongRoute(corner, step);

            float along = FlatDistance(transform.position, target);
            if (along < _bestGoalDist - 0.75f)
            {
                _bestGoalDist = along;
                _noCloser = 0f;
            }
            else
                _noCloser += dt;

            TickPocketEscape(target, dt);
            SeatOnTerrain();
        }

        /// <summary>Game seconds without moving, with no route, before a hero hops out of a pocket.</summary>
        internal const float PocketHopSeconds = 6f;

        private Vector3 _pocketRef;
        private float _pocketStall;

        /// <summary>
        /// A straight-line step snaps onto the nearest mesh, which can carry a hero across a thin
        /// carved ring (rocks round a den) into a pocket that no path leaves; stepping back out, the
        /// nearest mesh is always the pocket again. With no route and no movement for a few seconds,
        /// look further along the way for mesh on the other side and hop there, the way it came in
        /// (autoplay, Earth: a Defense Mech fled at 40% health from 104 m out for the rest of the
        /// world and the last den was never cleared).
        /// </summary>
        private void TickPocketEscape(Vector3 target, float dt)
        {
            if (_route != null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                _pocketStall = 0f;
                _pocketRef = transform.position;
                return;
            }
            if (FlatDistance(transform.position, _pocketRef) > 1f)
            {
                _pocketRef = transform.position;
                _pocketStall = 0f;
                return;
            }
            _pocketStall += dt;
            if (_pocketStall < PocketHopSeconds) return;
            _pocketStall = 0f;

            Vector3 from = transform.position;
            Vector3 dir = target - from;
            dir.y = 0f;
            float len = dir.magnitude;
            if (len < 3f) return;
            dir /= len;
            for (float d = 2f; d <= Mathf.Min(10f, len); d += 1.5f)
            {
                Vector3 probe = from + dir * d;
                probe.y = 0.02f;
                if (TravelWet(probe) || !SampleForAgent(probe, out NavMeshHit hit)) continue;
                Vector3 gained = hit.position - from;
                gained.y = 0f;
                if (Vector3.Dot(gained, dir) < 1.5f) continue; // the sample fell back into the pocket
                if (!_agent.Warp(hit.position)) continue;
                _route = null;
                _pocketRef = transform.position;
                Debug.Log($"[Specialist] {data?.displayName} hops out of a pocket in the mesh ({Vector3.Dot(gained, dir):F1} m).");
                return;
            }
        }

        private void RebuildRoute(Vector3 target, bool denWalk)
        {
            _routeGoal = target;
            _routeCorner = 0;
            if (denWalk && NavCornerPath.TryDenRoute(
                    transform.position, target, OverseerRules.ClearThreatAttackRange,
                    _approachAttempt, TravelWet, out Vector3[] denCorners, out bool viaFord))
            {
                _route = denCorners;
                _routeKind = viaFord ? "ford" : "corner";
                return;
            }

            // Dry if there is a way; otherwise the same single ford a den walk would take, so a
            // hero who forded out to a den can walk (rest, flee, go home) back across.
            if (NavCornerPath.TryWalkRoute(transform.position, target, TravelWet, out Vector3[] corners) &&
                (!denWalk || NavCornerPath.EndsWithinAttackRange(corners, target, OverseerRules.ClearThreatAttackRange)))
            {
                _route = corners;
                _routeKind = "fallback";
                return;
            }

            _route = null;
            _routeKind = null;
        }

        /// <summary>Route type for logs: corner, ford, fallback, or direct (no route; stepping straight).</summary>
        private string RouteKindForLog => _route != null && _route.Length > 0 && !string.IsNullOrEmpty(_routeKind) ? _routeKind : "direct";

        private string _routeKind;

        /// <summary>Den label for logs: the lair object's name, else the flag's runtime ID.</summary>
        private string ClearThreatDenLabel()
        {
            if (_activeFlag != null && _world != null)
            {
                var lair = _world.FindNearestLair(_activeFlag.WorldPosition, 12f);
                if (lair != null) return lair.name;
            }
            return _activeFlag != null ? "flag " + _activeFlag.RuntimeId : "none";
        }

        /// <summary>Keeps the "[ClearThreat] X released the claim — no progress." prefix for log parsers.</summary>
        internal static string ClearThreatReleaseMessage(string who, string den, float distance, string route) =>
            $"[ClearThreat] {who} released the claim — no progress. den={den} dist=" +
            distance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + $"m route={route}";

        private Vector3 NextCorner(Vector3 fallback)
        {
            if (_route == null || _route.Length == 0) return fallback;
            while (_routeCorner < _route.Length - 1 &&
                   FlatDistance(transform.position, _route[_routeCorner]) < 1.35f)
                _routeCorner++;
            return _route[Mathf.Min(_routeCorner, _route.Length - 1)];
        }

        /// <summary>
        /// Follow the corner. A wet cell is refused unless it is a short ford the route asked for.
        /// </summary>
        private bool StepAlongRoute(Vector3 corner, float step)
        {
            Vector3 next = Vector3.MoveTowards(transform.position, new Vector3(corner.x, transform.position.y, corner.z), step);
            bool wet = TravelWet(next);
            bool fordRange = FlatDistance(transform.position, corner) <= NavCornerPath.MaxFordMeters + 1.5f;
            // The mesh stops short of the water (agent radius plus the wet margin). A dry step into
            // that strip samples back onto the bank, so the hero never gets wet. Water just ahead on
            // the way to a ford corner counts as the ford.
            bool ford = fordRange && (wet || WetAhead(next, corner, 3f));
            if (wet && !ford)
            {
                Vector3 dir = next - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) return false;
                Vector3 side = new Vector3(-dir.z, 0f, dir.x).normalized * step;
                Vector3 left = transform.position + side;
                Vector3 right = transform.position - side;
                if (!TravelWet(left)) next = left;
                else if (!TravelWet(right)) next = right;
                else return false;
            }

            // A ford is off the mesh on purpose. Warping would snap the hero back to the near bank,
            // and so would a live agent: it clamps its transform to the mesh every frame. Detach the
            // agent's position while wading and re-seat it on the far bank.
            if (ford)
            {
                if (_agent != null && _agent.enabled && _agent.updatePosition)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                    _agent.updatePosition = false;
                    _fordDetached = true;
                }
                transform.position = next;
                return true;
            }
            ReattachAfterFord();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
                Vector3 warp = new Vector3(next.x, 0.02f, next.z);
                if (SampleForAgent(warp, out NavMeshHit hit) && StepAgentTo(hit.position))
                {
                    Vector3 seated = transform.position;
                    seated.x = hit.position.x;
                    seated.z = hit.position.z;
                    transform.position = seated;
                    return true;
                }
            }
            transform.position = next;
            return true;
        }

        private bool WetAhead(Vector3 from, Vector3 corner, float meters)
        {
            Vector3 dir = corner - from;
            dir.y = 0f;
            float len = Mathf.Min(meters, dir.magnitude);
            if (len < 0.01f) return false;
            dir.Normalize();
            for (float d = 0.5f; d <= len + 0.001f; d += 0.5f)
                if (TravelWet(from + dir * d)) return true;
            return false;
        }

        private bool _fordDetached;

        /// <summary>True while a ford has the agent's position detached from the transform.</summary>
        internal bool FordDetached => _fordDetached;

        /// <summary>Back on dry ground: put the agent where the hero is and let it drive the transform again.</summary>
        private void ReattachAfterFord()
        {
            if (!_fordDetached) return;
            _fordDetached = false;
            if (_agent == null || !_agent.enabled) return;
            if (SampleForAgent(new Vector3(transform.position.x, 0.02f, transform.position.z), out NavMeshHit hit))
                _agent.Warp(hit.position);
            _agent.updatePosition = true;
        }

        internal void UseAgentForTravelTest(NavMeshAgent agent) => _agent = agent;

        private bool TravelWet(Vector3 p)
        {
            if (TravelBlocked != null && TravelBlocked(p)) return true;
            return _world != null && _world.IsOverWater(p, 0.35f);
        }

        private Vector3 ClearThreatDenCenter()
        {
            Vector3 den = _activeFlag != null ? _activeFlag.WorldPosition : transform.position;
            if (_world != null)
            {
                var lair = _world.FindNearestLair(den, 12f);
                if (lair != null) den = lair.WorldPosition;
            }
            return den;
        }

        /// <summary>Put the pivot on the terrain. A recovered mech was saved under the surface.</summary>
        /// <summary>
        /// Sample only this agent's NavMesh. An AllAreas sample can land on another agent type's mesh,
        /// and warping there logs "Failed to create agent".
        /// </summary>
        private bool SampleForAgent(Vector3 point, out NavMeshHit hit)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = _agent.agentTypeID, areaMask = NavMesh.AllAreas };
            return NavMesh.SamplePosition(point, out hit, 2.5f, filter);
        }
        /// <summary>
        /// Short hops slide the agent along its mesh with Move. Warp re-creates the agent, and near
        /// carved river cells that logs "Failed to create agent" even on a sampled point.
        /// </summary>
        private bool StepAgentTo(Vector3 onMesh)
        {
            Vector3 delta = onMesh - _agent.nextPosition;
            delta.y = 0f;
            // Move only along a clear straight line on the mesh; a hop across a carved edge still warps.
            var filter = new NavMeshQueryFilter { agentTypeID = _agent.agentTypeID, areaMask = NavMesh.AllAreas };
            if (delta.sqrMagnitude < 1f && !NavMesh.Raycast(_agent.nextPosition, onMesh, out _, filter))
            {
                _agent.Move(delta);
                return true;
            }
            return _agent.Warp(onMesh);
        }
        private void SeatOnTerrain()
        {
            if (TerrainDataBake.Current == null) return;
            if (TravelWet(transform.position)) return;
            Vector3 p = transform.position;
            p.y = TerrainDataBake.GroundHeight(p);
            transform.position = p;
            Vector3 probe = new Vector3(p.x, 0.02f, p.z);
            // Seat only onto a sampled point of this agent's mesh, never a raw off-mesh warp.
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh &&
                SampleForAgent(probe, out NavMeshHit hit))
                StepAgentTo(hit.position);
        }

        /// <summary>
        /// True when the agent is still working out a path, or the path still has
        /// distance left. A path that says "arrived" while the den is far away is not carrying us.
        /// </summary>
        private bool NavPathCarries(Vector3 target)
        {
            if (_agent == null || !_agent.isOnNavMesh) return false;
            if (_agent.pathPending) return true;
            if (_agent.pathStatus == NavMeshPathStatus.PathInvalid) return false;
            float remaining = _agent.remainingDistance;
            if (float.IsPositiveInfinity(remaining)) return false;
            float along = FlatDistance(transform.position, target);
            if (along > arriveDistance + 1.5f && remaining <= _agent.stoppingDistance + 0.35f)
                return false;
            return true;
        }

        private void StepRegardless(Vector3 target, float step)
        {
            target.y = transform.position.y;
            Vector3 next = Vector3.MoveTowards(transform.position, target, step);
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
                if (_agent.Warp(next)) return;
            }
            transform.position = next;
        }

        /// <summary>Melee only. The 28 m hunt radius must not pull a Clear Threat hero off the walk.</summary>
        private bool TryEngageThreatInReach(float dt)
        {
            var stalker = NearestStalkerWithin(KingdomLife.HuntRange + 0.05f);
            if (stalker == null) return false;
            if (FlatDistance(transform.position, stalker.transform.position) > KingdomLife.HuntRange)
                return false;

            SetAgentStopped(true);
            _status = "engaging";
            _workPulse = 1f;
            var strikeClips = Clips;
            if (strikeClips != null) strikeClips.NotifyStrike();
            StrikeFauna(stalker, StrikeDps(stalker.Kind) * dt);
            TrySelfAbility(AbilityTrigger.Engage);
            if (healthNormalized < (_loop?.Abilities?.hurtLine ?? 0.6f))
                TrySelfAbility(AbilityTrigger.Hurt);
            if (stalker.IsAlive)
                TryStrikeAbility(stalker);
            return true;
        }

        private void ReleaseClearThreatStuck()
        {
            if (_activeFlag == null) return;
            string who = data != null && !string.IsNullOrEmpty(data.displayName) ? data.displayName : "Bot";
            Debug.Log(ClearThreatReleaseMessage(who, ClearThreatDenLabel(),
                FlatDistance(transform.position, ClearThreatDenCenter()), RouteKindForLog));
            _yieldThreatId = _activeFlag.RuntimeId;
            _yieldThreatSeconds = OverseerRules.ClearThreatYieldSeconds;
            ReleaseClaim();
            _activeFlag = null;
            _hasIdleTarget = false;
            _forceRepath = false;
            _watchReady = false;
            _combatCredit = 0f;
            _lastDecision = BrainDecision.Wander(transform.position, 0.15f, "clear_threat_yield");
            _status = "clear_threat_yield";
            SetAgentStopped(true);
        }

        private void SetDestination(Vector3 world, bool force = false, float sampleRadius = 0f)
        {
            if (_agent == null || !_agent.isOnNavMesh) return;
            SetAgentStopped(false);
            float radius = sampleRadius > 0f ? sampleRadius : 5f;
            if (_navMesh != null && _navMesh.SamplePosition(world, out Vector3 onMesh, radius))
                world = onMesh;
            if (force)
                _agent.ResetPath();
            // Compare on the plane. A y mismatch retried SetDestination every frame and
            // left the path pending, so the body never left the colony.
            Vector3 have = _agent.destination;
            float dx = have.x - world.x;
            float dz = have.z - world.z;
            if (force || (!_agent.pathPending && dx * dx + dz * dz > 0.25f))
                _agent.SetDestination(world);
        }

        private void MoveFallback(Vector3 target, float step)
        {
            if (_agent != null && _agent.isOnNavMesh) return;
            target.y = transform.position.y;
            transform.position = Vector3.MoveTowards(transform.position, target, step);
        }

        private void SetAgentStopped(bool stopped)
        {
            if (_agent == null) return;
            if (_agent.isOnNavMesh)
                _agent.isStopped = stopped;
            if (stopped && _agent.isOnNavMesh)
                _agent.ResetPath();
        }

        /// <summary>Authored clip player on the visual (cached; looked up at most twice a second).</summary>
        private UnitClipPlayer Clips
        {
            get
            {
                if (_clips == null && Time.time >= _clipsLookup)
                {
                    _clips = GetComponentInChildren<UnitClipPlayer>();
                    _clipsLookup = Time.time + 0.5f;
                }
                return _clips;
            }
        }

        /// <summary>Statuses that should play the class Work loop (build, extract, repair ...).</summary>
        public static bool IsLabourStatus(string status)
        {
            if (string.IsNullOrEmpty(status)) return false;
            return status.StartsWith("working_", System.StringComparison.Ordinal)
                   || status == "repairing"
                   || status == "workshop_repair"
                   || status == "party_work";
        }

        private void TickWorkPulse(float dt)
        {
            // A downed robot sags and stops walking; the work pulse still composes on top.
            if (_motion != null) _motion.SetSuspended(_incapacitated);
            var clips = Clips;
            if (clips != null)
            {
                clips.SetDowned(_incapacitated);
                clips.SetWorking(!_incapacitated && IsLabourStatus(_status));
            }

            if (_workPulse > 0f)
            {
                _workPulse = Mathf.Max(0f, _workPulse - dt * 3f);
                float s = 1f + Mathf.Sin((1f - _workPulse) * Mathf.PI) * 0.18f * _workPulse;
                transform.localScale = _baseScale * s;
            }
            else if (_radExposed)
            {
                float s = 1f + Mathf.Sin(Time.time * 6.5f) * 0.035f;
                transform.localScale = _baseScale * s;
            }
            else if (transform.localScale != _baseScale)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, _baseScale, dt * 8f);
            }
        }

        private void ReleaseClaim()
        {
            if (_claimedActive && _activeFlag != null && _flags != null)
                _flags.RemoveClaim(_activeFlag);
            _claimedActive = false;
        }

        private void OnDestroy()
        {
            SetWorkplace(null);
            ReleaseClaim();
        }

        public void DebugSetFatigue(float value) => fatigue = Mathf.Clamp01(value);

        /// <summary>Loose sand slows the robot; lava burns it for as long as it stands there.</summary>
        private void TickGround(float dt)
        {
            if (_world == null)
            {
                _terrainMove = 1f;
                return;
            }
            Vector3 here = transform.position;
            _terrainMove = _world.TravelScaleAt(here);
            if (!_world.IsOverLava(here)) return;

            ApplyDamage(PlanetaryWorldGen.LavaDamagePerSecond * dt, false);
            _lavaFlash -= dt;
            if (_lavaFlash > 0f) return;
            _lavaFlash = 1.2f;
            DemoVfx.HitFlash(transform, new Color(1f, 0.5f, 0.1f));
            if (_lavaToast) return;
            _lavaToast = true;
            _loop?.NoteLavaExposure();
        }

        private void TickRadiation(float dt)
        {
            var body = _loop != null ? _loop.BodyProfile : null;
            if (body == null || body.RadiationDrainPerSecond <= 0f)
            {
                _radExposed = false;
                return;
            }

            float nearest = FlatDistance(transform.position, ColonyLayout.CampusOrigin);
            if (OutpostClaimed)
                nearest = Mathf.Min(nearest, FlatDistance(transform.position, ColonyLayout.CampusBOrigin));

            _radExposed = nearest > body.RadiationSafeRadius;
            if (!_radExposed) return;

            ApplyDamage(body.RadiationDrainPerSecond * dt, false);
            _radFlash -= dt;
            if (_radFlash <= 0f)
            {
                _radFlash = 2.4f;
                DemoVfx.HitFlash(transform, new Color(0.45f, 0.85f, 1f));
                if (!_radToast)
                {
                    _radToast = true;
                    _loop.NoteRadiationExposure();
                }
            }
        }

        private bool OutpostClaimed =>
            _loop != null && _loop.Settlement != null && _loop.Settlement.HasOutpost;

        private Vector3 RestPosition =>
            KingdomLife.RestNear(transform.position, OutpostClaimed);

        private float BodyMoveScale()
        {
            var body = _loop != null ? _loop.BodyProfile : null;
            return body != null ? Mathf.Clamp(body.MoveSpeedScale, 0.5f, 1.4f) : 1f;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        public string DebugLine()
        {
            string flagInfo = _activeFlag != null
                ? $"{_activeFlag.Data.flagType} b={FlagBountySync.Amount(_activeFlag):N0} EU"
                : "-";
            string nav = _agent != null && _agent.isOnNavMesh ? "nav" : "direct";
            return $"{data?.displayName ?? "?"} L{Level} | {_lastDecision.Action} | " +
                   $"score={_lastDecision.Score:F2} | {_lastDecision.Reason} | " +
                   $"hp={healthNormalized:F2} fat={fatigue:F2} purse={credits:F0} | " +
                   $"flag={flagInfo} | {_status} | {nav}" +
                   (_incapacitated ? " [DOWN]" : "");
        }
    }
}
