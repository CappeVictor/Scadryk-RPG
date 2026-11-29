using UnityEngine;
using System.Collections.Generic;

/// <summary>Biome-themed enemies with readable attacks; player damage comes from announced attacks, never contact alone.</summary>
[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public sealed class ScadrykEnemyHealth : MonoBehaviour
{
    internal const float ExposedDamageMultiplier = 1.3f;
    internal const float FinalWaveOuterRadius = 6.7f;
    internal const float FinalBossColliderRadius = 0.86f;
    internal const float FinalWaveSafeRadius = 2.2f;
    internal const float FinalStarfallRadius = 1.75f;
    internal const float FinalStarfallImpactDelay = 0.46f;
    private const float FinalVolleyAngleStep = 0.19f;
    private const float FinalVolleyLength = 7.2f;
    private const float FinalVolleySpeed = 7.1f;
    private const float FinalVolleySpawnOffset = 0.75f;
    private const float FinalStarfallProjectileAngleStep = 0.48f;
    private const float FinalStarfallProjectileScale = 0.48f;
    private const float FinalStarfallProjectileLength = 10f;
    private const float FinalStarfallProjectileSpeed = 5.4f;
    private const float CrystalShardScale = 0.34f;
    private const float CrystalShardSpawnOffset = 0.55f;
    private const float CrystalVolleySpread = 0.32f;
    internal const float FinalStageBreatherDuration = 0.9f;
    internal const float FinalStageAttackDelay = 3.1f;
    internal const float MinimumAttackWarningDuration = 0.8f;
    internal const float ExtendedAttackWarningBonus = 0.25f;
    internal const float BasicFinisherKnockbackSpeed = 3.2f;
    internal const float BasicFinisherKnockbackDuration = 0.12f;
    internal const float RangedStrafeSpeedScale = 0.42f;
    internal const float AreaPulseRadius = 3.2f;
    internal const float SaltPulseRadius = 3.65f;
    internal const float CoastalPulseRadius = 2.8f;
    internal const float BellPulseRadius = 5.3f;
    internal const float BellRefrainSafeRadius = 2.05f;
    private const float BellRefrainHealth = 0.65f;
    internal const float SaltFractureRadius = 1.65f;
    internal const float SupportPulseRadius = 2.5f;
    internal static float SupportPulseInnerDiameter => SupportPulseRadius * 0.9f;
    internal const float OpeningAttackSpacing = 0.85f;
    internal static float OpeningAttackSpacingForSettings(bool extendedWarnings) =>
        OpeningAttackSpacing + (extendedWarnings ? ExtendedAttackWarningBonus : 0f);
    internal const int SteeringHitCapacity = 32;
    internal const int AttackWarningCapacity = 8;
    internal static float AttackRecoveryDuration(bool boss, bool finalBoss) => finalBoss ? 0.42f : boss ? 0.36f : 0.24f;
    internal static float AttackWindupDuration(bool boss, int biome, int role) =>
        AttackWindupDurationForSettings(boss, biome, role, ScadrykSettings.ExtendedAttackWarnings);
    internal static float AttackWindupDurationForSettings(bool boss, int biome, int role, bool extendedWarnings)
    {
        float baseDuration = boss ? Mathf.Clamp(biome, 0, 2) switch
        {
            0 => 0.95f,
            1 => 0.86f,
            _ => 1.05f
        } : Mathf.Clamp(role, 0, 3) switch
        {
            0 => 0.8f,
            1 => 0.85f,
            2 => 0.95f,
            _ => 1.1f
        };
        return ApplyExtendedAttackWarning(baseDuration, extendedWarnings);
    }
    internal static float ApplyExtendedAttackWarning(float baseDuration, bool extendedWarnings) =>
        Mathf.Max(MinimumAttackWarningDuration, baseDuration + (extendedWarnings ? ExtendedAttackWarningBonus : 0f));
    internal static float FinalBossWindupDuration(int stage) =>
        FinalBossWindupDurationForSettings(stage, ScadrykSettings.ExtendedAttackWarnings);
    internal static float FinalBossWindupDurationForSettings(int stage, bool extendedWarnings) =>
        ApplyExtendedAttackWarning(Mathf.Clamp(stage, 1, 3) == 3 ? 1.18f : 1.35f, extendedWarnings);
    internal static float FinalStarfallWarningDuration(int stage) =>
        FinalBossWindupDuration(stage) + FinalStarfallImpactDelay;
    internal static float FinalStarfallWarningDurationForSettings(int stage, bool extendedWarnings) =>
        FinalBossWindupDurationForSettings(stage, extendedWarnings) + FinalStarfallImpactDelay;
    internal static float SaltExposureDuration(bool boss, bool echo) => boss ? (echo ? 4f : 3f) : (echo ? 7f : 5f);
    internal static float IncomingDamageForExposure(float amount, bool exposed) =>
        Mathf.Max(0f, amount) * (exposed ? ExposedDamageMultiplier : 1f);
    internal static float TidePushStrength(bool echo) => echo ? 7.2f : 5.5f;
    internal static float TidePushDuration(bool echo) => echo ? 0.31f : 0.24f;
    // Candidates are ordered by absolute turn, so the first clear ray is the best-aligned route.
    private static readonly float[] SteeringAngles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 145f, -145f, 180f };
    private static readonly List<Collider2D> SupportPulseHits = new List<Collider2D>(16);
    private static ContactFilter2D supportPulseFilter;
    private static bool supportPulseFilterReady;
    private readonly RaycastHit2D[] steeringHits = new RaycastHit2D[SteeringHitCapacity];
    private readonly GameObject[] attackWarnings = new GameObject[AttackWarningCapacity];
    private int attackWarningCount;
    private ulong attackWarningVoice;
    private GameObject starfallWarning;
    private float starfallImpactAt;
    internal static float AreaPulseDiameter => AreaPulseRadius * 2f;
    internal static float BellPulseDiameter => BellPulseRadius * 2f;
    internal static float SupportPulseDiameter => SupportPulseRadius * 2f;
    internal static float FinalWaveOuterDiameter => FinalWaveOuterRadius * 2f;
    internal static float FinalWaveSafeDiameter => FinalWaveSafeRadius * 2f;
    internal static bool AreaPulseContains(Vector2 origin, Vector2 target) =>
        Vector2.Distance(origin, target) <= AreaPulseRadius;
    internal static float AreaPulseRadiusForBiome(int biome) => Mathf.Clamp(biome, 0, 2) switch
    {
        0 => AreaPulseRadius,
        1 => SaltPulseRadius,
        _ => CoastalPulseRadius
    };
    internal static float AreaPulseDiameterForBiome(int biome) => AreaPulseRadiusForBiome(biome) * 2f;
    internal static string AreaPulseLabelForBiome(int biome) => Mathf.Clamp(biome, 0, 2) switch
    {
        0 => "pulso de raízes",
        1 => "pulso de sal",
        _ => "onda do recife"
    };
    internal static bool AreaPulseContains(Vector2 origin, Vector2 target, int biome) =>
        Vector2.Distance(origin, target) <= AreaPulseRadiusForBiome(biome);
    internal static float CoastalPulseKnockbackSpeed => 4.2f;
    internal static float CoastalPulseKnockbackDuration => 0.18f;
    internal static float SaltPulseSlowDuration => 0.9f;
    internal static float ForestPulseRootDuration => 0.65f;
    internal static bool BellPulseContains(Vector2 origin, Vector2 target) =>
        Vector2.Distance(origin, target) <= BellPulseRadius;
    internal static bool ShouldUseBellRefrain(float healthFraction, int resolvedPulses) =>
        healthFraction <= BellRefrainHealth && resolvedPulses > 0 && resolvedPulses % 2 == 1;
    internal static bool BellRefrainHits(float distance) => distance > BellRefrainSafeRadius && distance < BellPulseRadius;
    internal static string BellRefrainHint(float distance) => distance <= BellRefrainSafeRadius ? "Centro seguro" :
        distance >= BellPulseRadius ? "Fora do alcance" : "Vá ao centro ou saia do anel";
    internal static bool ShouldUseSaltFracture(float healthFraction, int resolvedStrikes) =>
        healthFraction <= 0.60f && resolvedStrikes > 0 && resolvedStrikes % 2 == 1;
    internal static bool SaltFractureContains(Vector2 center, Vector2 target) =>
        (target - center).sqrMagnitude <= SaltFractureRadius * SaltFractureRadius;
    internal static bool SupportPulseContains(Vector2 origin, Vector2 target) =>
        Vector2.Distance(origin, target) <= SupportPulseRadius;
    internal static bool SupportPulseWouldHeal(float allyHealth, float allyMaxHealth, float distance) =>
        allyMaxHealth > 0f && allyHealth < allyMaxHealth - 0.01f && distance <= SupportPulseRadius;
    internal static Vector2 AnnouncedAttackDirection(Vector2 origin, Vector2 announcedTarget)
    {
        Vector2 direction = announcedTarget - origin;
        return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.up;
    }
    internal static bool FinalWaveHitsAtDistance(float distance) =>
        distance > FinalWaveSafeRadius && distance < FinalWaveOuterRadius;

    internal static string FinalWaveCounterplay(float distance)
    {
        if (distance <= FinalWaveSafeRadius) return "centro seguro";
        if (distance >= FinalWaveOuterRadius) return "fora do alcance";
        return "vá ao centro ou saia do anel";
    }
    internal static bool TidebreakerCancelsWindup(bool boss, bool windingUp) => !boss && windingUp;
    [SerializeField, Min(1f)] private float maxHealth = 60f;
    private float health, nextAttackAt, windupEndsAt;
    private float lastAttackStartedAt = -10f;
    private float attackRange = 1.2f;
    private Rigidbody2D body;
    private CircleCollider2D bodyCollider;
#if UNITY_6000_0_OR_NEWER
    private Vector2 BodyVelocity { get => body.linearVelocity; set => body.linearVelocity = value; }
#else
    private Vector2 BodyVelocity { get => body.velocity; set => body.velocity = value; }
#endif
    private SpriteRenderer sprite;
    private ScadrykPlayerController player;
    private ScadrykGameDirector director;
    private ScadrykActorAnimator animator;
    private bool dead;
    private bool isWindup;
    private bool attackStartSlotReserved;
    private Sprite[] animationFrames;
    private Vector2 attackTarget;
    private Vector2 rootLaneStart, rootLaneEnd;
    private float rootLaneWidth;
    private int biomeIndex;
    private float moveSpeed;
    private bool isFinalBoss;
    private int finalAttackIndex;
    private int queuedFinalPattern;
    private int queuedFinalStage;
    private int previousFinalPattern = -1;
    private Vector2 attackOrigin, attackDirection;
    private (Vector2 start, Vector2 direction, float travel)[] plannedShots;
    private int plannedShotCount;
    private string lastAttackReadabilityLabel;
    private bool pendingFinalStageBreather;
    private float finalStageBreatherUntil;
    private float finalProjectilesUntil;
    private int resolvedBellPulses;
    private bool queuedBellRefrain;
    private int resolvedSaltStrikes;
    private bool queuedSaltFracture;
    private int combatRole;
    private Color roleTint = Color.white;
    private float animationPhase;
    private float staggerUntil, exposedUntil, exposureStartedAt, exposureDuration, knockbackUntil, recoveryUntil;
    private Vector2 knockbackVelocity;

    public float Health => health;
    public float Health01 => maxHealth <= 0 ? 0 : Mathf.Clamp01(health / maxHealth);
    internal float CollisionRadius
    {
        get
        {
            if (bodyCollider == null) return 0f;
            Vector3 scale = transform.lossyScale;
            return bodyCollider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }
    }
    public bool IsBoss { get; private set; }
    public bool IsFinalBoss => isFinalBoss;
    public bool IsStaggered => !dead && Time.time < staggerUntil;
    public bool IsExposed => !dead && Time.time < exposedUntil;
    public float Exposure01 => !IsExposed ? 0f : Mathf.Clamp01((exposedUntil - Time.time) / Mathf.Max(0.05f, exposureDuration));
    public bool IsKnockedBack => !dead && Time.time < knockbackUntil;
    public int FinalStage => !isFinalBoss ? 0 : Health01 > 0.7f ? 1 : Health01 > 0.35f ? 2 : 3;
    public int DisplayStage => !isFinalBoss ? 0 : isWindup || pendingFinalStageBreather ? queuedFinalStage : FinalStage;
    public int BiomeIndex => biomeIndex;
    internal bool HasActiveWindup => !dead && isWindup && Time.time < windupEndsAt;
    internal bool HasActiveAttackWarning => HasActiveWindup || (!dead && starfallImpactAt > 0f && starfallWarning != null);

    internal bool ContributesToCombatMusic(Vector2 playerPosition)
    {
        float musicRange = attackRange + 0.8f;
        return !dead && (IsFinalBoss || isWindup || starfallImpactAt > 0f ||
            ((Vector2)transform.position - playerPosition).sqrMagnitude <= musicRange * musicRange);
    }

    internal static ScadrykCue WarningCueFor(int biome, bool boss, bool finalBoss, int role)
    {
        if (finalBoss) return FinalBossPatternWarningCue(0);
        int attackRole = boss ? biome == 0 ? 0 : biome == 1 ? 1 : 2 : Mathf.Clamp(role, 0, 3);
        return attackRole switch
        {
            0 => ScadrykCue.LaneWarning,
            1 => ScadrykCue.VolleyWarning,
            2 => ScadrykCue.AreaWarning,
            _ => ScadrykCue.SupportWarning
        };
    }

    internal static ScadrykCue FinalBossPatternWarningCue(int pattern) => Mathf.Clamp(pattern, 0, 2) switch
    {
        0 => ScadrykCue.FinalVolleyWarning,
        1 => ScadrykCue.FinalStarfallWarning,
        _ => ScadrykCue.FinalWaveWarning
    };

    internal static int SelectFinalBossPattern(int stage, int attackIndex, int previousPattern)
    {
        int clampedStage = Mathf.Clamp(stage, 1, 3);
        int patternCount = clampedStage == 1 ? 2 : 3;
        int pattern = (Mathf.Max(0, attackIndex) + clampedStage - 1) % patternCount;
        if (patternCount > 1 && pattern == previousPattern)
            pattern = (pattern + 1) % patternCount;
        return pattern;
    }

    internal static string AttackReadabilityLabel(int biome, bool boss, bool finalBoss, int role, int finalPattern, int finalStage)
    {
        if (finalBoss)
        {
            string pattern = finalPattern switch
            {
                0 => "salva de Ecos · entre as linhas",
                1 => "queda de memória · saia da marca",
                _ => "onda de vazio"
            };
            return "Arauto fase " + Mathf.Clamp(finalStage, 1, 3) + " — " + pattern;
        }
        if (boss) return biome switch
        {
            0 => "Raiz-Mor — avanço de raízes",
            1 => "Vigia do Sal — salva de estilhaços",
            _ => "Vigia do Coro — pulso de sino"
        };
        string roleName = Mathf.Clamp(role, 0, 3) switch
        {
            0 => "Caçador",
            1 => "Atirador",
            2 => "Ressonador",
            _ => "Tecelão"
        };
        string attackName = Mathf.Clamp(role, 0, 3) switch
        {
            0 => biome switch { 0 => "avanço de raízes", 1 => "estocada de sal", _ => "investida do recife" },
            1 => ScadrykEnemyProjectile.LabelForBiome(biome),
            2 => AreaPulseLabelForBiome(biome),
            _ => "cura dos Ecos"
        };
        return roleName + " — " + attackName;
    }

    internal bool TryGetRecentAttackLabel(float now, out string label)
    {
        label = null;
        if (dead || (!isWindup && now - lastAttackStartedAt > 2.5f)) return false;
        label = lastAttackReadabilityLabel;
        return !string.IsNullOrEmpty(label);
    }

    internal bool TryGetWindupAttackLabel(out string label)
        => TryGetWindupAttackLabel(out label, out _);

    internal bool TryGetWindupAttackLabel(out string label, out float secondsUntilImpact)
    {
        label = null;
        secondsUntilImpact = float.PositiveInfinity;
        bool starfallPending = starfallImpactAt > 0f && starfallWarning != null;
        if (dead || (!isWindup && !starfallPending)) return false;
        Vector2 listener = player != null ? (Vector2)player.transform.position : attackOrigin;
        bool starfall = isFinalBoss && queuedFinalPattern == 1;
        bool starfallProjectilesFirst = starfall && !starfallPending && plannedShotCount > 0;
        bool starfallCircle = starfall && !starfallProjectilesFirst;
        Vector2 threat = starfallPending ? (Vector2)starfallWarning.transform.position :
            starfallCircle || queuedSaltFracture ? attackTarget : attackOrigin;
        string attackLabel = lastAttackReadabilityLabel;
        if (starfall)
        {
            string hint = starfallProjectilesFirst ? "projéteis da queda · saia da linha" :
                FinalStarfallHits(listener, threat) ? "queda de memória · saia da marca" : "queda de memória · fora da marca";
            attackLabel = "Arauto fase " + queuedFinalStage + " — " + hint;
        }
        label = ThreatDirectionArrow(listener, threat) + " " + attackLabel;
        if (isFinalBoss && queuedFinalPattern == 2)
            label += " · " + FinalWaveCounterplay(Vector2.Distance(listener, attackOrigin));
        else if (IsBoss && !isFinalBoss)
            label += " · " + GuardianPositionHint(listener);
        float impactAt = starfallPending ? starfallImpactAt :
            windupEndsAt + (starfallCircle ? FinalStarfallImpactDelay : 0f);
        secondsUntilImpact = Mathf.Max(0f, impactAt - Time.time);
        return !string.IsNullOrEmpty(label);
    }

    internal static string GuardianCounterplay(int biome) => biome switch
    {
        0 => "Saia da faixa",
        1 => "Passe entre as linhas",
        2 => "Saia do círculo",
        _ => string.Empty
    };

    private string GuardianPositionHint(Vector2 listener)
    {
        if (biomeIndex == 0)
            return RootLaneCanHit(listener, rootLaneStart, rootLaneEnd, rootLaneWidth) ?
                GuardianCounterplay(0) : "Fora da faixa";
        if (biomeIndex == 2)
            return queuedBellRefrain ? BellRefrainHint(Vector2.Distance(attackOrigin, listener)) :
                BellPulseContains(attackOrigin, listener) ? GuardianCounterplay(2) : "Fora do alcance";
        if (queuedSaltFracture)
            return SaltFractureContains(attackTarget, listener) ? "Saia da marca" : "Fora da marca";

        float contactRadius = ScadrykEnemyProjectile.HitboxRadius(CrystalShardScale) + PlayerCollisionRadius(player);
        for (int i = 0; i < plannedShotCount; i++)
        {
            var shot = plannedShots[i];
            if (ProjectileLaneContains(listener, shot.start, shot.direction, shot.travel, contactRadius))
                return GuardianCounterplay(1);
        }
        return "Fora das linhas";
    }

    internal static bool ProjectileLaneContains(Vector2 listener, Vector2 start, Vector2 direction, float travel, float radius)
    {
        Vector2 offset = listener - start;
        float along = Mathf.Clamp(Vector2.Dot(offset, direction), 0f, travel);
        return (offset - direction * along).sqrMagnitude <= radius * radius;
    }

    internal static string ThreatDirectionArrow(Vector2 from, Vector2 threat)
    {
        Vector2 direction = threat - from;
        if (direction.sqrMagnitude < 0.01f) return "•";
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;
        int sector = Mathf.RoundToInt(angle / 45f) % 8;
        return sector switch
        {
            0 => "→", 1 => "↗", 2 => "↑", 3 => "↖",
            4 => "←", 5 => "↙", 6 => "↓", _ => "↘"
        };
    }

    internal static Color StateTint(bool windingUp, bool exposed, Color roleTint) =>
        windingUp ? new Color(1f, 0.68f, 0.24f) : exposed ? new Color(0.58f, 0.9f, 1f) : roleTint;

    internal static Color RoleTintForBiome(int biome, int role)
    {
        Color roleColor = Mathf.Clamp(role, 0, 3) switch
        {
            0 => new Color(1f, 0.87f, 0.75f),
            1 => new Color(0.72f, 0.9f, 1f),
            2 => new Color(1f, 0.76f, 0.85f),
            _ => new Color(0.77f, 1f, 0.82f)
        };
        Color biomeColor = Mathf.Clamp(biome, 0, 2) switch
        {
            0 => new Color(0.35f, 0.67f, 0.42f),
            1 => new Color(0.88f, 0.61f, 0.27f),
            _ => new Color(0.24f, 0.55f, 0.78f)
        };
        return Color.Lerp(roleColor, biomeColor, 0.3f);
    }

    internal static bool RoleTintPalettesAreLegible()
    {
        const float minimumColorDistanceSquared = 0.0064f;
        for (int biome = 0; biome < 3; biome++)
        for (int firstRole = 0; firstRole < 4; firstRole++)
        for (int secondRole = firstRole + 1; secondRole < 4; secondRole++)
            if (ColorDistanceSquared(RoleTintForBiome(biome, firstRole), RoleTintForBiome(biome, secondRole)) < minimumColorDistanceSquared)
                return false;
        for (int role = 0; role < 4; role++)
        for (int firstBiome = 0; firstBiome < 3; firstBiome++)
        for (int secondBiome = firstBiome + 1; secondBiome < 3; secondBiome++)
            if (ColorDistanceSquared(RoleTintForBiome(firstBiome, role), RoleTintForBiome(secondBiome, role)) < minimumColorDistanceSquared)
                return false;
        return true;
    }

    private static float ColorDistanceSquared(Color first, Color second)
    {
        float red = first.r - second.r, green = first.g - second.g, blue = first.b - second.b;
        return red * red + green * green + blue * blue;
    }

    public void Configure(float hp, float speed, bool boss, int biome, Sprite[] frames, int role = 0, float openingAttackDelay = 0f)
    {
        lastAttackReadabilityLabel = null;
        maxHealth = hp; health = hp; moveSpeed = speed; IsBoss = boss;
        biomeIndex = Mathf.Clamp(biome, 0, 2);
        combatRole = boss ? 0 : Mathf.Clamp(role, 0, 3);
        nextAttackAt = Time.time + Mathf.Max(0f, openingAttackDelay);
        attackStartSlotReserved = false;
        roleTint = boss ? Color.white : RoleTintForBiome(biomeIndex, combatRole);
        attackRange = boss ? (biomeIndex == 1 ? 8f : biomeIndex == 0 ? 6.8f : 5.8f) :
            combatRole == 0 ? 3.1f : combatRole == 1 ? 7.2f : combatRole == 2 ? 3.9f : 5.5f;
        animationFrames = frames;
        if (sprite != null && animationFrames != null && animationFrames.Length > 0) sprite.sprite = animationFrames[0];
        var collider = GetComponent<CircleCollider2D>();
        collider.radius = boss ? 0.58f : 0.34f;
    }

    public void ConfigureFinalBoss(Sprite[] frames)
    {
        lastAttackReadabilityLabel = null;
        isFinalBoss = true;
        IsBoss = true;
        nextAttackAt = Time.time + OpeningAttackDelay(0, true);
        attackStartSlotReserved = false;
        maxHealth = 1250f;
        health = maxHealth;
        moveSpeed = 1.35f;
        attackRange = 10f;
        biomeIndex = 2;
        animationFrames = frames;
        if (sprite != null && frames != null && frames.Length > 0) sprite.sprite = frames[0];
        GetComponent<CircleCollider2D>().radius = FinalBossColliderRadius;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        animationPhase = Random.value;
        bodyCollider = GetComponent<CircleCollider2D>();
        body.gravityScale = 0f; body.freezeRotation = true; body.interpolation = RigidbodyInterpolation2D.Interpolate;
        Transform visual = transform.Find("Animated visual");
        sprite = visual != null ? visual.GetComponent<SpriteRenderer>() : GetComponentInChildren<SpriteRenderer>();
        animator = GetComponent<ScadrykActorAnimator>();
        player = FindAnyObjectByType<ScadrykPlayerController>();
        director = FindAnyObjectByType<ScadrykGameDirector>();
        if (health <= 0f) health = maxHealth;
        GetComponent<CircleCollider2D>().isTrigger = false;
    }

    private void OnDestroy() => ClearAttackWarnings();

    private void Update()
    {
        if (dead || player == null || player.IsDying || (director != null && director.IsPaused))
        {
            if (body != null) BodyVelocity = Vector2.zero;
            return;
        }

        if (starfallImpactAt > 0f && Time.time >= starfallImpactAt) ResolveStarfall();
        TryBeginFinalStageBreather();

        Vector2 delta = (Vector2)player.transform.position - body.position;
        float distance = delta.magnitude;
        bool requiresClearShot = !isFinalBoss && (IsBoss ? biomeIndex == 1 : combatRole == 1);
        bool shotBlocked = requiresClearShot && !HasClearCrystalShot(body.position, player.transform.position);
        if (sprite != null)
        {
            bool windingUp = isWindup && windupEndsAt > Time.time;
            sprite.color = StateTint(windingUp, Time.time < exposedUntil, roleTint);
            if (!windingUp && animationFrames != null && animationFrames.Length >= 4)
                sprite.sprite = animationFrames[BodyVelocity.sqrMagnitude > 0.05f ? AnimationFrameIndex(Time.time, 7f, animationFrames.Length, animationPhase) : 0];
        }

        if (Time.time < knockbackUntil) { BodyVelocity = knockbackVelocity; return; }
        if (Time.time < staggerUntil) { BodyVelocity = Vector2.zero; return; }

        if (attackStartSlotReserved && (distance > attackRange || shotBlocked)) attackStartSlotReserved = false;
        if (attackStartSlotReserved && Time.time < nextAttackAt) { BodyVelocity = Vector2.zero; return; }

        if (isWindup)
        {
            BodyVelocity = Vector2.zero;
            if (Time.time >= windupEndsAt) ResolveAttack();
            return;
        }

        if (windupEndsAt > 0f && Time.time >= windupEndsAt) ResolveAttack();
        if (pendingFinalStageBreather || Time.time < finalStageBreatherUntil) { BodyVelocity = Vector2.zero; return; }
        if (Time.time < recoveryUntil) { BodyVelocity = Vector2.zero; return; }
        if (Time.time >= nextAttackAt && distance <= attackRange && !shotBlocked)
        {
            if (director != null)
            {
                if (!attackStartSlotReserved)
                {
                    nextAttackAt = director.ScheduleEnemyAttackStart(Time.time);
                    attackStartSlotReserved = true;
                }
                if (Time.time < nextAttackAt) { BodyVelocity = Vector2.zero; return; }
            }
            attackStartSlotReserved = false;
            BeginAttack();
            return;
        }

        // Crystal throwers and the salt guardian move until they can see Nara;
        // all other pursuers steer around solid scenery instead of pushing into it.
        if (shotBlocked)
        {
            Vector2 sidestep = FindClearCrystalSidestep(player.transform.position, delta);
            Vector2 heading = sidestep != Vector2.zero ? sidestep : MoveWithObstacleAvoidance(delta, distance);
            BodyVelocity = heading * moveSpeed;
            return;
        }

        if (!IsBoss && combatRole == 1)
        {
            if (distance > 5.5f) BodyVelocity = MoveWithObstacleAvoidance(delta.normalized, distance) * moveSpeed;
            else if (distance < 3.2f) BodyVelocity = MoveWithObstacleAvoidance(-delta.normalized, distance) * moveSpeed * 0.8f;
            else
            {
                int strafeSign = animationPhase < 0.5f ? 1 : -1;
                Vector2 strafe = RangedStrafeHeading(delta, strafeSign);
                BodyVelocity = MoveWithObstacleAvoidance(strafe, distance) * moveSpeed * RangedStrafeSpeedScale;
            }
        }
        else if (!IsBoss && combatRole == 3)
        {
            if (distance > 5.5f) BodyVelocity = MoveWithObstacleAvoidance(delta.normalized, distance) * moveSpeed;
            else if (distance < 3.2f) BodyVelocity = MoveWithObstacleAvoidance(-delta.normalized, distance) * moveSpeed * 0.8f;
            else BodyVelocity = Vector2.zero;
        }
        else if (distance > Mathf.Min(attackRange * 0.72f, 3.1f))
            BodyVelocity = MoveWithObstacleAvoidance(delta.normalized, distance) * moveSpeed;
        else
            BodyVelocity = Vector2.zero;
    }

    internal static bool HasClearCrystalShot(Vector2 from, Vector2 target)
    {
        Vector2 delta = target - from;
        float distance = delta.magnitude;
        if (distance < 0.05f) return true;
        float radius = ScadrykEnemyProjectile.HitboxRadius(CrystalShardScale);
        float reach = Mathf.Max(0f, distance - radius);
        return ScadrykCombatRules.ProjectileCenterReach(from, delta / distance, reach, radius) >= reach;
    }

    internal Vector2 FindClearCrystalSidestep(Vector2 target, Vector2 directionToTarget)
    {
        const float previewDistance = 1.7f;
        int preferredSide = animationPhase < 0.5f ? 1 : -1;
        Vector2 preferred = RangedStrafeHeading(directionToTarget, preferredSide);
        if (preferred == Vector2.zero) return Vector2.zero;
        for (int i = 0; i < 2; i++)
        {
            Vector2 heading = i == 0 ? preferred : -preferred;
            if (!SolidAhead(heading, CollisionRadius, previewDistance) &&
                HasClearCrystalShot(body.position + heading * previewDistance, target))
                return heading;
        }
        return Vector2.zero;
    }

    private Vector2 MoveWithObstacleAvoidance(Vector2 desiredHeading, float distanceToTarget)
    {
        if (desiredHeading.sqrMagnitude < 0.001f) return Vector2.zero;
        desiredHeading.Normalize();
        float castDistance = Mathf.Min(Mathf.Max(0f, distanceToTarget), 1.7f);
        if (castDistance < 0.05f) return desiredHeading;

        float radius = bodyCollider != null ? bodyCollider.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y)) : 0.34f;
        if (!SolidAhead(desiredHeading, radius, castDistance)) return desiredHeading;
        for (int i = 1; i < SteeringAngles.Length; i++)
        {
            Vector2 heading = Rotate(desiredHeading, SteeringAngles[i] * Mathf.Deg2Rad);
            if (!SolidAhead(heading, radius, castDistance)) return heading;
        }
        return Vector2.zero;
    }

    private bool SolidAhead(Vector2 heading, float radius, float distance)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(Physics2D.DefaultRaycastLayers);
        filter.useTriggers = false;
        int hitCount = Physics2D.CircleCast(body.position, radius * 0.92f, heading, filter, steeringHits, distance);
        if (SteeringQueryIsSaturated(hitCount)) return true;
        for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
        {
            Collider2D hit = steeringHits[hitIndex].collider;
            if (hit == null || !hit.enabled || hit.isTrigger || hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            if (hit.TryGetComponent<ScadrykEnemyHealth>(out _) || hit.TryGetComponent<ScadrykPlayerController>(out _) ||
                hit.TryGetComponent<ScadrykEnemyProjectile>(out _)) continue;
            return true;
        }
        return false;
    }

    internal static bool SteeringQueryIsSaturated(int hitCount) => hitCount >= SteeringHitCapacity;

    internal static Vector2 RangedStrafeHeading(Vector2 directionToPlayer, int strafeSign)
    {
        if (directionToPlayer.sqrMagnitude < 0.001f) return Vector2.zero;
        Vector2 tangent = new Vector2(-directionToPlayer.y, directionToPlayer.x).normalized;
        return strafeSign < 0 ? -tangent : tangent;
    }

    internal static Vector2 SelectSteeringHeading(Vector2 desiredHeading, bool[] blocked)
    {
        if (desiredHeading.sqrMagnitude < 0.001f) return Vector2.zero;
        desiredHeading.Normalize();
        if (blocked == null || blocked.Length < SteeringAngles.Length || !blocked[0]) return desiredHeading;

        for (int i = 1; i < SteeringAngles.Length; i++)
        {
            if (blocked[i]) continue;
            return Rotate(desiredHeading, SteeringAngles[i] * Mathf.Deg2Rad);
        }
        return Vector2.zero;
    }

    private void TrackAttackWarning(GameObject warning)
    {
        if (warning == null) return;
        warning.transform.SetParent(transform.parent, worldPositionStays: true);
        ScadrykTimedVisual timedWarning = warning.GetComponent<ScadrykTimedVisual>();
        if (timedWarning != null) timedWarning.MarkDangerWarning();
        if (attackWarningCount < attackWarnings.Length) attackWarnings[attackWarningCount++] = warning;
    }

    private void ClearAttackWarnings()
    {
        ScadrykAudio.StopWarning(attackWarningVoice);
        attackWarningVoice = 0;
        attackWarningCount = ClearTrackedAttackWarnings(attackWarnings, attackWarningCount);
        starfallWarning = null;
        starfallImpactAt = 0f;
    }

    internal static int ClearTrackedAttackWarnings(GameObject[] warnings, int count)
    {
        if (warnings == null) return 0;
        int safeCount = Mathf.Clamp(count, 0, warnings.Length);
        for (int i = 0; i < safeCount; i++)
        {
            GameObject warning = warnings[i];
            warnings[i] = null;
            if (warning == null) continue;
            warning.SetActive(false);
            Destroy(warning);
        }
        return 0;
    }

    private void BeginAttack()
    {
        if (!IsBoss && combatRole == 3 && !HasInjuredSupportTarget())
        {
            nextAttackAt = Time.time + 0.4f;
            return;
        }
        attackTarget = player.transform.position;
        if (isFinalBoss)
        {
            BeginFinalBossAttack();
            return;
        }
        ClearAttackWarnings();
        queuedBellRefrain = IsBoss && biomeIndex == 2 && ShouldUseBellRefrain(Health01, resolvedBellPulses);
        queuedSaltFracture = IsBoss && biomeIndex == 1 && ShouldUseSaltFracture(Health01, resolvedSaltStrikes);
        ScadrykCue cue = queuedBellRefrain ? ScadrykCue.BellRefrainWarning :
            queuedSaltFracture ? ScadrykCue.SaltFractureWarning : WarningCueFor(biomeIndex, IsBoss, false, combatRole);
        attackWarningVoice = ScadrykAudio.PlayWarningFrom(cue, transform.position.x, attackTarget.x);
        lastAttackStartedAt = Time.time;
        lastAttackReadabilityLabel = queuedBellRefrain ? "Vigia do Coro — toque de retorno" :
            queuedSaltFracture ? "Vigia do Sal — fratura de sal" :
            AttackReadabilityLabel(biomeIndex, IsBoss, false, combatRole, queuedFinalPattern, queuedFinalStage);
        float windup = queuedBellRefrain || queuedSaltFracture ? ApplyExtendedAttackWarning(1.3f, ScadrykSettings.ExtendedAttackWarnings) :
            AttackWindupDuration(IsBoss, biomeIndex, combatRole);
        CaptureAttackGeometry();
        if (animator != null) animator.PlayWindup(attackDirection, windup);
        isWindup = true;
        windupEndsAt = Time.time + windup;
        Vector2 origin = attackOrigin;

        Color warning = biomeIndex == 0 ? new Color(0.64f, 0.86f, 0.35f, 0.85f) :
            biomeIndex == 1 ? new Color(1f, 0.78f, 0.34f, 0.85f) : new Color(0.34f, 0.9f, 1f, 0.85f);
        if (!IsBoss && combatRole == 3)
        {
            foreach (GameObject signal in ScadrykEffects.SupportPulseSignal(origin, new Color(0.38f, 1f, 0.6f, 0.8f), windup, true))
                TrackAttackWarning(signal);
        }
        else if (!IsBoss && combatRole == 2)
            TrackAttackWarning(ScadrykEffects.Ring(origin, AreaPulseDiameterForBiome(biomeIndex), warning, windup, true));
        else if (queuedBellRefrain)
        {
            var (outer, inner) = CreateBellRefrainRings(origin, windup, true);
            TrackAttackWarning(outer);
            TrackAttackWarning(inner);
        }
        else if (IsBoss && biomeIndex == 2)
            TrackAttackWarning(ScadrykEffects.Ring(origin, BellPulseDiameter, warning, windup, true));
        else if (queuedSaltFracture)
            TrackAttackWarning(CreateSaltFractureMark(attackTarget, windup, true));
        else if (IsBoss ? biomeIndex == 1 : combatRole == 1)
        {
            float length = IsBoss ? GuardianLineLength(origin, attackTarget) : Vector2.Distance(origin, attackTarget);
            int halfCount = IsBoss ? 1 : 0;
            for (int i = -halfCount; i <= halfCount; i++)
                PlanShot(Rotate(attackDirection, i * CrystalVolleySpread), length,
                    CrystalShardSpawnOffset, CrystalShardScale, warning, windup);
        }
        else
        {
            float length = IsBoss ? GuardianLineLength(origin, attackTarget) : 3.3f;
            rootLaneWidth = RootLaneVisualWidth(IsBoss ? 1.4f : 0.86f, PlayerCollisionRadius(player));
            rootLaneStart = origin;
            rootLaneEnd = ScadrykCombatRules.ClipWarningLineEnd(origin, origin + attackDirection * length, rootLaneWidth);
            TrackAttackWarning(ScadrykEffects.TelegraphLine(origin, rootLaneEnd, warning, rootLaneWidth, windup));
        }
    }

    private void BeginFinalBossAttack()
    {
        ClearAttackWarnings();
        queuedFinalStage = FinalStage;
        int stage = queuedFinalStage;
        queuedFinalPattern = SelectFinalBossPattern(stage, finalAttackIndex, previousFinalPattern);
        previousFinalPattern = queuedFinalPattern;
        lastAttackReadabilityLabel = AttackReadabilityLabel(biomeIndex, IsBoss, true, combatRole, queuedFinalPattern, queuedFinalStage);
        attackWarningVoice = ScadrykAudio.PlayWarningFrom(FinalBossPatternWarningCue(queuedFinalPattern), transform.position.x, attackTarget.x);
        lastAttackStartedAt = Time.time;
        float windup = FinalBossWindupDuration(stage);
        CaptureAttackGeometry();
        if (animator != null) animator.PlayWindup(attackDirection, windup);
        isWindup = true;
        windupEndsAt = Time.time + windup;
        Vector2 origin = attackOrigin;
        Color warning = stage == 1 ? new Color(0.62f, 0.9f, 0.42f, 0.82f) : stage == 2 ? new Color(1f, 0.72f, 0.32f, 0.82f) : new Color(0.98f, 0.26f, 0.62f, 0.85f);
        if (queuedFinalPattern == 0)
        {
            int halfCount = FinalVolleyHalfCount(stage);
            for (int i = -halfCount; i <= halfCount; i++)
                PlanShot(Rotate(attackDirection, i * FinalVolleyAngleStep),
                    FinalVolleyLength, FinalVolleySpawnOffset, 0.58f, warning, windup);
        }
        else if (queuedFinalPattern == 1)
        {
            float diameter = FinalStarfallVisualDiameter;
            TrackAttackWarning(ScadrykEffects.Voidburst(attackTarget, diameter, windup, true));
            starfallWarning = ScadrykEffects.Ring(attackTarget, diameter, warning, FinalStarfallWarningDuration(stage), true);
            starfallWarning.GetComponent<ScadrykTimedVisual>().KeepUntilCleared();
            TrackAttackWarning(starfallWarning);
            if (stage > 1)
            {
                int count = FinalStarfallSideProjectileCount(stage);
                for (int i = 0; i < count; i++)
                    PlanShot(Rotate(attackDirection, FinalStarfallSideProjectileAngle(stage, i)),
                        FinalStarfallProjectileLength, 0f, FinalStarfallProjectileScale, warning, windup);
            }
        }
        else
        {
            TrackAttackWarning(ScadrykEffects.CreateRingFallback(origin, FinalWaveOuterDiameter, warning, windup, true));
            TrackAttackWarning(ScadrykEffects.ShelterBoundary(origin, FinalWaveSafeDiameter, windup, true));
        }
    }

    private void CaptureAttackGeometry()
    {
        attackOrigin = transform.position;
        attackDirection = AnnouncedAttackDirection(attackOrigin, attackTarget);
        plannedShotCount = 0;
    }

    private void PlanShot(Vector2 direction, float length, float spawnOffset, float scale, Color warning, float windup)
    {
        float radius = ScadrykEnemyProjectile.HitboxRadius(scale);
        float centerReach = ScadrykCombatRules.ProjectileCenterReach(attackOrigin, direction, length - radius, radius);
        if (centerReach <= spawnOffset) return;
        Vector2 end = attackOrigin + direction * (centerReach + radius);
        GameObject signal = ScadrykEffects.TelegraphLine(attackOrigin, end, warning, radius * 2f, windup);
        if (signal == null) return;
        TrackAttackWarning(signal);
        plannedShots ??= new (Vector2 start, Vector2 direction, float travel)[isFinalBoss ? FinalVolleyHalfCount(3) * 2 + 1 : IsBoss ? 3 : 1];
        plannedShots[plannedShotCount++] = (attackOrigin + direction * spawnOffset, direction, centerReach - spawnOffset);
    }

    private void ResolveAttack()
    {
        isWindup = false;
        bool starfallCircleOnly = isFinalBoss && queuedFinalPattern == 1 && plannedShotCount == 0;
        if (!starfallCircleOnly && (IsBoss || combatRole != 3)) ScadrykAudio.Play(ScadrykCue.Impact);
        windupEndsAt = 0f;
        nextAttackAt = Time.time + (IsBoss ? 2.3f : 2.6f);
        if (animator != null) animator.PlayAttack(attackDirection, IsBoss);
        recoveryUntil = Time.time + AttackRecoveryDuration(IsBoss, isFinalBoss);
        if (player == null) return;

        if (isFinalBoss)
        {
            ResolveFinalBossAttack();
            TryBeginFinalStageBreather();
            return;
        }

        if (!IsBoss)
        {
            if (combatRole == 0) ResolveRootThrust();
            else if (combatRole == 1) ResolveCrystalVolley();
            else if (combatRole == 2) ResolveAreaPulse();
            else ResolveSupportPulse();
        }
        else if (biomeIndex == 0) ResolveRootThrust();
        else if (biomeIndex == 1)
        {
            resolvedSaltStrikes++;
            if (queuedSaltFracture) ResolveSaltFracture();
            else ResolveCrystalVolley();
        }
        else ResolveBellPulse();
    }

    internal static int AnimationFrameIndex(float time, float framesPerSecond, int frameCount, float normalizedPhase)
    {
        if (frameCount <= 0) return 0;
        float frameTime = Mathf.Max(0f, time) * Mathf.Max(0f, framesPerSecond) + Mathf.Repeat(normalizedPhase, 1f) * frameCount;
        return Mathf.FloorToInt(frameTime) % frameCount;
    }

    private void ResolveFinalBossAttack()
    {
        int pattern = queuedFinalPattern;
        int stage = queuedFinalStage;
        finalAttackIndex++;
        nextAttackAt = Time.time + (stage == 3 ? 1.9f : 2.25f);
        Vector2 origin = attackOrigin;
        if (pattern == 0)
        {
            Sprite shot = stage == 1 ? ScadrykEffects.RootThrustSprite : stage == 2 ? ScadrykEffects.SaltShardSprite : ScadrykEffects.VoidburstSprite;
            Color color = stage == 1 ? new Color(0.66f, 1f, 0.52f) : stage == 2 ? new Color(1f, 0.84f, 0.5f) : new Color(1f, 0.72f, 0.92f);
            LaunchPlannedShots(FinalVolleySpeed, 14f + stage, shot, color, 0.58f, "Arauto — remembered volley");
            ScadrykEffects.Voidburst(origin + attackDirection * 1.1f, 2.3f, 0.26f);
        }
        else if (pattern == 1)
        {
            starfallImpactAt = Time.time + FinalStarfallImpactDelay;
            if (stage > 1)
                LaunchPlannedShots(FinalStarfallProjectileSpeed, 14f,
                    stage == 2 ? ScadrykEffects.SaltShardSprite : ScadrykEffects.VoidburstSprite,
                    new Color(1f, 0.7f, 0.8f), FinalStarfallProjectileScale, "Arauto — falling memory");
        }
        else
        {
            float distance = Vector2.Distance(player.transform.position, origin);
            ScadrykEffects.CreateRingFallback(origin, FinalWaveOuterDiameter, new Color(0.98f, 0.24f, 0.57f, 0.96f), 0.42f, false);
            ScadrykEffects.ShelterBoundary(origin, FinalWaveSafeDiameter, 0.42f, false);
            if (FinalWaveHitsAtDistance(distance)) player.TakeDamage(stage == 3 ? 27f : 23f, lastAttackReadabilityLabel);
        }
    }

    private void LaunchPlannedShots(float speed, float damage, Sprite sprite, Color? color, float scale, string shotName, int impactBiome = -1)
    {
        Transform room = director != null ? director.ActiveRoomRoot : null;
        for (int i = 0; i < plannedShotCount; i++)
        {
            var shot = plannedShots[i];
            var projectile = ScadrykEnemyProjectile.Launch(shot.start, shot.direction, speed, damage, sprite, color, scale, shotName,
                shot.travel, hitEffectBiome: impactBiome, roomRoot: room, sourceLabel: lastAttackReadabilityLabel);
            if (isFinalBoss && projectile != null)
                finalProjectilesUntil = Mathf.Max(finalProjectilesUntil, Time.time + shot.travel / speed);
        }
    }

    internal static bool FinalStageCanBegin(bool windingUp, float starfallAt, float projectilesUntil, float now) =>
        !windingUp && starfallAt <= 0f && now >= projectilesUntil;

    private void TryBeginFinalStageBreather()
    {
        if (!pendingFinalStageBreather || !FinalStageCanBegin(isWindup, starfallImpactAt, finalProjectilesUntil, Time.time))
            return;
        pendingFinalStageBreather = false;
        finalStageBreatherUntil = Mathf.Max(finalStageBreatherUntil, Time.time + FinalStageBreatherDuration);
        recoveryUntil = Mathf.Max(recoveryUntil, finalStageBreatherUntil);
        nextAttackAt = Mathf.Max(nextAttackAt, Time.time + FinalStageAttackDelay);
        BodyVelocity = Vector2.zero;
        if (director != null) director.ShowBossStage(FinalStage);
    }

    private void ResolveStarfall()
    {
        starfallImpactAt = 0f;
        if (starfallWarning == null) return;
        Vector2 target = starfallWarning.transform.position;
        starfallWarning.SetActive(false);
        Destroy(starfallWarning);
        starfallWarning = null;
        ScadrykAudio.Play(ScadrykCue.Impact);
        ScadrykEffects.Voidburst(target, FinalStarfallVisualDiameter, 0.38f);
        if (player != null && FinalStarfallHits(player.transform.position, target))
            player.TakeDamage(23f, lastAttackReadabilityLabel);
    }

    internal static float FinalStarfallVisualDiameter => FinalStarfallRadius * 2f;
    internal static bool FinalStarfallHits(Vector2 target, Vector2 center) => Vector2.Distance(target, center) <= FinalStarfallRadius;
    internal static int FinalStarfallSideProjectileCount(int stage) => stage == 2 ? 1 : stage == 3 ? 3 : 0;
    internal static int FinalVolleyHalfCount(int stage) => Mathf.Clamp(stage, 1, 3);
    internal static int FinalVolleyWarningCount(int stage) => FinalVolleyHalfCount(stage) * 2 + 1;
    internal static int FinalStarfallWarningCount(int stage) => 2 + FinalStarfallSideProjectileCount(stage);
    internal static int MaximumFinalBossWarningCount(int stage) => Mathf.Max(FinalVolleyWarningCount(stage), FinalStarfallWarningCount(stage), 2);
    internal static bool FinalBossWarningsFit(int stage) => MaximumFinalBossWarningCount(stage) <= AttackWarningCapacity;
    internal static float FinalStarfallSideProjectileAngle(int stage, int index) =>
        (index - (FinalStarfallSideProjectileCount(stage) - 1) * 0.5f) * FinalStarfallProjectileAngleStep;
    internal static float OpeningAttackDelay(int enemyIndex, bool boss, bool campaignOpeningRoom = false) =>
        OpeningAttackDelayForSettings(enemyIndex, boss, campaignOpeningRoom, ScadrykSettings.ExtendedAttackWarnings);
    internal static float OpeningAttackDelayForSettings(int enemyIndex, bool boss, bool campaignOpeningRoom, bool extendedWarnings) =>
        boss ? 1.25f : (campaignOpeningRoom ? 2.6f : 0.3f) + Mathf.Max(0, enemyIndex) * OpeningAttackSpacingForSettings(extendedWarnings);
    internal static float ReserveEnemyAttackSlot(ref float nextAvailableAt, float requestedAt)
        => ReserveEnemyAttackSlot(ref nextAvailableAt, requestedAt, ScadrykSettings.ExtendedAttackWarnings);
    internal static float ReserveEnemyAttackSlot(ref float nextAvailableAt, float requestedAt, bool extendedWarnings)
    {
        float scheduledAt = Mathf.Max(nextAvailableAt, requestedAt);
        nextAvailableAt = scheduledAt + OpeningAttackSpacingForSettings(extendedWarnings);
        return scheduledAt;
    }

    private void ResolveRootThrust()
    {
        Vector2 start = rootLaneStart;
        Vector2 end = rootLaneEnd;
        Vector2 lane = end - start;
        float visibleLength = lane.magnitude;
        if (visibleLength < ScadrykEffects.MinimumTelegraphLength) return;
        Color laneColor = biomeIndex == 0 ? new Color(0.42f, 0.72f, 0.28f, 0.95f) :
            biomeIndex == 1 ? new Color(0.94f, 0.69f, 0.31f, 0.95f) : new Color(0.3f, 0.78f, 0.88f, 0.95f);
        Sprite laneSprite = biomeIndex == 0 ? ScadrykEffects.RootThrustSprite :
            biomeIndex == 1 ? ScadrykEffects.SaltShardSprite : ScadrykEffects.TidebreakerSprite;
        ScadrykEffects.GroundLane((start + end) * 0.5f, lane / visibleLength, visibleLength, rootLaneWidth, laneColor, 0.3f, laneSprite);
        if (RootLaneCanHit(player.transform.position, start, end, rootLaneWidth))
        {
            bool hit = player.TakeDamage(IsBoss ? 21f : 13f, lastAttackReadabilityLabel);
            if (hit)
            {
                if (biomeIndex == 0) player.ApplyRootSlow(IsBoss ? 1.55f : ForestPulseRootDuration);
                else if (biomeIndex == 1) player.ApplySaltCrustSlow(0.48f);
                else player.ApplyImpactKnockback(start, 2.4f, 0.12f);
            }
        }
    }

    private void ResolveCrystalVolley()
    {
        Sprite shard = biomeIndex == 0 ? ScadrykEffects.RootThrustSprite :
            biomeIndex == 2 ? ScadrykEffects.BellPulseSprite : ScadrykEffects.SaltShardSprite;
        LaunchPlannedShots(IsBoss ? 7.5f : 6.7f, IsBoss ? 15f : 11f, shard, null,
            CrystalShardScale, "Salt crystal shard", biomeIndex);
    }

    internal static GameObject CreateSaltFractureMark(Vector2 center, float duration, bool warning) =>
        ScadrykEffects.CreateRingFallback(center, SaltFractureRadius * 2f, new Color(1f, 0.65f, 0.36f, 0.94f), duration, warning);

    private void ResolveSaltFracture()
    {
        CreateSaltFractureMark(attackTarget, 0.32f, false);
        ScadrykEffects.Burst(attackTarget, new Color(0.88f, 0.61f, 0.34f, 0.50f), SaltFractureRadius * 1.4f);
        if (SaltFractureContains(attackTarget, player.transform.position) && player.TakeDamage(20f, lastAttackReadabilityLabel))
            player.ApplySaltCrustSlow(0.62f);
    }

    private static float GuardianLineLength(Vector2 origin, Vector2 target) =>
        Mathf.Clamp(Vector2.Distance(origin, target) + 1.25f, 2.8f, 7.2f);

    private void ResolveAreaPulse()
    {
        Color color = biomeIndex == 0 ? new Color(0.55f, 0.85f, 0.38f) : biomeIndex == 1 ? new Color(1f, 0.72f, 0.35f) : new Color(0.35f, 0.88f, 1f);
        Vector2 origin = attackOrigin;
        ScadrykEffects.Ring(origin, AreaPulseDiameterForBiome(biomeIndex), color, 0.32f);
        if (!AreaPulseContains(origin, player.transform.position, biomeIndex) || !player.TakeDamage(12f, lastAttackReadabilityLabel)) return;
        if (biomeIndex == 0) player.ApplyRootSlow(ForestPulseRootDuration);
        else if (biomeIndex == 1) player.ApplySaltCrustSlow(SaltPulseSlowDuration);
        else player.ApplyImpactKnockback(origin, CoastalPulseKnockbackSpeed, CoastalPulseKnockbackDuration);
    }

    private void ResolveSupportPulse()
    {
        ScadrykEffects.SupportPulseSignal(attackOrigin, new Color(0.38f, 1f, 0.6f), 0.35f, false);
        if (!supportPulseFilterReady)
        {
            supportPulseFilter = new ContactFilter2D();
            supportPulseFilter.SetLayerMask(~0);
            supportPulseFilter.useTriggers = Physics2D.queriesHitTriggers;
            supportPulseFilterReady = true;
        }
        SupportPulseHits.Clear();
        int hitCount = Physics2D.OverlapCircle(attackOrigin, SupportPulseRadius, supportPulseFilter, SupportPulseHits);
        int healedAllies = 0;
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = SupportPulseHits[i];
            if (hit == null || !hit.TryGetComponent<ScadrykEnemyHealth>(out var ally) || ally == this || ally.dead) continue;
            Vector2 allyPosition = ally.transform.position;
            if (!SupportPulseWouldHeal(ally.health, ally.maxHealth, Vector2.Distance(attackOrigin, allyPosition))) continue;
            ally.Heal(15f);
            if (healedAllies < 3) ScadrykEffects.SupportHealConfirmation(allyPosition);
            healedAllies++;
        }
        if (healedAllies > 0) ScadrykAudio.Play(ScadrykCue.SupportHeal);
    }

    private bool HasInjuredSupportTarget()
    {
        if (!supportPulseFilterReady)
        {
            supportPulseFilter = new ContactFilter2D();
            supportPulseFilter.SetLayerMask(~0);
            supportPulseFilter.useTriggers = Physics2D.queriesHitTriggers;
            supportPulseFilterReady = true;
        }
        SupportPulseHits.Clear();
        int hitCount = Physics2D.OverlapCircle(transform.position, SupportPulseRadius, supportPulseFilter, SupportPulseHits);
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = SupportPulseHits[i];
            if (hit == null || !hit.TryGetComponent<ScadrykEnemyHealth>(out var ally) || ally == this || ally.dead) continue;
            float distance = Vector2.Distance(transform.position, ally.transform.position);
            if (SupportPulseWouldHeal(ally.health, ally.maxHealth, distance)) return true;
        }
        return false;
    }

    private void Heal(float amount) { health = ScadrykCombatRules.ApplyHealing(health, maxHealth, amount); }

    internal static float CrescentControlDuration(bool boss, bool exposed) => boss ? 0.26f : exposed ? 1.22f : 0.82f;

    public bool ApplyCrescentControl()
    {
        if (dead) return false;
        bool exposed = IsExposed;
        float nextStagger = Time.time + CrescentControlDuration(IsBoss, exposed);
        bool comboApplied = !IsBoss && exposed && nextStagger > staggerUntil;
        staggerUntil = Mathf.Max(staggerUntil, nextStagger);
        if (isWindup)
        {
            ClearAttackWarnings();
            isWindup = false;
            windupEndsAt = 0f;
            nextAttackAt = staggerUntil + 0.8f;
            if (animator != null) animator.CancelWindup();
            TryBeginFinalStageBreather();
        }
        return comboApplied;
    }

    internal static Vector2 BasicFinisherKnockbackVelocity(Vector2 targetPosition, Vector2 sourcePosition, Vector2 attackDirection)
    {
        Vector2 direction = targetPosition - sourcePosition;
        if (direction.sqrMagnitude < 0.001f) direction = attackDirection;
        if (direction.sqrMagnitude < 0.001f) return Vector2.zero;
        return direction.normalized * BasicFinisherKnockbackSpeed;
    }

    public void ApplyBasicFinisherStagger(Vector2 sourcePosition, Vector2 attackDirection)
    {
        if (dead || IsBoss) return;
        knockbackVelocity = BasicFinisherKnockbackVelocity(transform.position, sourcePosition, attackDirection);
        knockbackUntil = Mathf.Max(knockbackUntil, Time.time + BasicFinisherKnockbackDuration);
        staggerUntil = Mathf.Max(staggerUntil, Time.time + 0.24f);
        if (!isWindup) return;
        ClearAttackWarnings();
        isWindup = false;
        windupEndsAt = 0f;
        nextAttackAt = staggerUntil + 0.3f;
        if (animator != null) animator.CancelWindup();
    }

    public void ApplySaltExposure(bool echo = false)
    {
        if (dead) return;
        float duration = SaltExposureDuration(IsBoss, echo);
        float nextUntil = Mathf.Max(exposedUntil, Time.time + duration);
        if (Time.time >= exposedUntil)
        {
            exposureStartedAt = Time.time;
            exposureDuration = duration;
            exposedUntil = nextUntil;
        }
        else if (nextUntil > exposedUntil)
        {
            exposedUntil = nextUntil;
            exposureDuration = exposedUntil - exposureStartedAt;
        }
    }

    public void ApplyTidePush(Vector2 direction, bool echo = false)
    {
        if (dead || IsBoss) return;
        knockbackVelocity = direction.sqrMagnitude > 0.01f ? direction.normalized * TidePushStrength(echo) : Vector2.zero;
        knockbackUntil = Time.time + TidePushDuration(echo);
        staggerUntil = Mathf.Max(staggerUntil, knockbackUntil + 0.25f);
        if (!TidebreakerCancelsWindup(IsBoss, isWindup)) return;
        ClearAttackWarnings();
        isWindup = false;
        windupEndsAt = 0f;
        nextAttackAt = staggerUntil + 0.45f;
        if (animator != null) animator.CancelWindup();
    }

    private void ResolveBellPulse()
    {
        resolvedBellPulses++;
        if (queuedBellRefrain)
        {
            CreateBellRefrainRings(attackOrigin, 0.32f, false);
            if (BellRefrainHits(Vector2.Distance(attackOrigin, player.transform.position)))
                player.TakeDamage(21f, lastAttackReadabilityLabel);
            return;
        }
        ScadrykEffects.Ring(attackOrigin, BellPulseDiameter, new Color(0.34f, 0.9f, 1f, 0.96f), 0.32f);
        ScadrykEffects.Burst(attackOrigin, new Color(0.24f, 0.72f, 0.94f, 0.24f), BellPulseRadius * 1.5f);
        if (BellPulseContains(attackOrigin, player.transform.position))
            player.TakeDamage(21f, lastAttackReadabilityLabel);
    }

    internal static (GameObject outer, GameObject inner) CreateBellRefrainRings(Vector2 center, float duration, bool warning, float scale = 1f)
    {
        GameObject outer = ScadrykEffects.CreateRingFallback(center, BellPulseDiameter * scale,
            new Color(1f, 0.69f, 0.32f, 0.96f), duration, warning);
        GameObject inner = ScadrykEffects.ShelterBoundary(center, BellRefrainSafeRadius * 2f * scale, duration, warning);
        return (outer, inner);
    }

    private static Vector2 Rotate(Vector2 vector, float radians)
    {
        float sin = Mathf.Sin(radians), cos = Mathf.Cos(radians);
        return new Vector2(vector.x * cos - vector.y * sin, vector.x * sin + vector.y * cos);
    }

    internal static float PlayerCollisionRadius(ScadrykPlayerController target)
    {
        return target != null ? target.CollisionRadius : 0.38f;
    }

    internal static float RootLaneVisualWidth(float attackWidth, float playerRadius) => attackWidth + playerRadius * 2f;

    private static bool RootLaneCanHit(Vector2 target, Vector2 start, Vector2 end, float width) =>
        RootLaneHits(target, start, end, width) && !ScadrykCombatRules.WorldBlocks(start, target);

    internal static bool RootLaneHits(Vector2 target, Vector2 start, Vector2 end, float warnedWidth)
    {
        Vector2 segment = end - start;
        float length = segment.magnitude;
        if (length < ScadrykEffects.MinimumTelegraphLength) return false;
        Vector2 forward = segment / length;
        Vector2 offset = target - start;
        float along = Vector2.Dot(offset, forward);
        float across = Vector2.Dot(offset, new Vector2(-forward.y, forward.x));
        return along >= 0f && along <= length && Mathf.Abs(across) <= warnedWidth * 0.5f;
    }

    public void TakeDamage(float amount)
    {
        if (dead || !ScadrykCombatRules.IsValidDamageAmount(amount)) return;
        int previousStage = FinalStage;
        health -= IncomingDamageForExposure(amount, IsExposed);
        if (isFinalBoss && health > 0f && FinalStage != previousStage)
        {
            pendingFinalStageBreather = true;
            TryBeginFinalStageBreather();
        }
        if (animator != null) animator.PlayHit(player != null ?
            AnnouncedAttackDirection(player.transform.position, transform.position) : Vector2.up);
        if (health <= 0f)
        {
            ClearAttackWarnings();
            dead = true;
            BodyVelocity = Vector2.zero;
            GetComponent<Collider2D>().enabled = false;
            ScadrykHealthBar bar = GetComponent<ScadrykHealthBar>();
            if (bar != null) bar.Hide();
            if (animator != null) animator.PlayDeath();
            ScadrykEffects.DeathBurst(transform.position, IsBoss ? new Color(1f, 0.54f, 0.22f, 0.9f) : new Color(0.55f, 0.84f, 0.8f, 0.8f), IsBoss);
            if (director != null) director.OnEnemyDefeated(this);
            Destroy(gameObject, 0.74f);
        }
    }
}
