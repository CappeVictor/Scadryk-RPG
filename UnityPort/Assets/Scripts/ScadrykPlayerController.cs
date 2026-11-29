using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Responsive top-down movement, mouse aiming, melee, dash and shockwave.</summary>
[RequireComponent(typeof(Rigidbody2D))]
public sealed class ScadrykPlayerController : MonoBehaviour
{
    internal enum OffensiveState { Ready, Windup, Recovery, Dodging }

    [Header("Movement")]
    [SerializeField, Min(1f)] private float moveSpeed = 6.2f;
    [SerializeField, Min(1f)] private float acceleration = 42f;
    [SerializeField, Min(1f)] private float dashSpeed = 13f;
    [SerializeField, Min(0.05f)] private float dashDuration = 0.16f;
    [SerializeField, Min(0.1f)] private float dashCooldown = 0.75f;
    [Header("Combat")]
    [SerializeField, Min(0.1f)] private float attackRange = 1.45f;
    [SerializeField, Min(0f)] private float attackDamage = 35f;
    [SerializeField, Min(0.05f)] private float attackCooldown = 0.32f;
    [SerializeField, Min(0f)] private float shockwaveDamage = 42f;
    [SerializeField, Min(0.1f)] private float shockwaveRadius = 3.2f;
    [SerializeField, Min(0.1f)] private float shockwaveCooldown = 5f;

    private Rigidbody2D body;
    private CircleCollider2D bodyCollider;
#if UNITY_6000_0_OR_NEWER
    private Vector2 BodyVelocity { get => body.linearVelocity; set => body.linearVelocity = value; }
#else
    private Vector2 BodyVelocity { get => body.velocity; set => body.velocity = value; }
#endif
    private Vector2 moveInput;
    private Vector2 facing = Vector2.right;
    private Vector2 liveAim = Vector2.right;
    private Vector2 dashDirection;
    private bool dashVelocityApplied;
    private float dashEndsAt, nextDashAt, nextAttackAt, nextShockwaveAt, dashBufferedUntil, attackBufferedUntil, pulseBufferedUntil;
    private float health = 120f;
    private float maxHealth = 120f;
    private float aimLockedUntil;
    private Coroutine offensiveWindup;
    private float offensiveRecoveryUntil;
    private bool keyboardAttackArmed, gamepadAttackArmed;
    private int lastBasicAttackStep = -1;
    private float basicAttackComboUntil;
    private bool isDying;
    private Coroutine pendingRespawn;
    private string lastDamageSource;
    private float lastDamageAt = float.NegativeInfinity;
    private float invulnerableUntil;
    private float rootedUntil;
    private float saltCrustUntil;
    private float impactKnockbackUntil;
    private Vector2 impactKnockbackVelocity;
    private readonly bool[] learnedAbilities = new bool[3];
    private readonly bool[] powerEchoes = new bool[3];
    private readonly float[] abilityReadyAt = new float[3];
    private readonly float[] abilityBufferedUntil = new float[3];
    private readonly List<Collider2D> attackHits = new List<Collider2D>(16);
    private ContactFilter2D attackHitFilter;
    private SpriteRenderer sprite;
    private ScadrykActorAnimator animator;
    private ScadrykGameDirector director;
    private Sprite[] spriteFrames;
    private const float BasicAttackWindup = 0.12f;
    private const int BasicAttackComboLength = 3;
    internal const float BasicAttackComboWindow = 0.82f;
    internal const float BasicAttackBufferWindow = 0.2f;
    internal const float AbilityBufferWindow = 0.18f;
    internal const float ShockwaveBufferWindow = 0.18f;
    internal const float DashBufferWindow = 0.12f;
    internal const float GamepadAimActivationMagnitude = 0.05f;
    internal const float DashPostInvulnerabilityGrace = 0.08f;
    internal const float DeathRespawnDelay = 0.76f;
    internal const float ShockwaveWindup = 0.08f;
    internal const float ShockwaveRecovery = 0.28f;
    internal const float SaltburstAbilityRadius = 4.25f;
    internal const float SaltCrustSlowScale = 0.74f;
    internal static Vector2 NormalizeGamepadAimStick(Vector2 rawAim) => new Vector2(rawAim.x, -rawAim.y);
    internal static float AbilityWindupFor(int index) => Mathf.Clamp(index, 0, 2) switch
    {
        0 => 0.10f,
        1 => 0.14f,
        _ => 0.18f
    };
    internal static float AbilityRecoveryFor(int index) => Mathf.Clamp(index, 0, 2) switch
    {
        0 => 0.24f,
        1 => 0.30f,
        _ => 0.36f
    };
    private Vector3 lastMousePosition;
    private bool usingGamepadAim;
    private bool hasIndependentGamepadAim;
    private float aimDeviceClaimUntil;
    [System.Flags]
    internal enum TerrainContact { None = 0, ShallowWater = 1, SaltWind = 2, CoastalCurrent = 4 }
    private readonly HashSet<ScadrykTerrainZone> terrainZones = new HashSet<ScadrykTerrainZone>();
    private float terrainSpeedScale = 1f;
    private Vector2 terrainFlowVelocity;
    private const float FootstepSpacing = 1.5f;
    private Vector2 previousFootstepPosition;
    private bool walkedLastPhysicsStep;
    private float footstepTravel;
    internal TerrainContact ActiveTerrain { get; private set; }
    internal bool IsRooted => Time.time < rootedUntil;
    internal bool HasSaltCrust => Time.time < saltCrustUntil;

    public Vector2 Facing => facing;
    public float Health => health;
    internal bool IsDying => isDying;
    internal string LastDamageSource => lastDamageSource;
    internal string RecentDamageSource(float now, float maximumAge)
    {
        float age = now - lastDamageAt;
        return age >= 0f && age <= maximumAge ? lastDamageSource : null;
    }
    public float MaxHealth => maxHealth;
    public float ShockwaveRadius => shockwaveRadius;
    public float Health01 => maxHealth <= 0f ? 0f : Mathf.Clamp01(health / maxHealth);
    internal float CollisionRadius
    {
        get
        {
            if (bodyCollider == null) return 0.38f;
            Vector3 scale = transform.lossyScale;
            return bodyCollider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }
    }
    public float DashCooldownLeft => Mathf.Max(0f, nextDashAt - Time.time);
    internal OffensiveState CurrentOffensiveState =>
        OffensiveStateAt(Time.time, offensiveWindup != null, offensiveRecoveryUntil, dashEndsAt);
    public float ShockwaveCooldownLeft => Mathf.Max(0f, nextShockwaveAt - Time.time);
    public bool HasAbility(int index) => index >= 0 && index < learnedAbilities.Length && learnedAbilities[index];
    public float AbilityCooldownLeft(int index) => index < 0 || index >= abilityReadyAt.Length ? 0f : Mathf.Max(0f, abilityReadyAt[index] - Time.time);

    public void UnlockAbility(int index)
    {
        if (index < 0 || index >= learnedAbilities.Length) return;
        learnedAbilities[index] = true;
    }

    public void UnlockPowerEcho(int index)
    {
        if (index < 0 || index >= powerEchoes.Length) return;
        powerEchoes[index] = true;
    }

    public bool HasPowerEcho(int index) => index >= 0 && index < powerEchoes.Length && powerEchoes[index];

    internal static float AbilityCooldownFor(int index, bool echo) => Mathf.Clamp(index, 0, 2) switch
    {
        0 => echo ? 5.6f : 7f,
        1 => 10f,
        _ => 14f
    };

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<CircleCollider2D>();
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        attackHitFilter = new ContactFilter2D();
        attackHitFilter.SetLayerMask(~0);
        attackHitFilter.useTriggers = Physics2D.queriesHitTriggers;
        Transform visual = transform.Find("Animated visual");
        sprite = visual != null ? visual.GetComponent<SpriteRenderer>() : GetComponentInChildren<SpriteRenderer>();
        animator = GetComponent<ScadrykActorAnimator>();
        director = FindAnyObjectByType<ScadrykGameDirector>();
    }

    private void Update()
    {
        if (isDying || (director != null && director.IsPaused))
        {
            moveInput = Vector2.zero;
            aimDeviceClaimUntil = 0f;
            walkedLastPhysicsStep = false;
            footstepTravel = 0f;
            dashBufferedUntil = attackBufferedUntil = pulseBufferedUntil = 0f;
            keyboardAttackArmed = gamepadAttackArmed = false;
            System.Array.Clear(abilityBufferedUntil, 0, abilityBufferedUntil.Length);
            return;
        }

        Vector2 keyboard = new Vector2((ScadrykSettings.Held(10) ? 1f : 0f) - (ScadrykSettings.Held(9) ? 1f : 0f),
            (ScadrykSettings.Held(7) ? 1f : 0f) - (ScadrykSettings.Held(8) ? 1f : 0f));
        Vector2 stick = ScadrykSettings.ReadGamepadStick("Scadryk Move X", "Scadryk Move Y");
        bool gamepadMovement = ScadrykGameDirector.GamepadStickActivity(stick);
        moveInput = Vector2.ClampMagnitude(keyboard + stick, 1f);
        bool keyboardAttack = ScadrykSettings.Down(0), gamepadAttack = ScadrykSettings.PadDown(0);
        bool keyboardDash = ScadrykSettings.Down(1), gamepadDash = ScadrykSettings.PadDown(1);
        bool keyboardPulse = ScadrykSettings.Down(2), gamepadPulse = ScadrykSettings.PadDown(2);
        bool keyboardCrescent = ScadrykSettings.Down(3), gamepadCrescent = ScadrykSettings.PadDown(3);
        bool keyboardSaltburst = ScadrykSettings.Down(4), gamepadSaltburst = ScadrykSettings.PadDown(4);
        bool keyboardTidebreaker = ScadrykSettings.Down(5), gamepadTidebreaker = ScadrykSettings.PadDown(5);
        bool keyboardInteract = ScadrykSettings.Down(6), gamepadInteract = ScadrykSettings.PadDown(6);
        bool mouseAttack = Input.GetMouseButtonDown(0), mousePulse = Input.GetMouseButtonDown(1);
        bool keyboardAction = keyboardAttack || keyboardDash || keyboardPulse || keyboardCrescent || keyboardSaltburst || keyboardTidebreaker || keyboardInteract || mouseAttack || mousePulse;
        bool gamepadAction = gamepadAttack || gamepadDash || gamepadPulse || gamepadCrescent || gamepadSaltburst || gamepadTidebreaker || gamepadInteract;
        UpdateAim(keyboardAction, gamepadAction, keyboard.sqrMagnitude > 0.01f, gamepadMovement, stick);
        if (keyboardDash || gamepadDash) dashBufferedUntil = Time.time + DashBufferWindow;
        TryStartBufferedDash();
        if (mouseAttack || keyboardAttack || gamepadAttack) attackBufferedUntil = Time.time + BasicAttackBufferWindow;
        bool holdToAttack = ScadrykSettings.HoldToAttack;
        keyboardAttackArmed = AttackHoldArmed(holdToAttack,
            holdToAttack && (Input.GetMouseButton(0) || ScadrykSettings.Held(0)), mouseAttack || keyboardAttack, keyboardAttackArmed);
        gamepadAttackArmed = AttackHoldArmed(holdToAttack,
            holdToAttack && ScadrykSettings.PadHeld(0), gamepadAttack, gamepadAttackArmed);
        TryStartBufferedAttack(keyboardAttackArmed || gamepadAttackArmed);
        if (keyboardPulse || mousePulse || gamepadPulse) pulseBufferedUntil = Time.time + ShockwaveBufferWindow;
        TryStartBufferedShockwave();
        if (keyboardCrescent || gamepadCrescent) UseAbility(0);
        if (keyboardSaltburst || gamepadSaltburst) UseAbility(1);
        if (keyboardTidebreaker || gamepadTidebreaker) UseAbility(2);
        for (int ability = 0; ability < abilityBufferedUntil.Length; ability++) TryStartBufferedAbility(ability);
        if ((keyboardInteract || gamepadInteract) && director != null) director.TryInteract(transform.position);

        UpdateSprite();
    }

    private void FixedUpdate()
    {
        if (terrainZones.RemoveWhere(zone => zone == null || !zone.isActiveAndEnabled) > 0) RefreshTerrainSpeed();
        bool paused = director != null && director.IsPaused;
        if (!CanMeasureActivePlay(isDying, paused)) { BodyVelocity = Vector2.zero; return; }
        TrackFootstep();
        if (director != null)
        {
            if ((ActiveTerrain & TerrainContact.CoastalCurrent) != 0) director.RecordCoastalCurrentExposure(Time.fixedDeltaTime);
            if ((ActiveTerrain & TerrainContact.ShallowWater) != 0) director.RecordShallowWaterExposure(Time.fixedDeltaTime);
            if ((ActiveTerrain & TerrainContact.SaltWind) != 0) director.RecordSaltCrosswindExposure(Time.fixedDeltaTime);
        }
        if (Time.time < dashEndsAt)
        {
            BodyVelocity = dashDirection * DashSpeedForStep(dashSpeed, dashEndsAt - Time.time, Time.fixedDeltaTime);
            dashVelocityApplied = true;
            return;
        }
        if (Time.time < impactKnockbackUntil)
        {
            dashVelocityApplied = false;
            BodyVelocity = impactKnockbackVelocity;
            return;
        }
        float rootScale = IsRooted ? 0.52f : HasSaltCrust ? SaltCrustSlowScale : 1f;
        Vector2 targetVelocity = ResolveTerrainTargetVelocity(moveInput, moveSpeed, terrainSpeedScale, terrainFlowVelocity, rootScale);
        BodyVelocity = dashVelocityApplied ? targetVelocity :
            Vector2.MoveTowards(BodyVelocity, targetVelocity, acceleration * Time.fixedDeltaTime);
        dashVelocityApplied = false;
    }

    private void TrackFootstep()
    {
        Vector2 position = body.position;
        bool walking = moveInput.sqrMagnitude > 0.025f && Time.time >= dashEndsAt &&
            Time.time >= impactKnockbackUntil && !dashVelocityApplied;
        if (walking && walkedLastPhysicsStep)
        {
            footstepTravel += FootstepProgress(position - previousFootstepPosition, moveInput);
            if (footstepTravel >= FootstepSpacing)
            {
                footstepTravel -= FootstepSpacing;
                bool wet = (ActiveTerrain & (TerrainContact.ShallowWater | TerrainContact.CoastalCurrent)) != 0;
                ScadrykAudio.Play(ScadrykAudio.FootstepCueFor(director != null ? director.PhaseIndex : 0, wet));
            }
        }
        else if (!walking) footstepTravel = 0f;
        walkedLastPhysicsStep = walking;
        previousFootstepPosition = position;
    }

    internal static float FootstepProgress(Vector2 displacement, Vector2 walkDirection) =>
        Mathf.Clamp(Vector2.Dot(displacement, walkDirection.normalized), 0f, 0.35f);

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.TryGetComponent<ScadrykTerrainZone>(out var zone) || !terrainZones.Add(zone)) return;
        RefreshTerrainSpeed();
        if (director != null) director.ShowTerrainHint(zone.HintKey, zone.EntryHint);
        if (director != null && zone.HintKey == ScadrykTerrainZone.CoastalCurrentKey) director.RecordCoastalCurrentEntry();
        if (zone.EntryCue.HasValue)
        {
            ScadrykAudio.Play(zone.EntryCue.Value);
            zone.ConsumeEntryCue();
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.TryGetComponent<ScadrykTerrainZone>(out var zone) || !terrainZones.Remove(zone)) return;
        RefreshTerrainSpeed();
    }

    private void RefreshTerrainSpeed()
    {
        terrainSpeedScale = 1f;
        terrainFlowVelocity = Vector2.zero;
        ActiveTerrain = TerrainContact.None;
        foreach (ScadrykTerrainZone zone in terrainZones)
        {
            if (zone == null || !zone.isActiveAndEnabled) continue;
            terrainSpeedScale = Mathf.Min(terrainSpeedScale, zone.MovementScale);
            terrainFlowVelocity = ScadrykTerrainZone.CombineFlow(terrainFlowVelocity, zone.FlowVelocity);
            ActiveTerrain |= zone.HintKey switch
            {
                ScadrykTerrainZone.ShallowWaterKey => TerrainContact.ShallowWater,
                ScadrykTerrainZone.SaltDriftKey => TerrainContact.SaltWind,
                ScadrykTerrainZone.CoastalCurrentKey => TerrainContact.CoastalCurrent,
                _ => TerrainContact.None
            };
        }
    }

    internal static Vector2 ResolveTerrainTargetVelocity(Vector2 input, float speed, float terrainScale, Vector2 flow, float rootedScale = 1f) =>
        Vector2.ClampMagnitude(input, 1f) * (Mathf.Max(0f, speed) * Mathf.Clamp(terrainScale, 0.4f, 1f) * Mathf.Clamp(rootedScale, 0f, 1f)) +
        Vector2.ClampMagnitude(flow, ScadrykTerrainZone.MaximumFlowSpeed);

    internal static bool CanMeasureActivePlay(bool isDying, bool isPaused) => !isDying && !isPaused;

    private void UpdateAim(bool keyboardAction, bool gamepadAction, bool keyboardMovement, bool gamepadMovement, Vector2 moveStick)
    {
        Vector3 pointerPosition = Input.mousePosition;
        bool mouseMoved = pointerPosition != lastMousePosition;
        lastMousePosition = pointerPosition;
        Vector2 aimStick = NormalizeGamepadAimStick(ScadrykSettings.ReadGamepadStick("Scadryk Aim X", "Scadryk Aim Y"));
        bool aimStickActive = aimStick.sqrMagnitude > GamepadAimActivationMagnitude * GamepadAimActivationMagnitude;
        usingGamepadAim = ResolveGamepadAimDevice(usingGamepadAim, keyboardAction, gamepadAction,
            mouseMoved, aimStickActive, keyboardMovement, gamepadMovement, Time.time < aimDeviceClaimUntil);
        if (keyboardAction != gamepadAction) aimDeviceClaimUntil = Time.time + BasicAttackBufferWindow;
        if (!usingGamepadAim) hasIndependentGamepadAim = false;
        if (director != null && (keyboardAction || gamepadAction || mouseMoved || aimStickActive || keyboardMovement || gamepadMovement))
            director.RecordInputMode(usingGamepadAim ? "gamepad" : "keyboard_mouse");

        if (usingGamepadAim)
        {
            hasIndependentGamepadAim |= aimStickActive;
            liveAim = ResolveGamepadFacing(liveAim, aimStick, moveStick,
                hasIndependentGamepadAim, ScadrykSettings.GamepadAimFollowsMovement);
        }
        else
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector2 aim = (Vector2)cam.ScreenToWorldPoint(pointerPosition) - body.position;
                if (aim.sqrMagnitude > 0.03f) liveAim = aim.normalized;
            }
        }
        if (CanUpdateAim(Time.time, aimLockedUntil)) facing = liveAim;
    }

    internal static bool ResolveGamepadAimDevice(bool usingGamepad, bool keyboardAction, bool gamepadAction,
        bool mouseMoved, bool aimStickActive, bool keyboardMovement, bool gamepadMovement, bool actionClaimActive)
    {
        if (keyboardAction != gamepadAction) return gamepadAction;
        if (mouseMoved) return false;
        if (actionClaimActive) return usingGamepad;
        if (aimStickActive) return true;
        if (keyboardMovement != gamepadMovement) return gamepadMovement;
        return usingGamepad;
    }

    internal static Vector2 ResolveGamepadFacing(Vector2 lastFacing, Vector2 aimStick, Vector2 moveStick,
        bool hasIndependentAim, bool followsMovement = false)
    {
        float aimThresholdSquared = GamepadAimActivationMagnitude * GamepadAimActivationMagnitude;
        if (aimStick.sqrMagnitude > aimThresholdSquared) return aimStick.normalized;
        if ((!hasIndependentAim || followsMovement) && moveStick.sqrMagnitude > aimThresholdSquared) return moveStick.normalized;
        return lastFacing.sqrMagnitude > 0.001f ? lastFacing.normalized : Vector2.right;
    }

    public void SetSpriteFrames(Sprite[] frames)
    {
        spriteFrames = frames;
        Transform visual = transform.Find("Animated visual");
        if (visual != null) sprite = visual.GetComponent<SpriteRenderer>();
        UpdateSprite();
    }

    private void UpdateSprite()
    {
        if (sprite == null) return;
        if (spriteFrames != null && spriteFrames.Length >= 16)
        {
            int row = Mathf.Abs(facing.x) > Mathf.Abs(facing.y) ? (facing.x < 0f ? 1 : 2) : (facing.y < 0f ? 0 : 3);
            int column = ShouldAdvanceWalkAnimation(BodyVelocity.magnitude) ? Mathf.FloorToInt(Time.time * 8f) % 4 : 0;
            sprite.sprite = spriteFrames[row * 4 + column];
        }
        bool invulnerableTint = Time.time < invulnerableUntil && (ScadrykSettings.ReduceFlash || Mathf.FloorToInt(Time.time * 18f) % 2 != 0);
        sprite.color = StatusTint(invulnerableTint, Time.time < rootedUntil, Time.time < saltCrustUntil, Time.time < impactKnockbackUntil);
    }

    internal static Color StatusTint(bool invulnerable, bool rooted, bool saltCrusted, bool knockedBack)
    {
        if (invulnerable) return new Color(0.45f, 0.85f, 1f);
        if (rooted) return new Color(0.72f, 0.92f, 0.56f);
        if (saltCrusted) return new Color(1f, 0.82f, 0.46f);
        if (knockedBack) return new Color(0.42f, 0.88f, 0.94f);
        return Color.white;
    }

    internal static bool ShouldAdvanceWalkAnimation(float actualSpeed) =>
        !float.IsNaN(actualSpeed) && !float.IsInfinity(actualSpeed) && actualSpeed > 0.15f;

    internal static bool InputBufferCanStart(float now, float bufferedUntil, float cooldownEndsAt) =>
        bufferedUntil > now && now >= cooldownEndsAt;
    internal static bool OffensiveBufferCanStart(float now, float bufferedUntil, float cooldownEndsAt,
        bool windingUp, float recoveryEndsAt, float dashEndsAt) =>
        OffensiveStateAt(now, windingUp, recoveryEndsAt, dashEndsAt) == OffensiveState.Ready &&
        InputBufferCanStart(now, bufferedUntil, cooldownEndsAt);

    internal static OffensiveState OffensiveStateAt(float now, bool windingUp, float recoveryEndsAt, float dashEndsAt)
    {
        if (windingUp) return OffensiveState.Windup;
        if (now < dashEndsAt) return OffensiveState.Dodging;
        if (now < recoveryEndsAt) return OffensiveState.Recovery;
        return OffensiveState.Ready;
    }

    private bool CanStartOffense(float bufferedUntil, float cooldownEndsAt) =>
        OffensiveBufferCanStart(Time.time, bufferedUntil, cooldownEndsAt, offensiveWindup != null,
            offensiveRecoveryUntil, dashEndsAt);

    internal static bool CanUpdateAim(float now, float lockUntil) => now >= lockUntil;
    internal static bool DashBufferCanStart(float now, float bufferedUntil, float cooldownEndsAt) =>
        InputBufferCanStart(now, bufferedUntil, cooldownEndsAt);
    internal static float DashInvulnerabilityUntil(float currentUntil, float dashEndsAt, float graceDuration) =>
        Mathf.Max(currentUntil, dashEndsAt + Mathf.Max(0f, graceDuration));

    internal static float DashSpeedForStep(float speed, float secondsLeft, float stepDuration) =>
        stepDuration > 0f ? speed * Mathf.Clamp01(secondsLeft / stepDuration) : 0f;

    internal static Vector2 ResolveDashDirection(Vector2 movement, Vector2 aim)
    {
        float threshold = GamepadAimActivationMagnitude;
        if (movement.sqrMagnitude > threshold * threshold) return movement.normalized;
        return aim.sqrMagnitude > 0.001f ? aim.normalized : Vector2.right;
    }

    private void TryStartBufferedDash()
    {
        if (!DashBufferCanStart(Time.time, dashBufferedUntil, nextDashAt))
        {
            if (Time.time >= dashBufferedUntil) dashBufferedUntil = 0f;
            return;
        }
        dashBufferedUntil = 0f;
        Dash();
    }

    internal static bool AttackHoldArmed(bool enabled, bool held, bool pressed, bool wasArmed) =>
        enabled && held && (pressed || wasArmed);

    private void TryStartBufferedAttack(bool holdingAttack)
    {
        float attackInputDeadline = holdingAttack ? float.PositiveInfinity : attackBufferedUntil;
        if (!CanStartOffense(attackInputDeadline, nextAttackAt))
        {
            if (Time.time >= attackBufferedUntil) attackBufferedUntil = 0f;
            return;
        }
        attackBufferedUntil = 0f;
        int comboStep = NextBasicAttackStep(lastBasicAttackStep, lastBasicAttackStep >= 0 && Time.time <= basicAttackComboUntil);
        lastBasicAttackStep = comboStep;
        basicAttackComboUntil = Time.time + BasicAttackComboWindow;
        float attackRangeForStep = attackRange * BasicAttackRangeScale(comboStep);
        float attackDamageForStep = attackDamage * BasicAttackDamageScale(comboStep);
        float windupForStep = BasicAttackWindupForStep(comboStep);
        Vector2 direction = facing;
        aimLockedUntil = Time.time + windupForStep + 0.04f;
        if (animator != null) animator.PlayWindup(direction, windupForStep);
        offensiveWindup = StartCoroutine(ResolveBasicAttack(direction, comboStep, attackDamageForStep, attackRangeForStep, windupForStep));
    }

    internal static int NextBasicAttackStep(int previousStep, bool comboActive)
    {
        if (!comboActive || previousStep < 0 || previousStep >= BasicAttackComboLength) return 0;
        return (previousStep + 1) % BasicAttackComboLength;
    }

    internal static float BasicAttackDamageScale(int step) => Mathf.Clamp(step, 0, BasicAttackComboLength - 1) == BasicAttackComboLength - 1 ? 1.5f : 1f;
    internal static float BasicAttackRangeScale(int step) => Mathf.Clamp(step, 0, BasicAttackComboLength - 1) switch
    {
        0 => 0.98f,
        1 => 1.04f,
        _ => 1.18f
    };
    internal static float BasicAttackCooldownScale(int step) => Mathf.Clamp(step, 0, BasicAttackComboLength - 1) == BasicAttackComboLength - 1 ? 1.55f : 1f;
    internal static float BasicAttackWindupForStep(int step) => Mathf.Clamp(step, 0, BasicAttackComboLength - 1) switch
    {
        0 => BasicAttackWindup,
        1 => 0.14f,
        _ => 0.2f
    };

    private IEnumerator ResolveBasicAttack(Vector2 direction, int comboStep, float damage, float range, float windup)
    {
        yield return new WaitForSeconds(windup);
        while (!isDying && director != null && director.IsPaused) yield return null;
        offensiveWindup = null;
        if (isDying) yield break;
        bool finisher = comboStep == BasicAttackComboLength - 1;
        float recovery = Mathf.Max(0.05f, attackCooldown * BasicAttackCooldownScale(comboStep) - windup);
        offensiveRecoveryUntil = nextAttackAt = Time.time + recovery;
        ScadrykAudio.Play(ScadrykCue.Sword);
        if (animator != null) animator.PlayActionImpact(direction, recovery, finisher);
        ScadrykEffects.Slash(transform.position, direction, range, finisher);
        Vector2 footprint = ScadrykEffects.PlayerSlashFootprint(range);
        int hitCount = CollectAttackHits(transform.position, footprint.x + footprint.y);
        bool hitEnemy = false;
        bool exposureFeedback = false;
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = attackHits[i];
            if (hit == null) continue;
            if (!hit.TryGetComponent<ScadrykEnemyHealth>(out var enemy) || enemy.Health <= 0f) continue;
            if (!WithinVisualFootprint(enemy.transform.position, transform.position, direction, ScadrykEffects.PlayerSlashForwardOffset, footprint, EnemyCollisionRadius(enemy))) continue;
            if (ScadrykCombatRules.WorldBlocks(transform.position, enemy.transform.position)) continue;
            exposureFeedback = ApplyAttackDamage(enemy, damage, exposureFeedback);
            if (finisher) enemy.ApplyBasicFinisherStagger(transform.position, direction);
            if (!hitEnemy)
                ScadrykEffects.Burst(enemy.transform.position, new Color(1f, 0.84f, 0.46f, 0.68f), finisher ? 0.85f : 0.56f);
            hitEnemy = true;
        }
        if (hitEnemy)
        {
            if (director != null) director.RecordFirstRoomCut();
            ScadrykAudio.Play(finisher ? ScadrykCue.PlayerFinisher : ScadrykCue.PlayerStrike);
        }
    }

    private void Dash()
    {
        if (Time.time < nextDashAt) return;
        CancelOffensiveWindup();
        impactKnockbackUntil = 0f;
        impactKnockbackVelocity = Vector2.zero;
        dashDirection = ResolveDashDirection(moveInput, liveAim);
        dashEndsAt = Time.time + dashDuration;
        nextDashAt = Time.time + dashCooldown;
        invulnerableUntil = DashInvulnerabilityUntil(invulnerableUntil, dashEndsAt, DashPostInvulnerabilityGrace);
        if (director != null) director.RecordFirstRoomDodge();
        ScadrykAudio.Play(ScadrykCue.Dash);
        if (animator != null) animator.PlayDash(dashDirection);
        ScadrykEffects.Burst(transform.position, new Color(0.55f, 0.85f, 1f, 0.75f), 0.75f);
    }

    private void CancelOffensiveWindup()
    {
        if (offensiveWindup == null) return;
        StopCoroutine(offensiveWindup);
        offensiveWindup = null;
        aimLockedUntil = 0f;
        lastBasicAttackStep = -1;
        basicAttackComboUntil = 0f;
        if (animator != null) animator.CancelWindup();
    }

    private void TryStartBufferedShockwave()
    {
        if (!CanStartOffense(pulseBufferedUntil, nextShockwaveAt))
        {
            if (Time.time >= pulseBufferedUntil) pulseBufferedUntil = 0f;
            return;
        }
        pulseBufferedUntil = 0f;
        Vector2 direction = facing;
        aimLockedUntil = Time.time + ShockwaveWindup + 0.04f;
        if (animator != null) animator.PlayWindup(direction, ShockwaveWindup);
        offensiveWindup = StartCoroutine(ResolveShockwave(direction));
    }

    private IEnumerator ResolveShockwave(Vector2 direction)
    {
        yield return new WaitForSeconds(ShockwaveWindup);
        while (!isDying && director != null && director.IsPaused) yield return null;
        offensiveWindup = null;
        if (isDying) yield break;
        nextShockwaveAt = Time.time + shockwaveCooldown;
        offensiveRecoveryUntil = Time.time + ShockwaveRecovery;
        if (director != null) director.TryPulseAnchor(transform.position);
        ScadrykAudio.Play(ScadrykCue.Pulse);
        if (animator != null) animator.PlayActionImpact(direction, ShockwaveRecovery);
        ScadrykEffects.PlayerPulse(transform.position, shockwaveRadius);
        ShakeCamera(0.055f);
        int hitCount = CollectAttackHits(transform.position, shockwaveRadius);
        bool exposureFeedback = false;
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = attackHits[i];
            if (hit != null && hit.TryGetComponent<ScadrykEnemyHealth>(out var enemy))
                exposureFeedback = ApplyAttackDamage(enemy, shockwaveDamage, exposureFeedback);
        }
    }

    private void UseAbility(int index)
    {
        if (!HasAbility(index))
        {
            if (director != null) director.ShowAbilityLocked(index);
            return;
        }
        abilityBufferedUntil[index] = Time.time + AbilityBufferWindow;
        TryStartBufferedAbility(index);
    }

    private void TryStartBufferedAbility(int index)
    {
        if (index < 0 || index >= abilityBufferedUntil.Length) return;
        if (!CanStartOffense(abilityBufferedUntil[index], abilityReadyAt[index]))
        {
            if (Time.time >= abilityBufferedUntil[index]) abilityBufferedUntil[index] = 0f;
            return;
        }
        abilityBufferedUntil[index] = 0f;

        float radius;
        float damage;
        if (index == 0)
        {
            radius = 3.6f; damage = 72f;
        }
        else if (index == 1)
        {
            radius = SaltburstAbilityRadius; damage = 82f;
        }
        else
        {
            radius = 7.6f; damage = 120f;
        }

        ScadrykAudio.Play(ScadrykCue.Power);
        Vector2 direction = facing;
        aimLockedUntil = Time.time + AbilityWindupFor(index) + 0.04f;
        if (animator != null) animator.PlayWindup(direction, AbilityWindupFor(index));
        offensiveWindup = StartCoroutine(ResolveAbility(index, direction, radius, damage));
    }

    private IEnumerator ResolveAbility(int index, Vector2 direction, float radius, float damage)
    {
        yield return new WaitForSeconds(AbilityWindupFor(index));
        while (!isDying && director != null && director.IsPaused) yield return null;
        offensiveWindup = null;
        if (isDying) yield break;
        abilityReadyAt[index] = Time.time + AbilityCooldownFor(index, HasPowerEcho(index));
        if (director != null) director.RecordPowerUse(index);
        offensiveRecoveryUntil = Time.time + AbilityRecoveryFor(index);
        Vector2 origin = transform.position;
        if (director != null)
        {
            director.TryPracticePower(index, origin, direction);
            director.TryRevealSecret(index, origin, direction);
        }
        if (index == 0) ScadrykEffects.AbilityCrescent(origin, direction);
        else if (index == 1) ScadrykEffects.AbilitySaltburst(origin, ScadrykEffects.AbilitySaltburstVisualDiameter(radius));
        else ScadrykEffects.AbilityTidebreaker(origin, direction);
        ScadrykAudio.Play(ScadrykAudio.AbilityImpactCue(index));
        if (animator != null) animator.PlayActionImpact(direction, AbilityRecoveryFor(index));
        ShakeCamera(index == 2 ? 0.12f : 0.075f);
        int hitCount = CollectAttackHits(origin, radius);
        bool exposureFeedback = false;
        float closestEffectDistance = float.PositiveInfinity;
        Vector2 effectPosition = Vector2.zero;
        Vector2 effectDirection = direction;
        bool confirmCombo = false;
        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = attackHits[i];
            if (hit == null) continue;
            if (!hit.TryGetComponent<ScadrykEnemyHealth>(out var enemy)) continue;
            Vector2 toEnemy = (Vector2)enemy.transform.position - origin;
            float enemyRadius = EnemyCollisionRadius(enemy);
            if ((index == 0 || index == 2) && !AbilityFootprintContainsPoint(index, enemy.transform.position, origin, direction, enemyRadius)) continue;
            if (AbilityPathIsBlocked(index, origin, enemy.transform.position)) continue;
            exposureFeedback = ApplyAttackDamage(enemy, damage, exposureFeedback);
            bool comboApplied = false;
            if (index == 0) comboApplied = enemy.ApplyCrescentControl();
            else if (index == 1) enemy.ApplySaltExposure(HasPowerEcho(index));
            else enemy.ApplyTidePush(toEnemy, HasPowerEcho(index));

            float distance = toEnemy.sqrMagnitude;
            bool effectApplied = index == 0 ? enemy.IsStaggered :
                index == 1 ? enemy.IsExposed : enemy.IsKnockedBack && !enemy.IsBoss && distance > 0.01f;
            if (!effectApplied || (confirmCombo && !comboApplied)) continue;
            if (comboApplied == confirmCombo && distance >= closestEffectDistance) continue;
            closestEffectDistance = distance;
            confirmCombo = comboApplied;
            effectPosition = enemy.transform.position;
            if (index == 2) effectDirection = toEnemy.normalized;
        }
        if (!float.IsPositiveInfinity(closestEffectDistance))
            ScadrykEffects.ConfirmTacticalPower(index, effectPosition, effectDirection, confirmCombo);
    }

    internal static bool ApplyAttackDamage(ScadrykEnemyHealth enemy, float damage, bool exposureFeedback)
    {
        bool showExposureHit = !exposureFeedback && enemy.Health > 0f && enemy.IsExposed && ScadrykCombatRules.IsValidDamageAmount(damage);
        Vector2 position = enemy.transform.position;
        enemy.TakeDamage(damage);
        if (showExposureHit) ScadrykEffects.SaltExposureHit(position);
        return exposureFeedback || showExposureHit;
    }

    private int CollectAttackHits(Vector2 origin, float radius)
    {
        attackHits.Clear();
        return Physics2D.OverlapCircle(origin, radius, attackHitFilter, attackHits);
    }

    private static float EnemyCollisionRadius(ScadrykEnemyHealth enemy)
    {
        return enemy != null ? enemy.CollisionRadius : 0f;
    }

    internal static bool WithinVisualFootprint(Vector2 target, Vector2 origin, Vector2 direction, float forwardCenter, Vector2 size, float targetRadius = 0f)
    {
        Vector2 forward = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right;
        Vector2 offset = target - origin;
        float along = Vector2.Dot(offset, forward);
        float across = Mathf.Abs(offset.x * -forward.y + offset.y * forward.x);
        return Mathf.Abs(along - forwardCenter) <= size.x * 0.5f + targetRadius && across <= size.y * 0.5f + targetRadius;
    }

    internal static bool AbilityFootprintContainsPoint(int index, Vector2 target, Vector2 origin, Vector2 direction, float targetRadius = 0f)
    {
        if (index == 0) return WithinVisualFootprint(target, origin, direction, 1.05f, new Vector2(4.1f, 2.8f), targetRadius);
        if (index == 1) return Vector2.Distance(target, origin) <= SaltburstAbilityRadius + targetRadius;
        if (index == 2) return WithinVisualFootprint(target, origin, direction, 2.7f, new Vector2(7.4f, 4.4f), targetRadius);
        return false;
    }

    internal static bool AbilityPathIsBlocked(int index, Vector2 origin, Vector2 target) =>
        (index == 0 || index == 2) && ScadrykCombatRules.WorldBlocks(origin, target);

    internal static string NormalizeDamageSourceLabel(string sourceLabel) =>
        string.IsNullOrWhiteSpace(sourceLabel) ? null : sourceLabel.Trim();

    public bool TakeDamage(float amount, string sourceLabel = null)
    {
        if (!ScadrykCombatRules.IsValidDamageAmount(amount) || isDying || Time.time < invulnerableUntil ||
            (director != null && director.IsPaused)) return false;
        lastDamageSource = NormalizeDamageSourceLabel(sourceLabel);
        lastDamageAt = Time.time;
        if (director != null) director.RecordPlayerHitTaken();
        health -= amount;
        ScadrykAudio.Play(ScadrykCue.Hurt);
        invulnerableUntil = Time.time + 0.62f;
        if (animator != null) animator.PlayHit(-facing);
        ShakeCamera(0.095f);
        ScadrykEffects.Burst(transform.position, new Color(1f, 0.27f, 0.2f, 0.7f), 0.8f);
        if (health <= 0f)
        {
            health = 0f;
            isDying = true;
            CancelOffensiveWindup();
            if (director != null) director.RecordPlayerDeath();
            BodyVelocity = Vector2.zero;
            if (animator != null) animator.PlayDeath();
            pendingRespawn = StartCoroutine(RespawnAfterDeath());
        }
        return true;
    }

    private IEnumerator RespawnAfterDeath()
    {
        yield return new WaitForSeconds(DeathRespawnDelay);
        pendingRespawn = null;
        if (director != null) director.RestartCurrentRoom();
    }

    private static void ShakeCamera(float strength)
    {
        if (ScadrykSettings.ReduceShake) return;
        Camera camera = Camera.main;
        if (camera == null) return;
        ScadrykCameraFollow follow = camera.GetComponent<ScadrykCameraFollow>();
        if (follow != null) follow.Shake(strength, 0.24f);
    }

    public void RestoreHealth(float amount) => health = ScadrykCombatRules.ApplyHealing(health, maxHealth, amount);
    public void ResetAbilities()
    {
        System.Array.Clear(learnedAbilities, 0, learnedAbilities.Length);
        System.Array.Clear(powerEchoes, 0, powerEchoes.Length);
        System.Array.Clear(abilityReadyAt, 0, abilityReadyAt.Length);
        System.Array.Clear(abilityBufferedUntil, 0, abilityBufferedUntil.Length);
        aimLockedUntil = 0f;
    }
    public void ResetCombatCooldowns()
    {
        dashEndsAt = nextDashAt = nextAttackAt = nextShockwaveAt = 0f;
        dashVelocityApplied = false;
        dashBufferedUntil = attackBufferedUntil = pulseBufferedUntil = 0f;
        lastBasicAttackStep = -1;
        basicAttackComboUntil = 0f;
        System.Array.Clear(abilityReadyAt, 0, abilityReadyAt.Length);
        System.Array.Clear(abilityBufferedUntil, 0, abilityBufferedUntil.Length);
        aimLockedUntil = 0f;
    }
    public void ApplyRootSlow(float duration) => rootedUntil = Mathf.Max(rootedUntil, Time.time + duration);
    public void ApplySaltCrustSlow(float duration) => saltCrustUntil = Mathf.Max(saltCrustUntil, Time.time + duration);
    internal static Vector2 KnockbackVelocityFrom(Vector2 target, Vector2 source, float strength)
    {
        Vector2 away = target - source;
        if (away.sqrMagnitude < 0.001f) away = Vector2.up;
        return away.normalized * Mathf.Max(0f, strength);
    }
    public void ApplyImpactKnockback(Vector2 source, float strength, float duration)
    {
        if (isDying || (director != null && director.IsPaused)) return;
        impactKnockbackVelocity = KnockbackVelocityFrom(transform.position, source, strength);
        impactKnockbackUntil = Mathf.Max(impactKnockbackUntil, Time.time + Mathf.Max(0f, duration));
    }
    public void SetPortalTransitPose(Vector2 position, float visibility)
    {
        BodyVelocity = Vector2.zero;
        body.position = position;
        if (animator != null) animator.SetPortalScale(visibility);
    }
    public void ResetForRoom(Vector2 position)
    {
        if (pendingRespawn != null) StopCoroutine(pendingRespawn);
        pendingRespawn = null;
        CancelOffensiveWindup();
        offensiveRecoveryUntil = dashEndsAt = 0f;
        dashVelocityApplied = false;
        keyboardAttackArmed = gamepadAttackArmed = false;
        health = maxHealth;
        lastDamageAt = float.NegativeInfinity;
        rootedUntil = 0f;
        saltCrustUntil = impactKnockbackUntil = 0f;
        impactKnockbackVelocity = Vector2.zero;
        dashBufferedUntil = attackBufferedUntil = pulseBufferedUntil = 0f;
        System.Array.Clear(abilityBufferedUntil, 0, abilityBufferedUntil.Length);
        aimLockedUntil = 0f;
        facing = liveAim = Vector2.right;
        dashDirection = Vector2.zero;
        lastBasicAttackStep = -1;
        basicAttackComboUntil = 0f;
        terrainZones.Clear();
        RefreshTerrainSpeed();
        walkedLastPhysicsStep = false;
        footstepTravel = 0f;
        aimDeviceClaimUntil = 0f;
        isDying = false;
        invulnerableUntil = Time.time + 1f;
        transform.position = position;
        BodyVelocity = Vector2.zero;
        if (animator != null)
        {
            animator.SetPortalScale(1f);
            animator.ResetPose();
        }
    }
}
