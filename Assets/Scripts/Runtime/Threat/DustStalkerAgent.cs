using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Minimal non-sentient lunar fauna. Wanders, raises ThreatPressure when prey is near,
    /// and despawns when a claimed ClearThreat flag is worked down next to it.
    /// No full combat system — pressure + death only so personalities diverge under danger.
    /// </summary>
    public class DustStalkerAgent : MonoBehaviour
    {
        private UnitClipPlayer _clips;

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 1.35f;
        [SerializeField] private float wanderRadius = 10f;
        [SerializeField] private float wanderRetargetSeconds = 4f;

        [Header("Aggro / pressure")]
        [SerializeField] private float aggroRange = 11f;
        [Tooltip("Pressure added to ThreatPressure while aggro is active (stacked via peak).")]
        [SerializeField] [Range(0f, 1f)] private float aggroPressure = 0.55f;
        [SerializeField] [Range(0f, 1f)] private float idlePressure = 0.08f;

        [Header("Defeat (via ClearThreat flags)")]
        [SerializeField] private float defeatLinkRadius = 4.5f;
        [SerializeField] private float maxHealth = 28f;
        [SerializeField] private float damagePerSecondWhileCleared = 9f;

        [Header("Phase 2A bite")]
        [SerializeField] private float biteRange = 3.2f;
        [SerializeField] private float biteDamagePerSecond = 0.18f;

        [Header("Visual")]
        [SerializeField] private Color stalkerColor = new Color(0.45f, 0.08f, 0.1f);
        [SerializeField] private float bobAmp = 0.12f;
        [SerializeField] private float bobSpeed = 3.2f;

        private static int _nextSourceId = 1;

        private ThreatPressure _threat;
        private FlagManager _flags;
        private Vector3 _home;
        private Vector3 _wanderTarget;
        private float _wanderTimer;
        private float _health;
        private bool _aggro;
        private bool _downed;
        private bool _corpseReleased;
        private float _downHold;
        /// <summary>How long a Down clip stays on screen before the corpse is destroyed.</summary>
        public const float DownCorpseSeconds = 1.2f;
        private object _sourceId;
        private Vector3 _baseScale;
        private float _yBase;
        private TextMesh _label;
        private Renderer _rend;

        public bool IsAlive => !_downed && _health > 0f;
        /// <summary>Corpse is playing Down and is not a target, bounty, or living threat.</summary>
        public bool IsDowned => _downed;
        /// <summary>Living fauna only. Downed corpses are not pickable or AI targets.</summary>
        public bool IsTargetable => IsAlive;
        public bool IsAggro => _aggro && IsAlive;
        public bool IsRaiding => _raiding && IsAlive;
        public float Health01 => maxHealth > 0f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public FaunaKind Kind { get; private set; } = FaunaKind.Stalker;
        /// <summary>English role noun. Stays English: Laya's mob prompt reads it. Show <see cref="RoleLabelShown"/>.</summary>
        public string RoleLabel => string.IsNullOrEmpty(_roleNoun) ? Kind.ToString() : _roleNoun;

        /// <summary><see cref="RoleLabel"/> in the player's language, for on-screen text.</summary>
        public string RoleLabelShown => Shown(RoleLabel);

        /// <summary>
        /// Display copy of the English role words held in _roleNoun / _roleVerb, which stay English
        /// because they also feed the Laya mob prompt.
        /// </summary>
        private static string Shown(string role)
        {
            if (string.IsNullOrEmpty(role)) return role;
            if (role.StartsWith("ALPHA ", System.StringComparison.Ordinal))
                return Loc.F("ALPHA {0}", Shown(role.Substring(6)));
            return role switch
            {
                "MITE" => Loc.S("MITE"),
                "MITE STEAL" => Loc.S("MITE STEAL"),
                "LEECH" => Loc.S("LEECH"),
                "LEECH DRAIN" => Loc.S("LEECH DRAIN"),
                "WISP" => Loc.S("WISP"),
                "WISP DRAIN" => Loc.S("WISP DRAIN"),
                "TICK" => Loc.S("TICK"),
                "TICK STEAL" => Loc.S("TICK STEAL"),
                "CREEPER" => Loc.S("CREEPER"),
                "CREEP STEAL" => Loc.S("CREEP STEAL"),
                "HOPPER" => Loc.S("HOPPER"),
                "RAID" => Loc.S("RAID"),
                "JUNK" => Loc.S("JUNK"),
                "AGGRO" => Loc.S("AGGRO"),
                "ROCK MITE" => Loc.S("ROCK MITE"),
                "ORE STEAL" => Loc.S("ORE STEAL"),
                "FISSURE LEECH" => Loc.S("FISSURE LEECH"),
                "FISSURE DRAIN" => Loc.S("FISSURE DRAIN"),
                "DUST WISP" => Loc.S("DUST WISP"),
                "DUST DRAIN" => Loc.S("DUST DRAIN"),
                "ICE WISP" => Loc.S("ICE WISP"),
                "ICE DRAIN" => Loc.S("ICE DRAIN"),
                "ROCK TICK" => Loc.S("ROCK TICK"),
                "DUST TICK" => Loc.S("DUST TICK"),
                "CAMP STEAL" => Loc.S("CAMP STEAL"),
                "DUST CREEPER" => Loc.S("DUST CREEPER"),
                "FARM STEAL" => Loc.S("FARM STEAL"),
                "ICE CREEPER" => Loc.S("ICE CREEPER"),
                "ICE STEAL" => Loc.S("ICE STEAL"),
                "SOIL CREEPER" => Loc.S("SOIL CREEPER"),
                "DUST HOPPER" => Loc.S("DUST HOPPER"),
                "SHARD HOPPER" => Loc.S("SHARD HOPPER"),
                "ASH HOPPER" => Loc.S("ASH HOPPER"),
                _ => role
            };
        }

        public static bool IsCampusPest(FaunaKind kind) =>
            kind == FaunaKind.Mite || kind == FaunaKind.Leech ||
            kind == FaunaKind.Wisp || kind == FaunaKind.Tick ||
            kind == FaunaKind.Creeper || kind == FaunaKind.Hopper;

        public static bool IsJunk(FaunaKind kind) => kind == FaunaKind.JunkBot;

        public static bool UsesDefendCounter(FaunaKind kind) =>
            kind == FaunaKind.Mite || kind == FaunaKind.Tick || kind == FaunaKind.Creeper;

        private readonly DamageLedger _damage = new DamageLedger();

        /// <summary>Who should be paid if this creature died now. EditMode reads the ledger.</summary>
        internal SpecialistAgent KillPayeeForTests => _damage.Payee() as SpecialistAgent;

        /// <summary>Opportunistic combat from a hunting specialist (no bounty flag required).</summary>
        public void ApplyCombatDamage(float amount) => ApplyCombatDamage(amount, null);

        /// <summary>
        /// <paramref name="source"/> is the hero who landed this hit. A null source
        /// (turret, battery, orbital, status tick) does not take the kill from a hero.
        /// </summary>
        public void ApplyCombatDamage(float amount, SpecialistAgent source)
        {
            if (!IsAlive || amount <= 0f) return;
            _damage.Note(source, amount);
            _health -= amount;
            _lastCombatTime = Time.time;
            // Called every frame while a mech fights; one strike sound per swing-length is plenty.
            if (Time.time >= _nextHitSfxAt)
            {
                _nextHitSfxAt = Time.time + HitSfxInterval;
                DemoAudio.PlayRobotHit(transform.position);
            }
            transform.localScale = _baseScale * (1f + Mathf.Sin(Time.time * 18f) * 0.08f);
            if (_health <= 0f)
                Die();
        }

        private bool _noReward;
        private readonly StatusEffects _statuses = new StatusEffects();

        /// <summary>Timed conditions: poison, burn, slow, stun, weaken (Majesty 2 perks).</summary>
        public StatusEffects Statuses => _statuses;

        /// <summary>Stunned (EMP Snare, stun strikes): frozen in place, no bites, no raids.</summary>
        public bool IsStunned => _statuses.Stunned;

        public bool ApplyStatus(StatusKind kind, float magnitude, float duration, float period = 0f)
        {
            if (!IsAlive) return false;
            bool landed = _statuses.Apply(kind, magnitude, duration, period);
            if (landed && kind == StatusKind.Stun)
            {
                _aggro = false;
                _raiding = false;
            }
            ApplyFrenzyScale();
            return landed;
        }

        public void Stun(float seconds) => ApplyStatus(StatusKind.Stun, 1f, seconds);

        private ITauntTarget _taunter;
        private float _tauntUntil;

        /// <summary>Forced to attack <paramref name="by"/> for a while (Majesty 2 taunt).</summary>
        public bool IsTaunted => _taunter != null && Time.time < _tauntUntil;

        public void Taunt(ITauntTarget by, float seconds)
        {
            if (!IsAlive || by == null || seconds <= 0f) return;
            _taunter = by;
            _tauntUntil = Mathf.Max(_tauntUntil, Time.time + seconds);
            _aggro = true;
            _raiding = false;
        }

        /// <summary>Chase and bite the taunter, ignoring raids and other prey. False when not taunted.</summary>
        private bool TickTaunted(float dt)
        {
            if (_taunter == null) return false;
            if (Time.time >= _tauntUntil || !_taunter.TauntAlive)
            {
                _taunter = null;
                return false;
            }

            _aggro = true;
            _raiding = false;
            _threat?.Report(_sourceId, aggroPressure);
            Vector3 dest = _taunter.TauntPosition;
            dest.y = transform.position.y;
            if (Vector3.Distance(Flat(transform.position), Flat(dest)) > biteRange)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.15f * dt);
                return true;
            }

            _taunter.TakeTauntBite(biteDamagePerSecond * dt);
            if (_taunter is SpecialistAgent robot) TryAfflict(robot);
            if (_clips == null) _clips = GetComponentInChildren<UnitClipPlayer>();
            if (_clips != null) _clips.NotifyStrike();
            return true;
        }

        private readonly AfflictionClock _afflictClock = new AfflictionClock();
        private static readonly List<FaunaAffliction> AfflictBuffer = new List<FaunaAffliction>(2);

        /// <summary>
        /// A landed bite may put this creature's affliction on the robot (and robots around it,
        /// for area ones). Each affliction has its own cooldown per creature.
        /// </summary>
        private void TryAfflict(SpecialistAgent bitten)
        {
            var tuning = _loop != null ? _loop.FaunaAfflictions : null;
            if (tuning == null || bitten == null || IsStunned) return;
            tuning.For(Kind, IsElite, AfflictBuffer);
            float now = Time.time;
            for (int i = 0; i < AfflictBuffer.Count; i++)
            {
                var a = AfflictBuffer[i];
                if (!_afflictClock.Ready(a, now)) continue;
                bool any = bitten.Afflict(a);
                if (a.aoeRadius > 0f && _loop != null)
                {
                    var all = _loop.Agents;
                    for (int k = 0; k < all.Count; k++)
                    {
                        var r = all[k];
                        if (r == null || r == bitten || r.IsUntargetable) continue;
                        if (Vector3.Distance(Flat(r.transform.position), Flat(bitten.transform.position)) > a.aoeRadius) continue;
                        any |= r.Afflict(a);
                    }
                }
                if (any) _afflictClock.Used(a, now);
            }
        }

        /// <summary>
        /// Damage from an orbital strike. A kill from orbit pays no hero bounty (Majesty: the
        /// ruler's spells earn heroes nothing); a survivor finished by a hero still pays.
        /// </summary>
        public void ApplyOrbitalDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            if (_health - amount <= 0f) _noReward = true;
            ApplyCombatDamage(amount);
        }

        /// <summary>Instant kill when a ClearThreat job clears the owning lair.</summary>
        public void ApplyClearThreatKill()
        {
            if (!IsAlive) return;
            Die();
        }

        private GameLoop _loop;

        // Simulation rolls draw from the world stream. Fauna built without a game loop (tests) has none.
        private float SimRange(float min, float max) =>
            _loop != null ? _loop.Rng.Range(min, max) : Random.Range(min, max);

        private Vector2 SimCircle() =>
            _loop != null ? _loop.Rng.InsideUnitCircle() : Random.insideUnitCircle;

        private float _stealTimer;
        private bool _raiding;
        private bool _preferMines;
        private bool _preferFarms;
        private bool _retreating;
        private float _retreatTimer;
        private string _roleNoun;
        private string _roleVerb;
        private float _lastCombatTime;
        private float _baseMoveSpeed;
        private float _baseBite;
        private bool _frenzy;

        // Audio pacing. Aggro and combat damage are re-evaluated every frame, so the sounds are
        // edge-triggered and throttled per stalker (DemoAudio also limits them globally).
        private const float GrowlCooldown = 7f;
        private const float HitSfxInterval = 0.45f;
        private bool _wasAggro;
        private float _nextGrowlAt;
        private float _nextHitSfxAt;
        private Vector3 _faceDir;

        // Optional local Laya stance (see Docs/LAYA_LOCAL_AI.md). Role = scripted behaviour.
        private const float LayaAskInterval = 2f;
        private MobTactic _tactic = MobTactic.Role;
        private float _layaTimer;
        private LayaTicket _layaTicket;
        private List<LayaOption> _layaOptions;
        private readonly List<MobTactic> _layaTactics = new List<MobTactic>(3);

        public MobTactic Tactic => _tactic;

        public void Initialize(ThreatPressure threat, FlagManager flags, Vector3 home, GameLoop loop = null)
        {
            _threat = threat;
            _flags = flags;
            _loop = loop;
            _home = home;
            _sourceId = _nextSourceId++;
            _health = maxHealth;
            _baseMoveSpeed = moveSpeed;
            _baseBite = biteDamagePerSecond;
            _baseScale = transform.localScale;
            transform.position = home;
            ColonyVisualUtility.SnapToGround(gameObject);
            _home = transform.position;
            _yBase = transform.position.y;
            PickWanderTarget();
            EnsureVisual();
            gameObject.name = "DustStalker";
        }

        /// <summary>Boss-grade raider from the kingdom spawn table (Majesty 2 attackers).</summary>
        public bool IsElite { get; private set; }

        /// <summary>Kill purse / XP multiplier (elites pay more).</summary>
        public float RewardMultiplier { get; private set; } = 1f;

        /// <summary>Times <see cref="GameLoop.OnFaunaKilled"/> was invoked. Stays 1 after the corpse delay.</summary>
        internal int KillCreditsIssued { get; private set; }

        internal float LastKillRewardMul { get; private set; }
        internal float DownSecondsLeft => _downHold;
        internal bool CorpseReleased => _corpseReleased;

        /// <summary>Promote to an elite. Call after <see cref="SetKind"/> and <see cref="ApplyBodyTune"/>.</summary>
        public void MakeElite(float healthMul, float biteMul, float scaleMul, float rewardMul)
        {
            if (IsElite) return;
            IsElite = true;
            RewardMultiplier = Mathf.Max(1f, rewardMul);
            maxHealth *= Mathf.Max(1f, healthMul);
            _health = maxHealth;
            float bite = _baseBite > 0.01f ? _baseBite : biteDamagePerSecond;
            _baseBite = bite * Mathf.Max(1f, biteMul);
            aggroPressure = Mathf.Clamp01(aggroPressure * 1.3f);
            transform.localScale *= Mathf.Max(0.5f, scaleMul);
            _baseScale = transform.localScale;
            _roleNoun = "ALPHA " + RoleLabel.ToUpperInvariant();
            gameObject.name += "_Alpha";
            if (_label != null) _label.text = Shown(_roleNoun);
            ApplyFrenzyScale();
        }

        /// <summary>Retarget this agent as campus fauna after Initialize. Stalker is the default.</summary>
        public void SetKind(FaunaKind kind)
        {
            Kind = kind;
            switch (kind)
            {
                case FaunaKind.Mite:
                    gameObject.name = "RegolithMite";
                    stalkerColor = UnitPlaceholderFactory.MiteTint;
                    maxHealth = 16f;
                    _health = maxHealth;
                    moveSpeed = 1.7f;
                    wanderRadius = 7f;
                    aggroPressure = 0.32f;
                    idlePressure = 0.05f;
                    defeatLinkRadius = 5f;
                    biteDamagePerSecond = 0.06f;
                    _roleNoun = "MITE";
                    _roleVerb = "MITE STEAL";
                    break;
                case FaunaKind.Leech:
                    gameObject.name = "WattLeech";
                    stalkerColor = UnitPlaceholderFactory.LeechTint;
                    maxHealth = 18f;
                    _health = maxHealth;
                    moveSpeed = 1.15f;
                    wanderRadius = 8f;
                    aggroPressure = 0.40f;
                    idlePressure = 0.06f;
                    defeatLinkRadius = 5f;
                    biteDamagePerSecond = 0.04f;
                    _roleNoun = "LEECH";
                    _roleVerb = "LEECH DRAIN";
                    break;
                case FaunaKind.Wisp:
                    gameObject.name = "IceWisp";
                    stalkerColor = UnitPlaceholderFactory.WispTint;
                    maxHealth = 14f;
                    _health = maxHealth;
                    moveSpeed = 1.4f;
                    wanderRadius = 10f;
                    aggroPressure = 0.36f;
                    idlePressure = 0.07f;
                    defeatLinkRadius = 5.5f;
                    biteDamagePerSecond = 0.03f;
                    bobAmp = 0.22f;
                    bobSpeed = 4.2f;
                    _roleNoun = "WISP";
                    _roleVerb = "WISP DRAIN";
                    break;
                case FaunaKind.Tick:
                    gameObject.name = "RockTick";
                    stalkerColor = UnitPlaceholderFactory.TickTint;
                    maxHealth = 12f;
                    _health = maxHealth;
                    moveSpeed = 1.95f;
                    wanderRadius = 6f;
                    aggroPressure = 0.28f;
                    idlePressure = 0.05f;
                    defeatLinkRadius = 4.5f;
                    biteDamagePerSecond = 0.05f;
                    _preferMines = true;
                    _roleNoun = "TICK";
                    _roleVerb = "TICK STEAL";
                    break;
                case FaunaKind.Creeper:
                    gameObject.name = "SoilCreeper";
                    stalkerColor = UnitPlaceholderFactory.CreeperTint;
                    maxHealth = 22f;
                    _health = maxHealth;
                    moveSpeed = 1.05f;
                    wanderRadius = 6f;
                    aggroPressure = 0.30f;
                    idlePressure = 0.05f;
                    defeatLinkRadius = 5.2f;
                    biteDamagePerSecond = 0.05f;
                    _preferFarms = true;
                    _roleNoun = "CREEPER";
                    _roleVerb = "CREEP STEAL";
                    break;
                case FaunaKind.Hopper:
                    gameObject.name = "AshHopper";
                    stalkerColor = UnitPlaceholderFactory.HopperTint;
                    maxHealth = 15f;
                    _health = maxHealth;
                    moveSpeed = 2.05f;
                    wanderRadius = 9f;
                    aggroPressure = 0.38f;
                    idlePressure = 0.06f;
                    defeatLinkRadius = 5f;
                    biteDamagePerSecond = 0.07f;
                    bobAmp = 0.18f;
                    bobSpeed = 5.1f;
                    _roleNoun = "HOPPER";
                    _roleVerb = "RAID";
                    break;
                case FaunaKind.JunkBot:
                    gameObject.name = "JunkBot";
                    stalkerColor = UnitPlaceholderFactory.JunkTint;
                    maxHealth = 10f;
                    _health = maxHealth;
                    moveSpeed = 1.85f;
                    wanderRadius = 6f;
                    aggroPressure = 0.22f;
                    idlePressure = 0.04f;
                    aggroRange = 14f;
                    defeatLinkRadius = 5f;
                    biteDamagePerSecond = OverseerRules.JunkBotBiteDps;
                    biteRange = 2.6f;
                    bobAmp = 0.10f;
                    bobSpeed = 4.4f;
                    _roleNoun = "JUNK";
                    _roleVerb = "JUNK";
                    break;
                default:
                    gameObject.name = "DustStalker";
                    _roleNoun = "AGGRO";
                    _roleVerb = "AGGRO";
                    break;
            }
            // Leg count and gait follow the kind, which is only known here — Initialize ran as a
            // default stalker, so the rig is rebuilt now that we know what this creature is.
            EnsureMotion();

            // Authored Blender scale lives on the visual child (AttachImportVisual).
            // Never flatten transform.localScale here — that squash was placeholder-only.
            _baseScale = transform.localScale;
            if (kind == FaunaKind.JunkBot && IndustrialArtDressing.HasArt(gameObject))
                IndustrialArtDressing.SetTintOverlay(gameObject, stalkerColor);
            else if (_rend != null && !IndustrialArtDressing.HasArt(gameObject))
                SetColor(_rend, stalkerColor);
            if (_label != null)
            {
                _label.transform.localPosition = Vector3.up * LabelHeight(kind);
                _label.color = LabelColor(kind);
            }
        }

        /// <summary>Continue restore. Call after <see cref="SetKind"/> / <see cref="ApplyBodyTune"/>.</summary>
        public void RestoreHealth01(float health01)
        {
            _health = Mathf.Clamp01(health01) * Mathf.Max(0.01f, maxHealth);
            if (_health <= 0f)
                _health = 0.01f;
        }

        /// <summary>EditMode: a swarm that must survive a long fight.</summary>
        internal void SetHealthForTests(float health)
        {
            maxHealth = Mathf.Max(1f, health);
            _health = health;
            _downed = false;
        }

        /// <summary>Body-native speed, aggro, and tints. Does not change SpecialistBrain.</summary>
        public void ApplyBodyTune(CelestialBodyProfile body)
        {
            if (body == null) return;
            moveSpeed *= Mathf.Clamp(body.FaunaSpeedScale, 0.5f, 1.6f);
            aggroRange *= Mathf.Clamp(body.FaunaAggroScale, 0.6f, 1.6f);
            aggroPressure = Mathf.Clamp01(aggroPressure * Mathf.Clamp(body.FaunaAggroScale, 0.6f, 1.5f));

            if (Kind == FaunaKind.Mite)
            {
                _preferMines = body.PreferMineMites;
                if (body.FaunaMiteTint.a > 0.05f)
                    stalkerColor = body.FaunaMiteTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Belt)
                {
                    gameObject.name = "RockMite";
                    _roleNoun = "ROCK MITE";
                    _roleVerb = "ORE STEAL";
                    if (_label != null) _label.color = new Color(0.92f, 0.72f, 0.42f);
                }
            }
            else if (Kind == FaunaKind.Leech)
            {
                if (body.FaunaLeechTint.a > 0.05f)
                    stalkerColor = body.FaunaLeechTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Europa)
                {
                    gameObject.name = "FissureLeech";
                    _roleNoun = "FISSURE LEECH";
                    _roleVerb = "FISSURE DRAIN";
                    if (_label != null) _label.color = new Color(0.55f, 0.95f, 1f);
                }
            }
            else if (Kind == FaunaKind.Wisp)
            {
                if (body.FaunaWispTint.a > 0.05f)
                    stalkerColor = body.FaunaWispTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Mars)
                {
                    gameObject.name = "DustWisp";
                    stalkerColor = body.FaunaWispTint.a > 0.05f
                        ? body.FaunaWispTint
                        : new Color(0.82f, 0.52f, 0.28f);
                    _roleNoun = "DUST WISP";
                    _roleVerb = "DUST DRAIN";
                    if (_label != null) _label.color = new Color(1f, 0.72f, 0.42f);
                }
                else if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Europa)
                {
                    gameObject.name = "IceWisp";
                    _roleNoun = "ICE WISP";
                    _roleVerb = "ICE DRAIN";
                    if (_label != null) _label.color = new Color(0.65f, 0.95f, 1f);
                }
            }
            else if (Kind == FaunaKind.Tick)
            {
                _preferMines = true;
                if (body.FaunaTickTint.a > 0.05f)
                    stalkerColor = body.FaunaTickTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Belt)
                {
                    gameObject.name = "RockTick";
                    _roleNoun = "ROCK TICK";
                    _roleVerb = "ORE STEAL";
                    if (_label != null) _label.color = new Color(0.88f, 0.68f, 0.38f);
                }
                else if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Luna || body.Authored(WorldAspect.Fauna) == CelestialBodyId.Earth)
                {
                    gameObject.name = "DustTick";
                    _roleNoun = "DUST TICK";
                    _roleVerb = "CAMP STEAL";
                    if (_label != null) _label.color = new Color(0.85f, 0.62f, 0.42f);
                }
            }
            else if (Kind == FaunaKind.Creeper)
            {
                _preferFarms = true;
                if (body.FaunaCreeperTint.a > 0.05f)
                    stalkerColor = body.FaunaCreeperTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Mars)
                {
                    gameObject.name = "DustCreeper";
                    _roleNoun = "DUST CREEPER";
                    _roleVerb = "FARM STEAL";
                    if (_label != null) _label.color = new Color(1f, 0.62f, 0.32f);
                }
                else if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Europa)
                {
                    gameObject.name = "IceCreeper";
                    _roleNoun = "ICE CREEPER";
                    _roleVerb = "ICE STEAL";
                    if (_label != null) _label.color = new Color(0.72f, 0.92f, 0.95f);
                }
                else
                {
                    gameObject.name = "SoilCreeper";
                    _roleNoun = "SOIL CREEPER";
                    _roleVerb = "FARM STEAL";
                    if (_label != null) _label.color = new Color(0.62f, 0.82f, 0.32f);
                }
            }
            else if (Kind == FaunaKind.JunkBot)
            {
                stalkerColor = UnitPlaceholderFactory.JunkTint;
                if (_label != null) _label.color = new Color(0.78f, 0.62f, 0.38f);
            }
            else if (Kind == FaunaKind.Hopper)
            {
                if (body.FaunaHopperTint.a > 0.05f)
                    stalkerColor = body.FaunaHopperTint;
                if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Mars)
                {
                    gameObject.name = "DustHopper";
                    _roleNoun = "DUST HOPPER";
                    _roleVerb = "RAID";
                    if (_label != null) _label.color = new Color(1f, 0.68f, 0.38f);
                }
                else if (body.Authored(WorldAspect.Fauna) == CelestialBodyId.Belt)
                {
                    gameObject.name = "ShardHopper";
                    _roleNoun = "SHARD HOPPER";
                    _roleVerb = "RAID";
                    if (_label != null) _label.color = new Color(0.82f, 0.78f, 0.62f);
                }
                else
                {
                    gameObject.name = "AshHopper";
                    _roleNoun = "ASH HOPPER";
                    _roleVerb = "RAID";
                    if (_label != null) _label.color = new Color(0.85f, 0.82f, 0.72f);
                }
            }

            if (_rend != null && !IndustrialArtDressing.HasArt(gameObject))
                SetColor(_rend, stalkerColor);
            _baseMoveSpeed = moveSpeed;
            _baseBite = biteDamagePerSecond;
            ApplyFrenzyScale();
        }

        public void SetFrenzy(bool on)
        {
            _frenzy = on;
            ApplyFrenzyScale();
        }

        private void ApplyFrenzyScale()
        {
            float speed = _baseMoveSpeed > 0.01f ? _baseMoveSpeed : moveSpeed;
            float bite = _baseBite > 0.01f ? _baseBite : biteDamagePerSecond;
            moveSpeed = speed * (_frenzy ? OverseerRules.FrenzySpeed : 1f) * _statuses.SpeedMul;
            biteDamagePerSecond = bite * (_frenzy ? OverseerRules.FrenzyBite : 1f) * _statuses.OutgoingMul;
        }

        /// <summary>The mound broke. Stragglers leave without a kill bounty.</summary>
        public void ScatterFromDen()
        {
            if (!IsAlive) return;
            _noReward = true;
            _aggro = false;
            _raiding = false;
            if (_threat == null)
                DespawnQuiet();
            else
                BeginRetreat();
        }

        public bool IsRetreating => _retreating;

        /// <summary>Scatter after dens go quiet. Despawns off-campus without a death burst.</summary>
        public void BeginRetreat()
        {
            if (_retreating || !IsAlive) return;
            _retreating = true;
            _aggro = false;
            _raiding = false;
            Vector3 away = transform.position - ColonyLayout.CampusOrigin;
            away.y = 0f;
            if (away.sqrMagnitude < 1f) away = Vector3.forward;
            _wanderTarget = transform.position + away.normalized * 48f;
            _retreatTimer = 11f;
            _threat?.Clear(_sourceId);
        }

        private void Update()
        {
            // In play the game loop runs this animal on the fixed step (SimTick) and only the
            // dressing runs per frame. With no loop driving it (tests) everything runs here.
            if (_loop == null || !_loop.DrivesAgentSim)
            {
                Tick(Time.deltaTime);
                return;
            }
            if (!_downed && IsAlive && _threat != null)
                TickPresentation(Time.deltaTime);
        }

        // Where this animal is on the fixed step, and where it is drawn between steps.
        private SimPose _pose;
        private bool _inSimStep;

        /// <summary>One fixed simulation step, run from the game loop.</summary>
        public void SimTick(float dt)
        {
            Vector3 before = transform.position;
            _inSimStep = true;
            try
            {
                Tick(dt);
            }
            finally
            {
                _inSimStep = false;
            }
            if (this != null) _pose.Stepped(transform, before);
        }

        /// <summary>Before a frame's commands and steps: stand on the simulated position.</summary>
        public void SimBegin() => _pose.Begin(transform);

        /// <summary>After a frame's steps: draw this animal part-way through its last step.</summary>
        public void SimPresent(float alpha) => _pose.Present(transform, alpha);

        /// <summary>One simulation step. EditMode tests advance the corpse timer without waiting on the player loop.</summary>
        internal void Tick(float dt)
        {
            if (_downed)
            {
                TickDowned(dt);
                return;
            }

            if (!IsAlive || _threat == null) return;
            if (_statuses.Count > 0)
            {
                float dh = _statuses.Tick(dt);
                if (dh < 0f) ApplyCombatDamage(-dh);
                else if (dh > 0f) _health = Mathf.Min(maxHealth, _health + dh);
                if (!IsAlive) return;
                ApplyFrenzyScale();
            }
            if (IsStunned)
            {
                _threat.Report(_sourceId, idlePressure);
                TickPresentation(dt);
                return;
            }
            if (!_retreating && TickTaunted(dt))
            {
                TickDefeat(dt);
                TickPresentation(dt);
                return;
            }
            if (_retreating)
            {
                TickRetreat(dt);
                TickPresentation(dt);
                return;
            }
            if (TickRole(dt))
            {
                TickDefeat(dt);
                TickPresentation(dt);
                return;
            }
            TickWander(dt);
            TickAggroAndPressure();
            TickBite(dt);
            TickDefeat(dt);
            TickPresentation(dt);
        }

        private bool TickRole(float dt)
        {
            _raiding = false;
            if (_loop != null && _loop.InFaunaGrace)
                return false;
            TickLaya(dt);
            if (_tactic == MobTactic.Prowl)
                return false;
            if (TickAmbushCollector(dt))
                return true;
            if (_tactic == MobTactic.Ambush)
                return false;
            switch (Kind)
            {
                case FaunaKind.Mite:
                case FaunaKind.Tick:
                case FaunaKind.Creeper:
                    return TickRaidExtractor(dt);
                case FaunaKind.Leech:
                case FaunaKind.Wisp:
                    return TickRaidPower(dt);
                case FaunaKind.Hopper:
                    return TickRaidHabitat(dt);
                case FaunaKind.JunkBot:
                    return TickJunkHarass(dt);
                default: return TickRaidVillage(dt);
            }
        }

        /// <summary>
        /// Polls the Laya stance answer and asks again every <see cref="LayaAskInterval"/> seconds.
        /// Without a bridge (the default) the stance stays <see cref="MobTactic.Role"/>.
        /// </summary>
        private void TickLaya(float dt)
        {
            var bridge = LayaBridge.Instance;
            if (bridge == null)
            {
                _tactic = MobTactic.Role;
                return;
            }

            if (_layaTicket != null && _layaTicket.Done)
            {
                _tactic = LayaMobPolicy.Resolve(_layaOptions, _layaTactics, _layaTicket.Answer, bridge.minProbability);
                _layaTicket = null;
            }

            _layaTimer -= dt;
            if (_layaTimer > 0f || _layaTicket != null || !bridge.CanAsk) return;
            _layaTimer = LayaAskInterval * Random.Range(0.8f, 1.2f);

            var state = new LayaMobPolicy.MobState
            {
                Kind = RoleLabel,
                RaidTarget = RaidTargetNoun(),
                Health01 = Health01,
                DistanceToCampus = Vector3.Distance(Flat(transform.position), Flat(ColonyLayout.CampusOrigin)),
                Frenzy = _frenzy,
                CollectorNearby = CollectorInAmbushRange(),
                RaidTargetNearby = RaidTargetInReach(),
                RecentlyHit = Time.time - _lastCombatTime < 3f
            };
            _layaOptions = LayaMobPolicy.BuildOptions(state, _layaTactics);
            _layaTicket = bridge.Ask(LayaProtocol.BuildChoiceRequest(
                LayaMobPolicy.BuildState(state), LayaMobPolicy.Instructions, _layaOptions));
        }

        private string RaidTargetNoun() => Kind switch
        {
            FaunaKind.Mite or FaunaKind.Tick or FaunaKind.Creeper => "mining camp",
            FaunaKind.Leech or FaunaKind.Wisp => "power node",
            FaunaKind.Hopper => "habitat",
            FaunaKind.JunkBot => "colony robot",
            _ => "charging station"
        };

        private bool RaidTargetInReach()
        {
            var v = _loop != null ? _loop.Village : null;
            if (v == null) return false;
            Vector3 p = transform.position;
            return Kind switch
            {
                FaunaKind.Mite or FaunaKind.Tick or FaunaKind.Creeper => v.NearestExtractor(p, 42f) != null,
                FaunaKind.Leech or FaunaKind.Wisp => v.NearestPower(p, 42f) != null,
                FaunaKind.Hopper => v.NearestByCategory(p, 42f, BuildingCategory.Habitat) != null ||
                                    v.NearestVillageHab(p, 42f) != null,
                FaunaKind.JunkBot => true,
                _ => v.NearestVillageHab(p, 36f) != null
            };
        }

        private bool CollectorInAmbushRange()
        {
            var director = _loop != null && _loop.Village != null ? _loop.Village.Collectors : null;
            if (director == null) return false;
            var list = director.Collectors;
            Vector3 me = Flat(transform.position);
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c != null && c.IsTravelling &&
                    Vector3.Distance(me, Flat(c.transform.position)) < MajestyEconomy.CollectorAmbushRange)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Tax collectors are soft targets on the road between buildings. Any mob that sees one
        /// travelling nearby goes after it; a collector resting at a chest is left alone.
        /// </summary>
        private bool TickAmbushCollector(float dt)
        {
            var director = _loop != null && _loop.Village != null ? _loop.Village.Collectors : null;
            if (director == null) return false;
            var list = director.Collectors;
            Vector3 me = Flat(transform.position);
            LevyCollector prey = null;
            float best = MajestyEconomy.CollectorAmbushRange;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || !c.IsTravelling) continue;
                float d = Vector3.Distance(me, Flat(c.transform.position));
                if (d < best)
                {
                    best = d;
                    prey = c;
                }
            }
            if (prey == null) return false;

            _aggro = true;
            _raiding = false;
            _threat?.Report(_sourceId, aggroPressure);
            Vector3 dest = prey.transform.position;
            dest.y = transform.position.y;
            if (best > biteRange)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.1f * dt);
                return true;
            }
            prey.TakeHit(biteDamagePerSecond * dt, hostile: true, attacker: FaunaNames.Display(Kind));
            if (_clips == null) _clips = GetComponentInChildren<UnitClipPlayer>();
            if (_clips != null) _clips.NotifyStrike();
            return true;
        }

        /// <summary>
        /// Scrapyard ghost: chase nearby mechs, nibble, steal a little MET.
        /// Never siphons PWR, never collapses housing.
        /// </summary>
        private bool TickJunkHarass(float dt)
        {
            if (_loop == null) return false;

            var downed = NearestDownedLevyCourier(22f);
            if (downed != null)
                return ChaseAndStealDownedLevy(dt, downed);

            var prey = NearestLivingMech(22f);
            if (prey != null)
                return ChaseAndNibbleMech(dt, prey);

            var hab = _loop.Village != null
                ? _loop.Village.NearestStaleLevyHab(transform.position, 28f)
                : null;
            if (hab == null) return false;
            return ChaseAndStealHabPurse(dt, hab);
        }

        private bool ChaseAndNibbleMech(float dt, SpecialistAgent prey)
        {
            Vector3 dest = prey.transform.position;
            dest.y = transform.position.y;
            float dist = Vector3.Distance(Flat(transform.position), Flat(dest));
            _aggro = true;
            _raiding = false;
            _threat?.Report(_sourceId, aggroPressure);
            if (dist > biteRange)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.15f * dt);
                return true;
            }

            prey.ApplyDamage(biteDamagePerSecond * dt);
            TryAfflict(prey);
            _stealTimer += dt;
            if (_stealTimer >= OverseerRules.JunkBotStealSeconds)
            {
                _stealTimer = 0f;
                int levy = prey.StealLevyCarry(OverseerRules.JunkBotStealMet);
                int stole = levy > 0 ? levy : prey.StealCredits(OverseerRules.JunkBotStealMet);
                if (stole <= 0)
                    _loop.Resources?.SpendUpTo(ResourceId.Metals, OverseerRules.JunkBotStealMet);
            }
            return true;
        }

        private bool ChaseAndStealDownedLevy(float dt, SpecialistAgent prey)
        {
            Vector3 dest = prey.transform.position;
            dest.y = transform.position.y;
            float dist = Vector3.Distance(Flat(transform.position), Flat(dest));
            _aggro = true;
            _raiding = false;
            _threat?.Report(_sourceId, aggroPressure);
            if (dist > biteRange)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.15f * dt);
                return true;
            }

            int stole = prey.StealLevyCarry(prey.LevyCarry);
            if (stole > 0)
                _loop.NoteLevyStolen(
                    stole, prey.transform.position, fromHab: false,
                    FaunaNames.Display(Kind), LevyLossCause.Mugged);
            return true;
        }

        private bool ChaseAndStealHabPurse(float dt, ColonyStructure hab)
        {
            Vector3 dest = hab.WorldPosition;
            dest.y = transform.position.y;
            float dist = Vector3.Distance(Flat(transform.position), Flat(dest));
            _aggro = true;
            _raiding = false;
            _threat?.Report(_sourceId, aggroPressure);
            if (dist > 2.4f)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.15f * dt);
                return true;
            }

            TryStealStaleHab(hab);
            return true;
        }

        private SpecialistAgent NearestDownedLevyCourier(float range)
        {
            var agents = _loop != null ? _loop.Agents : null;
            if (agents == null) return null;
            SpecialistAgent best = null;
            float bestD = range;
            Vector3 me = Flat(transform.position);
            for (int i = 0; i < agents.Count; i++)
            {
                var a = agents[i];
                if (a == null || !a.IsIncapacitated || a.LevyCarry <= 0) continue;
                float d = Vector3.Distance(me, Flat(a.transform.position));
                if (d < bestD)
                {
                    bestD = d;
                    best = a;
                }
            }

            return best;
        }

        private void TryStealStaleHab(ColonyStructure hab)
        {
            if (hab == null || !hab.LevyStale || hab.LevyPurse <= 0) return;
            int stole = hab.StealLevy(hab.LevyPurse);
            if (stole > 0)
                _loop.NoteLevyStolen(stole, hab.WorldPosition, fromHab: true);
        }

        private SpecialistAgent NearestLivingMech(float range)
        {
            var agents = _loop != null ? _loop.Agents : null;
            if (agents == null) return null;
            SpecialistAgent best = null;
            float bestD = range;
            Vector3 me = Flat(transform.position);
            for (int i = 0; i < agents.Count; i++)
            {
                var a = agents[i];
                if (a == null || a.IsUntargetable || !a.IsAlive) continue;
                float d = Vector3.Distance(me, Flat(a.transform.position));
                if (d < bestD)
                {
                    bestD = d;
                    best = a;
                }
            }
            return best;
        }

        /// <summary>Village HABs are the outer ring — raid those before the main campus.</summary>
        private bool TickRaidVillage(float dt)
        {
            if (_loop?.Village == null) return false;
            var hab = _loop.Village.NearestVillageHab(transform.position, 36f);
            if (hab == null || !hab.IsAlive) return false;

            Vector3 dest = hab.WorldPosition;
            dest.y = transform.position.y;
            float dist = Vector3.Distance(Flat(transform.position), Flat(dest));

            if (ShouldAbortRaid())
                return false;

            _aggro = true;
            _threat?.Report(_sourceId, aggroPressure);
            if (dist > 2.4f)
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.15f * dt);
                return true;
            }

            TryStealStaleHab(hab);
            hab.ApplyRaidDamage(7f * dt);
            _raiding = true;
            return true;
        }

        private bool TickRaidExtractor(float dt)
        {
            if (_loop?.Village == null) return false;
            ColonyStructure camp = null;
            if (_preferFarms)
                camp = _loop.Village.NearestByCategory(transform.position, 42f, BuildingCategory.Farm);
            if (camp == null && _preferMines)
                camp = _loop.Village.NearestByCategory(
                    transform.position, 42f, BuildingCategory.Mine, BuildingCategory.Mining);
            if (camp == null)
                camp = _loop.Village.NearestExtractor(transform.position, 42f);
            if (camp == null || !camp.IsAlive) return false;
            return TickRaidStructure(dt, camp, StealFromCamp, collapse: false);
        }

        private bool TickRaidHabitat(float dt)
        {
            if (_loop?.Village == null) return false;
            var hab = _loop.Village.NearestByCategory(transform.position, 42f, BuildingCategory.Habitat);
            if (hab == null || !hab.IsAlive)
                hab = _loop.Village.NearestVillageHab(transform.position, 42f);
            if (hab == null || !hab.IsAlive) return false;
            return TickRaidStructure(dt, hab, StealLifeSupport, collapse: true);
        }

        private void TickRetreat(float dt)
        {
            Vector3 dest = _wanderTarget;
            dest.y = transform.position.y;
            transform.position = MoveFlatToward(dest, moveSpeed * 1.45f * dt);
            _retreatTimer -= dt;
            if (_retreatTimer <= 0f ||
                Vector3.Distance(Flat(transform.position), Flat(_wanderTarget)) < 1.2f)
                DespawnQuiet();
        }

        private bool TickRaidPower(float dt)
        {
            if (_loop?.Village == null) return false;
            var node = _loop.Village.NearestPower(transform.position, 42f);
            if (node == null || !node.IsAlive) return false;
            return TickRaidStructure(dt, node, DrainPower, collapse: false);
        }

        /// <summary>
        /// Latch onto a module. Hoppers/stalkers collapse housing; leeches/wisps/mites steal
        /// without flattening the building (that read as friendly robots demolishing campus).
        /// </summary>
        private bool TickRaidStructure(
            float dt, ColonyStructure target, System.Action steal, bool collapse)
        {
            if (ShouldAbortRaid())
            {
                _raiding = false;
                return false;
            }

            Vector3 dest = target.WorldPosition;
            dest.y = transform.position.y;
            float dist = Vector3.Distance(Flat(transform.position), Flat(dest));

            _aggro = true;
            _raiding = true;
            _threat?.Report(_sourceId, aggroPressure);
            if (dist > RaidStandOff(target))
            {
                transform.position = MoveFlatToward(dest, moveSpeed * 1.2f * dt);
                return true;
            }

            if (target.IsResidential)
                TryStealStaleHab(target);

            if (collapse)
                target.ApplyRaidDamage(4f * dt);
            else if (target.Category == BuildingCategory.Power)
                target.NotePowerSiphon();

            _stealTimer += dt;
            if (_stealTimer >= 0.8f)
            {
                _stealTimer = 0f;
                steal?.Invoke();
            }
            return true;
        }

        /// <summary>
        /// How close to a building's centre a raider settles: on the wall, not inside it. Robots
        /// cannot walk into a footprint (its NavMesh is carved), so a pest 2.4 m from the centre of
        /// a 6 m farm or power node could not be struck: robots "hunted" it from outside while it
        /// stole for the rest of the world (autoplay, Earth and Luna).
        /// </summary>
        public static float RaidStandOff(BuildingCategory category) =>
            Mathf.Max(2.4f, ColonyLayout.FootprintMeters(category) * 0.5f + 0.3f);

        /// <summary>The same, and outside the NavMesh the building actually carves (its obstacle is sized from the model, which can overhang the footprint).</summary>
        private static float RaidStandOff(ColonyStructure target)
        {
            float standOff = RaidStandOff(target.Category);
            var obstacle = target.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obstacle != null && obstacle.enabled && obstacle.carving)
            {
                Vector3 size = Vector3.Scale(obstacle.size, target.transform.lossyScale);
                float half = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z)) * 0.5f;
                standOff = Mathf.Max(standOff, half + 0.5f);
            }
            return standOff;
        }

        private bool ShouldAbortRaid()
        {
            if (Health01 < OverseerRules.RaidAbortHealth) return true;
            return _lastCombatTime > 0.01f &&
                   Time.time - _lastCombatTime <= OverseerRules.RaidAbortDamageWindow;
        }

        private void StealFromCamp() => StealFromTill(4f);

        /// <summary>Watt leeches used to drain the grid; with no grid they nibble a till instead.</summary>
        private void DrainPower() => StealFromTill(4f);

        private void StealLifeSupport() => StealFromTill(6f);

        /// <summary>Gold waits in building tills for a collector — pests nibble it there.</summary>
        private void StealFromTill(float radius)
        {
            var till = _loop?.Village?.NearestTill(transform.position, radius);
            if (till == null) return;
            int stole = till.StealLevy(OverseerRules.JunkBotStealMet);
            if (stole > 0)
                _loop.NotifyLevyStolen(stole, till.DisplayName);
        }

        private void TickWander(float dt)
        {
            _wanderTimer -= dt;
            if (_wanderTimer <= 0f || Vector3.Distance(Flat(transform.position), Flat(_wanderTarget)) < 0.4f)
                PickWanderTarget();

            Vector3 target = _wanderTarget;
            // Slow, readable crawl; slightly faster when aggro (harassing).
            float speed = _aggro ? moveSpeed * 1.25f : moveSpeed;
            transform.position = MoveFlatToward(target, speed * dt);
        }

        private void TickAggroAndPressure()
        {
            _aggro = false;
            var specialists = FindObjectsByType<SpecialistAgent>();
            float aggroSq = aggroRange * aggroRange;
            Vector3 me = Flat(transform.position);

            for (int i = 0; i < specialists.Length; i++)
            {
                var s = specialists[i];
                if (s == null) continue;
                if ((Flat(s.transform.position) - me).sqrMagnitude <= aggroSq)
                {
                    _aggro = true;
                    break;
                }
            }

            // Optional: buildings also count as "prey" via Building root cubes — skip full system;
            // specialists alone are enough for the brain to feel danger.

            float pressure = _aggro ? aggroPressure : idlePressure;
            _threat.Report(_sourceId, pressure);
        }

        private void TickBite(float dt)
        {
            if (!_aggro) return;

            var specialists = FindObjectsByType<SpecialistAgent>();
            Vector3 me = Flat(transform.position);
            SpecialistAgent nearest = null;
            float best = biteRange * biteRange;

            for (int i = 0; i < specialists.Length; i++)
            {
                var s = specialists[i];
                if (s == null || s.IsUntargetable) continue;
                float sq = (Flat(s.transform.position) - me).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = s;
                }
            }

            if (nearest == null) return;

            // Crawl toward prey while biting.
            Vector3 prey = nearest.transform.position;
            prey.y = transform.position.y;
            transform.position = MoveFlatToward(prey, moveSpeed * 0.85f * dt);
            nearest.ApplyDamage(biteDamagePerSecond * dt);
            TryAfflict(nearest);
            if (_clips == null) _clips = GetComponentInChildren<UnitClipPlayer>();
            if (_clips != null) _clips.NotifyStrike();
        }

        private void TickDefeat(float dt)
        {
            if (_flags == null) return;

            // Nearby claimed/worked counter-flag damages this fauna.
            FlagType counter = UsesDefendCounter(Kind)
                ? FlagType.DefendArea
                : FlagType.ClearThreat;
            var list = _flags.Flags;
            Vector3 me = Flat(transform.position);
            float linkSq = defeatLinkRadius * defeatLinkRadius;
            bool beingCleared = false;

            for (int i = 0; i < list.Count; i++)
            {
                FlagHandle f = list[i];
                if (f == null || f.Data == null) continue;
                if (f.Data.flagType != counter) continue;
                if ((Flat(f.WorldPosition) - me).sqrMagnitude > linkSq) continue;

                // Claimed or any remaining work in range = player posted a clear job here.
                if (f.ClaimCount > 0 || _flags.GetWorkRemaining(f) < f.PostedWork - 0.05f)
                {
                    beingCleared = true;
                    break;
                }
            }

            if (!beingCleared) return;

            _health -= damagePerSecondWhileCleared * dt;
            _lastCombatTime = Time.time;
            // Hurt feedback
            transform.localScale = _baseScale * (1f + Mathf.Sin(Time.time * 18f) * 0.08f);

            if (_health <= 0f)
                Die();
        }

        private void TickPresentation(float dt)
        {
            // On the fixed step the dressing waits for Update, which runs it every frame.
            if (_inSimStep) return;
            FaceFlat(Vector3.zero);

            // Growl on the rising edge of aggro: the "it has seen you" cue, not a loop.
            if (_aggro && !_wasAggro && !_retreating && !IsJunk(Kind) && Time.time >= _nextGrowlAt)
            {
                _nextGrowlAt = Time.time + GrowlCooldown;
                DemoAudio.PlayStalkerAggro(transform.position);
            }
            _wasAggro = _aggro;

            // UnitMotion owns bob/hop/hover. Root Y bob here fought the gait and slid statues.
            if (GetComponent<UnitMotion>() == null)
            {
                Vector3 p = transform.position;
                p.y = _yBase + Mathf.Sin(Time.time * bobSpeed) * bobAmp;
                transform.position = p;
            }

            if (_label != null)
            {
                bool show = _aggro || _retreating || _raiding;
                _label.gameObject.SetActive(show);
                if (show)
                {
                    if (_retreating)
                        _label.text = Loc.S("SCATTER");
                    else if (Kind == FaunaKind.JunkBot)
                        _label.text = _roleVerb != null ? Shown(_roleVerb) : Loc.S("JUNK");
                    else if (IsCampusPest(Kind))
                        _label.text = _raiding
                            ? (_roleVerb != null ? Shown(_roleVerb) : Loc.S("RAID"))
                            : (_roleNoun != null ? Shown(_roleNoun) : Loc.S("PEST"));
                    else
                        _label.text = Loc.S("AGGRO");
                    if (Camera.main != null)
                    {
                        _label.transform.rotation = Quaternion.LookRotation(
                            _label.transform.position - Camera.main.transform.position);
                    }
                }
            }

            // Aggro = brighter overlay on placeholders only — authored art keeps hide/plate slots.
            if (_rend != null && !IndustrialArtDressing.HasArt(gameObject))
            {
                Color c = _aggro
                    ? Color.Lerp(stalkerColor, new Color(1f, 0.15f, 0.1f), 0.55f)
                    : stalkerColor;
                SetColor(_rend, c);
            }
        }

        private void Die()
        {
            if (_downed || _corpseReleased) return;
            // Dead immediately: no second kill, no targeting, no living-threat counts.
            // Rewards fire here, not when the corpse is finally destroyed.
            _downed = true;
            _health = 0f;
            _aggro = false;
            _raiding = false;
            _retreating = false;
            _taunter = null;
            _downHold = DownCorpseSeconds;
            _threat?.Clear(_sourceId);

            var cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                    cols[i].enabled = false;
            }

            if (_label != null)
                _label.gameObject.SetActive(false);

            if (_clips == null) _clips = GetComponentInChildren<UnitClipPlayer>(true);
            if (_clips != null) _clips.SetDowned(true);
            var motion = GetComponent<UnitMotion>();
            if (motion != null) motion.SetSuspended(true);

            DemoAudio.PlayStalkerDeath(transform.position);
            DemoVfx.DeathBurst(transform.position, stalkerColor);
            _loop?.ShakeCamera(0.22f, transform.position);
            string who = Kind switch
            {
                FaunaKind.Mite => string.IsNullOrEmpty(_roleNoun) ? "Regolith Mite" : _roleNoun,
                FaunaKind.Leech => string.IsNullOrEmpty(_roleNoun) ? "Watt Leech" : _roleNoun,
                FaunaKind.Wisp => string.IsNullOrEmpty(_roleNoun) ? "Ice Wisp" : _roleNoun,
                FaunaKind.Tick => string.IsNullOrEmpty(_roleNoun) ? "Rock Tick" : _roleNoun,
                FaunaKind.Creeper => string.IsNullOrEmpty(_roleNoun) ? "Soil Creeper" : _roleNoun,
                FaunaKind.Hopper => string.IsNullOrEmpty(_roleNoun) ? "Ash Hopper" : _roleNoun,
                FaunaKind.JunkBot => "Junk Bot",
                _ => "Dust Stalker"
            };
            float rewardMul = _noReward ? 0f : RewardMultiplier;
            KillCreditsIssued++;
            LastKillRewardMul = rewardMul;
            _loop?.OnFaunaKilled(Kind, transform.position, rewardMul, _damage.Payee() as SpecialistAgent);
            Debug.Log($"[Threat] {who} defeated — pressure contribution removed.");
        }

        private void TickDowned(float dt)
        {
            if (_corpseReleased || this == null) return;
            if (dt > 0f)
                _downHold -= dt;
            if (_downHold > 0f) return;
            ReleaseCorpse();
        }

        private void ReleaseCorpse()
        {
            if (_corpseReleased || this == null) return;
            _corpseReleased = true;
            // EditMode tests have no player loop to flush Destroy. Play mode keeps the
            // object through this frame so the Down pose is what the camera last saw.
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        /// <summary>Remove without a kill burst (Continue replace, quiet retreat).</summary>
        public void DespawnQuiet()
        {
            if (this == null) return;
            _corpseReleased = true;
            _threat?.Clear(_sourceId);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        private void OnDestroy()
        {
            _corpseReleased = true;
            _threat?.Clear(_sourceId);
        }

        private void PickWanderTarget()
        {
            _wanderTimer = wanderRetargetSeconds * SimRange(0.7f, 1.3f);
            var world = _loop != null ? _loop.World : null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 r = SimCircle() * wanderRadius;
                Vector3 candidate = _home + new Vector3(r.x, 0f, r.y);
                if (world == null || !world.IsOverWater(candidate, 1.0f))
                {
                    _wanderTarget = candidate;
                    return;
                }
            }
            _wanderTarget = world != null ? world.FindNearestLand(_home, _home) : _home;
        }

        /// <summary>XZ move that will not step into lake/river footprints.</summary>
        private Vector3 MoveFlatToward(Vector3 dest, float maxDelta)
        {
            Vector3 from = transform.position;
            dest.y = from.y;
            var world = _loop != null ? _loop.World : null;
            Vector3 next;
            if (world == null)
                next = Vector3.MoveTowards(from, dest, maxDelta);
            else if (world.IsOverWater(from, 0.2f))
            {
                Vector3 land = world.FindNearestLand(from, _home);
                land.y = from.y;
                next = Vector3.MoveTowards(from, land, maxDelta);
            }
            else
            {
                next = Vector3.MoveTowards(from, dest, maxDelta);
                if (world.IsOverWater(next, 0.7f))
                {
                    Vector3 dir = dest - from;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 0.01f)
                        return from;
                    dir.Normalize();
                    Vector3 side = new Vector3(-dir.z, 0f, dir.x);
                    Vector3 left = from + side * Mathf.Max(maxDelta * 1.6f, 1.2f);
                    left.y = from.y;
                    Vector3 right = from - side * Mathf.Max(maxDelta * 1.6f, 1.2f);
                    right.y = from.y;
                    if (!world.IsOverWater(left, 0.7f))
                        next = Vector3.MoveTowards(from, left, maxDelta);
                    else if (!world.IsOverWater(right, 0.7f))
                        next = Vector3.MoveTowards(from, right, maxDelta);
                    else
                        return from;
                }
            }

            FaceFlat(next - from);
            return next;
        }

        /// <summary>Yaw toward travel so UnitMotion lean/gait reads instead of a sliding statue.</summary>
        private void FaceFlat(Vector3 delta)
        {
            delta.y = 0f;
            if (delta.sqrMagnitude >= 0.0001f)
                _faceDir = delta.normalized;
            if (_faceDir.sqrMagnitude < 0.0001f) return;
            if (_inSimStep) return; // a step only sets the heading; the turn is drawn per frame
            Quaternion look = Quaternion.LookRotation(_faceDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, look, 640f * Time.deltaTime);
        }

        /// <summary>
        /// Procedural locomotion. IK legs and head-flip dressing are for primitive bodies only.
        /// Fauna v2 rigs (clip player or SM_Art_Fauna materials) already face +Z and have real legs.
        /// </summary>
        private void EnsureMotion()
        {
            float height = Kind == FaunaKind.Hopper ? 1.1f : Kind == FaunaKind.Stalker ? 0.85f : 0.55f;
            var motion = UnitMotion.Attach(gameObject, UnitMotion.KindFor(Kind), height);
            if (motion == null) return;
            TerrainFollow.Attach(gameObject);

            if (FaunaDressing.ShouldKeepAuthoredFacing(gameObject))
            {
                ProceduralLegs.Remove(gameObject);
                return;
            }

            int legs = LegCountFor(Kind);
            if (legs <= 0)
            {
                ProceduralLegs.Remove(gameObject);
            }
            else
            {
                FaunaDressing.MeasureBody(gameObject, out float radius, out float hip, out float len);
                if (Kind == FaunaKind.Hopper)
                {
                    // Spindly X-legs should dominate over the sculpted mesh legs.
                    radius = Mathf.Max(radius, 0.32f) * 1.25f;
                    hip = Mathf.Max(hip, 0.38f);
                    len = Mathf.Max(len * 2.1f, 1.15f);
                }

                Color legColor = new Color(0.14f, 0.13f, 0.13f);
                Color knee = Kind == FaunaKind.Hopper
                    ? new Color(0.92f, 0.42f, 0.08f, 1f)
                    : default;
                float thick = Kind == FaunaKind.Hopper ? 0.026f : 0.046f;
                ProceduralLegs.Attach(
                    gameObject,
                    legs,
                    bodyRadius: radius,
                    hipHeight: hip,
                    legLength: len,
                    color: legColor,
                    kneeColor: knee,
                    thickness: thick);
            }

            FaunaDressing.AlignHead(gameObject);
            FaunaDressing.Paint(gameObject, Kind);
        }

        public static int LegCountFor(FaunaKind kind)
        {
            switch (kind)
            {
                case FaunaKind.Stalker: return 6;
                case FaunaKind.Mite: return 6;
                case FaunaKind.Tick: return 8;
                case FaunaKind.Creeper: return 8;
                case FaunaKind.Hopper: return 6;
                default: return 0;   // Wisps and leeches hover
            }
        }

        private void EnsureVisual()
        {
            _rend = GetComponentInChildren<Renderer>();
            if (_rend == null)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.transform.SetParent(transform, false);
                sphere.transform.localPosition = Vector3.zero;
                sphere.transform.localScale = Vector3.one;
                Object.Destroy(sphere.GetComponent<Collider>());
                _rend = sphere.GetComponent<Renderer>();
            }

            if (!IndustrialArtDressing.HasArt(gameObject))
                SetColor(_rend, stalkerColor);

            bool authored = IndustrialArtDressing.HasArt(gameObject);
            // Only flatten the anonymous single-sphere placeholder — never authored mesh visuals.
            bool placeholderSphere = !authored &&
                                     _rend != null &&
                                     _rend.transform.parent == transform &&
                                     _rend.GetComponent<MeshFilter>() != null &&
                                     _rend.name.Contains("Sphere");
            if (placeholderSphere && transform.localScale == Vector3.one)
                transform.localScale = new Vector3(1.1f, 0.55f, 1.3f);
            _baseScale = transform.localScale;

            EnsureMotion();

            if (_label == null)
            {
                var go = new GameObject("Label");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.up * 1.6f;
                _label = go.AddComponent<TextMesh>();
                _label.anchor = TextAnchor.MiddleCenter;
                _label.alignment = TextAlignment.Center;
                _label.characterSize = 0.08f;
                _label.fontSize = 28;
                _label.fontStyle = FontStyle.Bold;
                _label.color = new Color(1f, 0.45f, 0.4f);
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static float LabelHeight(FaunaKind kind)
        {
            switch (kind)
            {
                case FaunaKind.Hopper: return 1.85f;
                case FaunaKind.JunkBot: return 0.95f;
                case FaunaKind.Stalker: return 1.85f;
                case FaunaKind.Wisp: return 1.45f;
                case FaunaKind.Creeper: return 1.15f;
                case FaunaKind.Tick: return 1.05f;
                case FaunaKind.Mite: return 0.85f;
                case FaunaKind.Leech: return 0.72f;
                default: return 1.6f;
            }
        }

        private static Color LabelColor(FaunaKind kind)
        {
            switch (kind)
            {
                case FaunaKind.Mite: return new Color(1f, 0.72f, 0.35f);
                case FaunaKind.Leech: return new Color(0.45f, 1f, 1f);
                case FaunaKind.Wisp: return new Color(0.65f, 0.95f, 1f);
                case FaunaKind.Tick: return new Color(0.88f, 0.68f, 0.38f);
                case FaunaKind.Creeper: return new Color(0.62f, 0.82f, 0.32f);
                case FaunaKind.Hopper: return new Color(0.85f, 0.82f, 0.68f);
                case FaunaKind.JunkBot: return new Color(0.78f, 0.62f, 0.38f);
                default: return new Color(1f, 0.45f, 0.4f);
            }
        }

        private static void SetColor(Renderer rend, Color c) => IndustrialArtDressing.SetUrpColor(rend, c);

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, aggroRange);
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.2f);
            Gizmos.DrawWireSphere(transform.position, defeatLinkRadius);
        }
#endif
    }
}
