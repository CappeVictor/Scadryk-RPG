using UnityEngine;

/// <summary>Lightweight hit and dash visuals made from Unity's built-in white sprite.</summary>
public static class ScadrykEffects
{
    public const int SecondaryVisualLimit = 24;
    private const int MaxSecondaryVisuals = SecondaryVisualLimit;
    private static readonly System.Collections.Generic.List<ScadrykTimedVisual> SecondaryVisuals = new System.Collections.Generic.List<ScadrykTimedVisual>(MaxSecondaryVisuals);
    public static int SecondaryVisualCount
    {
        get
        {
            for (int i = SecondaryVisuals.Count - 1; i >= 0; i--)
                if (SecondaryVisuals[i] == null) SecondaryVisuals.RemoveAt(i);
            return SecondaryVisuals.Count;
        }
    }
    private static Sprite whiteSprite;
    private static Material ringMaterial;
    private static Sprite rootThornSprite;
    private static Sprite saltShardSprite;
    private static Sprite bellWaveSprite;
    private static Sprite shelterBoundarySprite;
    private static Sprite playerSlashSprite;
    private static Sprite playerPulseSprite;
    private static Sprite softShadowSprite;
    private static Sprite verdantCrescentSprite, saltburstSprite, tidebreakerSprite, voidburstSprite;
    internal const float PlayerSlashForwardOffset = 0.82f;
    internal static Vector2 PlayerSlashFootprint(float length) => new Vector2(length * 1.65f, length * 0.88f);
    internal static float FlashAlphaScale(bool reduceFlash) => reduceFlash ? 0.48f : 1f;
    internal static float FlashDiameterScale(bool reduceFlash) => reduceFlash ? 0.8f : 1f;
    internal static bool ShouldReduceEffectFlash(bool reduceFlash, bool dangerWarning) => reduceFlash && !dangerWarning;
    internal static Color EffectFlashColor(Color color, bool reduceFlash, bool dangerWarning) =>
        ApplyReducedFlash(color, ShouldReduceEffectFlash(reduceFlash, dangerWarning));
    internal static float DashAfterimageInterval(bool reduceFlash) => reduceFlash ? 0.18f : 0.09f;
    internal static float AfterimageLifetime(bool reduceFlash) => reduceFlash ? 0.13f : 0.23f;
    internal static Color ApplyReducedFlash(Color color, bool reduceFlash) { if (reduceFlash) color.a *= FlashAlphaScale(true); return color; }
    internal static float FlashExpansionScale(float progress, bool reduceFlash) =>
        Mathf.Lerp(reduceFlash ? 0.94f : 0.72f, reduceFlash ? 1.06f : 1.32f, Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI * 0.5f));
    internal static int DeathBurstMoteCount(bool boss, bool reduceFlash) => reduceFlash ? (boss ? 3 : 2) : (boss ? 6 : 3);
    internal static float DangerWarningWidth(float width) => width * (ScadrykSettings.HighContrastWarnings ? 1.4f : 1f);
    internal static Color DangerWarningColor(Color color)
    {
        if (!ScadrykSettings.HighContrastWarnings) return color;
        Color highContrast = Color.Lerp(color, Color.white, 0.55f);
        highContrast.a = Mathf.Max(color.a, 0.98f);
        return highContrast;
    }
    internal static Color DangerWarningTint(Color color, bool dangerWarning) => dangerWarning ? DangerWarningColor(color) : color;
    public static Sprite WhiteSprite
    {
        get
        {
            if (whiteSprite == null) whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            return whiteSprite;
        }
    }

    public static Sprite SaltShardSprite => LoadEffectSprite("AttackSaltShard", 600f, ref saltShardSprite);
    public static Sprite RootThrustSprite => LoadEffectSprite("AttackRootThorns", 300f, ref rootThornSprite);
    public static Sprite BellPulseSprite => LoadEffectSprite("AttackBellWave", 600f, ref bellWaveSprite);
    public static Sprite VerdantCrescentSprite => LoadEffectSprite("AbilityVerdantCrescent", 600f, ref verdantCrescentSprite);
    public static Sprite SaltburstSprite => LoadEffectSprite("AbilitySaltburst", 600f, ref saltburstSprite);
    public static Sprite TidebreakerSprite => LoadEffectSprite("AbilityTidebreaker", 600f, ref tidebreakerSprite);
    public static Sprite VoidburstSprite => LoadEffectSprite("FinalBossVoidburst", 600f, ref voidburstSprite);
    public static Sprite SoftShadowSprite
    {
        get
        {
            if (softShadowSprite != null) return softShadowSprite;
            const int width = 128, height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float dx = ((x + 0.5f) - width * 0.5f) / (width * 0.5f);
                float dy = ((y + 0.5f) - height * 0.5f) / (height * 0.5f);
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = (1f - Mathf.SmoothStep(0.28f, 1f, radius)) * 0.48f;
                texture.SetPixel(x, y, new Color(0.008f, 0.014f, 0.02f, alpha));
            }
            texture.Apply();
            softShadowSprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 64f);
            softShadowSprite.name = "Generated soft contact shadow";
            return softShadowSprite;
        }
    }
    private static Sprite PlayerSlashSprite => LoadEffectSprite("AttackPlayerSlash", 600f, ref playerSlashSprite);
    private static Sprite PlayerPulseSprite => LoadEffectSprite("AttackPlayerPulse", 600f, ref playerPulseSprite);

    internal static bool RequiredCombatArtIsLoaded => RootThrustSprite != null && SaltShardSprite != null &&
        BellPulseSprite != null && PlayerSlashSprite != null && PlayerPulseSprite != null &&
        VerdantCrescentSprite != null && SaltburstSprite != null && TidebreakerSprite != null && VoidburstSprite != null;

    private static void RegisterSecondary(GameObject effect)
    {
        ScadrykTimedVisual visual = effect.GetComponent<ScadrykTimedVisual>();
        for (int i = SecondaryVisuals.Count - 1; i >= 0; i--)
            if (SecondaryVisuals[i] == null) SecondaryVisuals.RemoveAt(i);

        if (SecondaryVisuals.Count >= MaxSecondaryVisuals)
        {
            ScadrykTimedVisual oldest = SecondaryVisuals[0];
            SecondaryVisuals.RemoveAt(0);
            if (oldest != null)
            {
                oldest.gameObject.SetActive(false);
                Object.Destroy(oldest.gameObject);
            }
        }

        if (visual != null) SecondaryVisuals.Add(visual);
    }

    public static void Burst(Vector2 position, Color color, float diameter)
    {
        bool reduceFlash = ScadrykSettings.ReduceFlash;
        color.a *= FlashAlphaScale(reduceFlash);
        float size = diameter * FlashDiameterScale(reduceFlash);
        Create(position, color, size, size, reduceFlash ? 0.34f : 0.26f);
    }
    public static void Afterimage(SpriteRenderer source, Color color)
    {
        if (source == null || source.sprite == null) return;
        bool reduceFlash = ScadrykSettings.ReduceFlash;
        color = ApplyReducedFlash(color, reduceFlash);
        var ghost = new GameObject("Motion afterimage");
        ghost.transform.position = source.transform.position;
        ghost.transform.rotation = source.transform.rotation;
        ghost.transform.localScale = source.transform.lossyScale;
        var renderer = ghost.AddComponent<SpriteRenderer>();
        renderer.sprite = source.sprite;
        renderer.flipX = source.flipX;
        renderer.sortingOrder = source.sortingOrder - 1;
        renderer.color = color;
        ghost.AddComponent<ScadrykTimedVisual>().Initialize(AfterimageLifetime(reduceFlash), color, false);
        RegisterSecondary(ghost);
    }

    public static void DeathBurst(Vector2 position, Color color, bool boss)
    {
        bool reduceFlash = ScadrykSettings.ReduceFlash;
        int count = DeathBurstMoteCount(boss, reduceFlash);
        Color moteColor = color;
        moteColor.a *= FlashAlphaScale(reduceFlash);
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float moteSize = (boss ? 0.25f : 0.15f) * FlashDiameterScale(reduceFlash);
            GameObject mote = Create(position + direction * 0.25f, moteColor, moteSize, moteSize, 0.5f);
            mote.AddComponent<ScadrykEffectDrift>().Initialize(direction * (boss ? 3f : 1.8f) * (reduceFlash ? 0.65f : 1f));
        }
        Burst(position, color, boss ? 2.1f : 0.95f);
    }

    public static GameObject ReleaseEcho(Sprite echoSprite, Vector2 position, Color color)
    {
        GameObject echo = CreateSpriteEffect(echoSprite ?? WhiteSprite, position, new Vector2(0.78f, 0.92f), color,
            1.2f, "Liberated echo memory");
        echo.AddComponent<ScadrykEffectDrift>().Initialize(Vector2.up * 0.85f);
        return echo;
    }

    public static void Slash(Vector2 position, Vector2 direction, float length, bool finisher = false)
    {
        Vector2 footprint = PlayerSlashFootprint(length);
        Color slashTint = finisher ? new Color(1f, 0.78f, 0.32f, 0.95f) : Color.white;
        float lifetime = finisher ? 0.22f : 0.16f;
        Sprite slashSprite = PlayerSlashSprite;
        if (slashSprite != null)
        {
            GameObject spriteEffect = CreateSpriteEffect(slashSprite, position + direction * PlayerSlashForwardOffset, footprint, slashTint, lifetime, finisher ? "Player sword finisher arc" : "Player sword arc", true);
            spriteEffect.transform.right = direction;
            spriteEffect.GetComponent<ScadrykTimedVisual>().SetSpin(finisher ? -310f : -230f);
            return;
        }
        if (!finisher) slashTint = new Color(1f, 0.82f, 0.42f, 0.85f);
        slashTint = EffectFlashColor(slashTint, ScadrykSettings.ReduceFlash, false);
        GameObject go = Create(position + direction * PlayerSlashForwardOffset, slashTint, footprint.x, footprint.y, lifetime);
        go.transform.right = direction;
    }

    internal static float PlayerPulseDiameter(float hitRadius) => hitRadius * 2f;
    internal static float AbilitySaltburstVisualDiameter(float hitRadius) => hitRadius * 2f;

    public static void PlayerPulse(Vector2 position, float hitRadius)
    {
        float diameter = PlayerPulseDiameter(hitRadius);
        Sprite pulseSprite = PlayerPulseSprite;
        if (pulseSprite == null)
        {
            Burst(position, new Color(0.3f, 0.85f, 0.8f, 0.8f), diameter);
            return;
        }
        CreateSpriteEffect(pulseSprite, position, Vector2.one * diameter, Color.white, 0.3f, "Player special pulse", true);
    }

    public static void AbilityCrescent(Vector2 position, Vector2 direction)
    {
        Sprite art = VerdantCrescentSprite ?? PlayerSlashSprite;
        if (art == null) { Slash(position, direction, 2.7f); return; }
        GameObject effect = CreateSpriteEffect(art, position + direction * 1.05f, new Vector2(4.1f, 2.8f), Color.white, 0.34f, "Verdant Crescent ability", true);
        effect.transform.right = direction;
        effect.AddComponent<ScadrykEffectDrift>().Initialize(direction * 3f);
    }

    public static void AbilitySaltburst(Vector2 position, float diameter)
    {
        Sprite art = SaltburstSprite ?? PlayerPulseSprite;
        if (art == null) { Burst(position, new Color(1f, 0.78f, 0.38f, 0.9f), diameter); return; }
        CreateSpriteEffect(art, position, Vector2.one * diameter, Color.white, 0.48f, "Saltburst ability", true);
    }

    public static void AbilityTidebreaker(Vector2 position, Vector2 direction)
    {
        Sprite art = TidebreakerSprite ?? PlayerPulseSprite;
        if (art == null) { GroundLane(position + direction * 2f, direction, 7f, 2.6f, new Color(0.3f, 0.85f, 0.95f, 0.9f), 0.4f); return; }
        GameObject effect = CreateSpriteEffect(art, position + direction * 2.7f, new Vector2(7.4f, 4.4f), Color.white, 0.52f, "Tidebreaker ability", true);
        effect.transform.right = direction;
        effect.AddComponent<ScadrykEffectDrift>().Initialize(direction * 4f);
    }

    internal static void ConfirmTacticalPower(int power, Vector2 position, Vector2 pushDirection, bool saltCrescentCombo)
    {
        Color tint = power == 0 ? new Color(0.58f, 0.94f, 0.65f, 0.78f) :
            power == 1 ? new Color(1f, 0.72f, 0.4f, 0.78f) : new Color(0.44f, 0.86f, 1f, 0.78f);
        Vector2 size = power == 0 ? new Vector2(0.52f, 0.11f) :
            power == 1 ? Vector2.one * 0.24f : new Vector2(0.65f, 0.15f);
        if (saltCrescentCombo)
        {
            tint = new Color(0.96f, 0.88f, 0.48f, 0.86f);
            size = new Vector2(0.76f, 0.14f);
        }
        Vector2 offset = power == 2 ? pushDirection * 0.55f : Vector2.up * 0.48f;
        GameObject marker = Create(position + offset, EffectFlashColor(tint, ScadrykSettings.ReduceFlash, false),
            size.x, size.y, saltCrescentCombo ? 0.48f : 0.3f);
        marker.name = "Tactical power confirmation";
        if (power == 2) marker.transform.right = pushDirection;
        else marker.transform.rotation = Quaternion.Euler(0f, 0f, power == 0 ? -35f : 45f);
    }

    public static GameObject Voidburst(Vector2 position, float diameter, float lifetime, bool attackWarning = false)
    {
        Sprite art = VoidburstSprite;
        if (art == null) return Ring(position, diameter, new Color(0.96f, 0.18f, 0.54f, 0.95f), lifetime, attackWarning);
        GameObject effect = CreateSpriteEffect(art, position, Vector2.one * diameter, Color.white, lifetime, "Final boss voidburst", true, true, attackWarning);
        if (attackWarning) effect.name = "Enemy attack warning";
        return effect;
    }

    internal const float MinimumTelegraphLength = 0.1f;

    public static GameObject TelegraphLine(Vector2 start, Vector2 end, Color color, float thickness, float lifetime)
    {
        Vector2 delta = end - start;
        float length = delta.magnitude;
        if (length < MinimumTelegraphLength) return null;
        GameObject go = Create((start + end) * 0.5f, color, length, thickness, lifetime, true, true);
        go.transform.right = delta / length;
        go.name = "Enemy attack warning";
        return go;
    }

    public static void GroundLane(Vector2 center, Vector2 direction, float length, float width, Color color, float lifetime, Sprite regionalSprite = null)
    {
        Sprite attackSprite = regionalSprite != null ? regionalSprite : LoadEffectSprite("AttackRootThorns", 300f, ref rootThornSprite);
        if (attackSprite == null)
        {
            CreateGroundLaneFallback(center, direction, length, width, color, lifetime);
            return;
        }
        GameObject go = CreateSpriteEffect(attackSprite, center, new Vector2(length, width), color, lifetime, "Regional enemy thrust", true, true, true);
        go.transform.right = direction;
    }

    internal static GameObject CreateGroundLaneFallback(Vector2 center, Vector2 direction, float length, float width, Color color, float lifetime)
    {
        GameObject fallback = Create(center, color, length, width, lifetime, true, true);
        fallback.transform.right = direction;
        fallback.name = "Enemy attack warning";
        return fallback;
    }

    public static GameObject Ring(Vector2 center, float diameter, Color color, float lifetime, bool attackWarning = false)
    {
        Sprite waveSprite = LoadEffectSprite("AttackBellWave", 600f, ref bellWaveSprite);
        if (waveSprite != null)
        {
            Color tint = color;
            tint.a *= lifetime > 0.5f ? 0.46f : 0.98f;
            GameObject wave = CreateSpriteEffect(waveSprite, center, Vector2.one * diameter, tint, lifetime,
                attackWarning ? "Enemy attack warning" : "Bell echo wave", false, true, attackWarning);
            return wave;
        }
        return CreateRingFallback(center, diameter, color, lifetime, attackWarning);
    }

    internal static void SaltExposureHit(Vector2 position)
    {
        GameObject ring = Ring(position, 1.45f, new Color(1f, 0.75f, 0.38f, 0.85f), 0.25f);
        ring.name = "Salt exposure hit";
    }

    internal static void SupportHealConfirmation(Vector2 position)
    {
        GameObject ring = Ring(position, 1.15f, new Color(0.63f, 1f, 0.78f, 0.85f), 0.32f);
        ring.name = "Weaver healed ally";
    }

    internal static GameObject[] SupportPulseSignal(Vector2 center, Color color, float lifetime, bool attackWarning)
    {
        return new[]
        {
            Ring(center, ScadrykEnemyHealth.SupportPulseDiameter, color, lifetime, attackWarning),
            Ring(center, ScadrykEnemyHealth.SupportPulseInnerDiameter, Color.Lerp(color, Color.white, 0.28f), lifetime, attackWarning)
        };
    }

    internal static float RingVisualDiameter(GameObject ring)
    {
        if (ring == null) return -1f;
        SpriteRenderer sprite = ring.GetComponent<SpriteRenderer>();
        if (sprite != null) return sprite.bounds.size.x;
        LineRenderer line = ring.GetComponent<LineRenderer>();
        if (line == null || line.positionCount < 21) return -1f;
        return Vector3.Distance(line.GetPosition(0), line.GetPosition(line.positionCount / 2));
    }

    internal static bool ShelterDashVisible(float turns)
    {
        float segment = Mathf.Repeat(turns * 12f + 0.5f, 1f);
        return segment >= 0.14f && segment <= 0.86f;
    }

    internal static GameObject ShelterBoundary(Vector2 center, float diameter, float lifetime, bool warning)
    {
        if (shelterBoundarySprite == null)
        {
            const int size = 128;
            const float radius = size * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f - radius, y + 0.5f - radius);
                float inset = radius - point.magnitude;
                if (inset < 0f || inset > 5f ||
                    !ShelterDashVisible(Mathf.Atan2(point.y, point.x) / (2f * Mathf.PI))) continue;
                pixels[y * size + x] = inset >= 1.25f && inset <= 3.75f
                    ? new Color32(255, 255, 255, 255) : new Color32(16, 24, 29, 255);
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Dashed shelter boundary", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            shelterBoundarySprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                size, 0, SpriteMeshType.FullRect);
        }
        return CreateSpriteEffect(shelterBoundarySprite, center, Vector2.one * diameter,
            new Color(0.63f, 1f, 0.88f, 0.98f), lifetime, "Shelter boundary", protectFromBudget: true,
            dangerWarning: warning, drawDangerOutline: false);
    }

    internal static GameObject CreateRingFallback(Vector2 center, float diameter, Color color, float lifetime, bool attackWarning)
    {
        color = ApplyReducedFlash(color, ShouldReduceEffectFlash(ScadrykSettings.ReduceFlash, attackWarning));
        GameObject go = new GameObject(attackWarning ? "Enemy attack warning" : "Bell echo wave");
        go.transform.position = center;
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = 40;
        line.startWidth = 0.075f;
        line.endWidth = 0.075f;
        line.startColor = color;
        line.endColor = color;
        line.sortingOrder = 22;
        if (ringMaterial == null) ringMaterial = new Material(Shader.Find("Sprites/Default"));
        line.sharedMaterial = ringMaterial;
        float radius = diameter * 0.5f;
        for (int i = 0; i < line.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / line.positionCount;
            line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
        }
        ScadrykTimedVisual timedVisual = go.AddComponent<ScadrykTimedVisual>();
        timedVisual.Initialize(lifetime, color, false);
        if (attackWarning) timedVisual.MarkDangerWarning(color);
        return go;
    }

    private static Sprite LoadEffectSprite(string resourceName, float pixelsPerUnit, ref Sprite cache)
    {
        if (cache != null) return cache;
        Texture2D texture = Resources.Load<Texture2D>("ScadrykArt/" + resourceName);
        if (texture == null) return null;
        cache = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        return cache;
    }

    internal static GameObject CreateSpriteEffect(Sprite sprite, Vector2 position, Vector2 size, Color color, float lifetime,
        string objectName, bool expand = false, bool protectFromBudget = false, bool dangerWarning = false, bool drawDangerOutline = true)
    {
        color = EffectFlashColor(color, ScadrykSettings.ReduceFlash, dangerWarning);
        var go = new GameObject(objectName);
        go.transform.position = position;
        Vector2 spriteSize = sprite.bounds.size;
        go.transform.localScale = new Vector3(size.x / spriteSize.x, size.y / spriteSize.y, 1f);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = 22;
        ScadrykTimedVisual timedVisual = go.AddComponent<ScadrykTimedVisual>();
        timedVisual.Initialize(lifetime, color, expand);
        if (dangerWarning) timedVisual.MarkDangerWarning(color, drawOutline: drawDangerOutline);
        if (!protectFromBudget) RegisterSecondary(go);
        return go;
    }

    private static GameObject Create(Vector2 position, Color color, float width, float height, float life,
        bool protectFromBudget = false, bool dangerWarning = false)
    {
        var go = new GameObject("Combat effect");
        go.transform.position = position;
        go.transform.localScale = new Vector3(width, height, 1f);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = WhiteSprite;
        renderer.color = color;
        renderer.sortingOrder = 20;
        ScadrykTimedVisual timedVisual = go.AddComponent<ScadrykTimedVisual>();
        timedVisual.Initialize(life, color, false);
        if (dangerWarning) timedVisual.MarkDangerWarning(color, true);
        if (!protectFromBudget) RegisterSecondary(go);
        return go;
    }
}
