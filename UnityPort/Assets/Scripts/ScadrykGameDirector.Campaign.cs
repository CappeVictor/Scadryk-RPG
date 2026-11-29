using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class ScadrykGameDirector
{
    private bool firstRoomLandedCut, firstRoomDodged;
    private const float HeraldScale = 2.65f;
    private const float HeraldArrivalDelay = 1.1f;
    private const float HeraldArrivalRadius = HeraldScale * ScadrykEnemyHealth.FinalBossColliderRadius;

    private string ProgressHint(int roomId, int activated, int stage)
    {
        if (roomId == 7)
        {
            if (activated > 0) return "Pista: o farol já respondeu. Vá ao sino do recife, à direita, e use o Pulso (" + InputBinding(2) + ") perto dele.";
            if (stage == 0) return "Pista: os dois sinais da costa respondem ao Pulso (" + InputBinding(2) + "). O farol precisa tocar primeiro.";
            if (stage == 1) return "Pista: procure o farol à esquerda do centro da sala e use o Pulso (" + InputBinding(2) + ") quando estiver perto.";
            return "Pista: acione primeiro o farol à esquerda; depois, o sino do recife fica à direita.";
        }

        if (roomId == 4)
        {
            if (stage == 0) return "Pista: dois cristais marcados guardam a travessia. Aproxime-se e use o Pulso (" + InputBinding(2) + ") em cada um.";
            if (stage == 1) return "Pista: o Pulso (" + InputBinding(2) + ") alcança os cristais quando Nara chega perto deles.";
            return "Pista: confira a contagem no HUD; falta ressoar um dos dois cristais.";
        }

        if (roomId == 1) return stage == 0
            ? "Pista: a comporta antiga está marcada no lado direito da sala. Aproxime-se e interaja (" + InputBinding(6) + ")."
            : "Pista: procure o vestígio brilhante junto à passagem da direita e interaja (" + InputBinding(6) + ") ao lado dele.";
        if (roomId == 3) return stage == 0
            ? "Pista: há uma lembrança marcada perto do centro da bacia. Aproxime-se e interaja (" + InputBinding(6) + ")."
            : "Pista: escute o vestígio junto ao centro da bacia usando interagir (" + InputBinding(6) + ") ao lado do brilho marcado.";
        if (roomId == 6) return stage == 0
            ? "Pista: o sino encalhado está marcado perto do centro da costa. Aproxime-se e interaja (" + InputBinding(6) + ")."
            : "Pista: a lembrança da costa responde a interagir (" + InputBinding(6) + ") quando Nara chega perto do sino marcado.";
        return "Pista: siga o objetivo marcado nesta sala e aproxime-se do sinal indicado.";
    }

    internal static float ProgressHintDelay(int stage) => stage <= 0 ? 16f : 11f;

    internal static bool OpeningStoryCoversRoomStatus(bool openingStoryVisible, int phase, int room) =>
        openingStoryVisible && phase == 0 && room == 0;

    internal static bool ShouldAccumulateProgressHint(bool paused, int enemiesRemaining, int activated, int required,
        float statusUntil, float now) =>
        !paused && enemiesRemaining <= 0 && activated < required && now >= statusUntil;

    internal static bool ShouldShowProgressHint(bool paused, int enemiesRemaining, int activated, int required,
        float activeSeconds, int stage, float statusUntil, float now) =>
        ShouldAccumulateProgressHint(paused, enemiesRemaining, activated, required, statusUntil, now) &&
        activeSeconds > ProgressHintDelay(stage);

    private void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            var cameraObject = new GameObject("Main Camera");
            cam = cameraObject.AddComponent<Camera>();
            cameraObject.tag = "MainCamera";
        }
        cam.orthographic = true;
        cam.orthographicSize = 5.8f;
        cam.backgroundColor = new Color(0.025f, 0.035f, 0.045f);
        follow = cam.GetComponent<ScadrykCameraFollow>();
        if (follow == null) follow = cam.gameObject.AddComponent<ScadrykCameraFollow>();
    }

    private void BuildPhase(int newPhase, int newRoom, bool newGame, bool preserveRoomSession = false,
        bool restoreOpenExit = false, int restoreAnchorMask = 0)
    {
        restoreOpenExit &= SupportsSavedRoomExit(newPhase, newRoom);
        if (newGame) firstRoomLandedCut = firstRoomDodged = false;
        if (heraldIntroRoutine != null)
        {
            StopCoroutine(heraldIntroRoutine);
            heraldIntroRoutine = null;
        }
        finalBoss = null;
        heraldBell = null;
        heraldArrivalMark = null;
        resumeFinalGuardianInterlude = false;
        resumeEndingMemory = false;
        phaseGuardian = null;
        deathRecapSource = null;
        deathRecapUntil = 0f;
        nextEnemyAttackSlotAt = 0f;
        if (levelRoot != null && !preserveRoomSession) RecordRoomSession();
        ClearRoomProjectiles();
        if (audio != null) audio.ClearWarningCues();
        if (levelRoot != null)
        {
            levelRoot.SetActive(false);
            Destroy(levelRoot);
        }
        roomExit = null;
        roomExitUnlocked = false;
        powerPracticeMarker = null;
        if (newGame || phaseIndex != newPhase)
            System.Array.Clear(clearedRooms, 0, clearedRooms.Length);
        activeEnemies.Clear();
        for (int i = 0; i < Mathf.Clamp(newRoom, 0, RoomsPerPhase); i++) clearedRooms[i] = true;
        phaseIndex = newPhase; roomIndex = newRoom; victory = false;
        RefreshMapRoomContents();
        roomCenter = new Vector2(roomIndex * RoomSpacing, 0f);
        exitPosition = roomCenter + Vector2.right * 8.05f;
        levelRoot = new GameObject("Phase " + (phaseIndex + 1) + " map");
        DrawPhaseMap(levelRoot.transform);
        BuildRoomAnchors(restoreOpenExit, restoreAnchorMask);
        BuildWitness();
        if (player == null)
        {
            var playerObject = new GameObject("Nara — player");
            playerObject.transform.position = roomCenter + Vector2.left * 6.2f;
            playerObject.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
            var playerShadow = new GameObject("Soft ground shadow"); playerShadow.transform.SetParent(playerObject.transform, false);
            playerShadow.transform.localPosition = new Vector3(0.08f, -0.19f, 0f); playerShadow.transform.localScale = new Vector3(0.68f, 0.39f, 1f);
            var playerShadowRenderer = playerShadow.AddComponent<SpriteRenderer>(); playerShadowRenderer.sprite = ScadrykEffects.SoftShadowSprite; playerShadowRenderer.color = new Color(0.04f, 0.06f, 0.08f, 0.78f); playerShadowRenderer.sortingOrder = 4;
            var playerVolume = new GameObject("Raised sprite shading"); playerVolume.transform.SetParent(playerObject.transform, false);
            playerVolume.transform.localPosition = new Vector3(0f, -0.1f, 0f); playerVolume.transform.localScale = new Vector3(1.015f, 1.015f, 1f);
            var playerVolumeRenderer = playerVolume.AddComponent<SpriteRenderer>(); playerVolumeRenderer.sprite = CircleSprite; playerVolumeRenderer.color = new Color(0.025f, 0.055f, 0.07f, 0.72f); playerVolumeRenderer.sortingOrder = 4;
            var playerVisual = new GameObject("Animated visual"); playerVisual.transform.SetParent(playerObject.transform, false);
            var renderer = playerVisual.AddComponent<SpriteRenderer>(); renderer.sprite = CircleSprite; renderer.color = new Color(0.85f, 0.83f, 0.71f); renderer.sortingOrder = 5;
            playerObject.AddComponent<CircleCollider2D>().radius = 0.42f;
            playerObject.AddComponent<Rigidbody2D>();
            playerObject.AddComponent<ScadrykDepthSort>().SetBias(5);
            playerObject.AddComponent<ScadrykActorAnimator>().SetVisual(playerVisual.transform, playerVolumeRenderer);
            player = playerObject.AddComponent<ScadrykPlayerController>();
            playerObject.AddComponent<ScadrykHealthBar>().Configure(true, false, 1.25f);
            player.SetSpriteFrames(LoadSheetRow("Listener", 0, true));
        }
        else player.ResetForRoom(roomCenter + Vector2.left * 6.2f);
        BuildWorldSecret();
        follow.SetTarget(player.transform);
        bool guardianAlreadyDefeated = smokeRun
            ? smokeRestoreFinalGuardianForRestart && phaseIndex == PhaseNames.Length - 1 && roomIndex == RoomsPerPhase - 1
            : ShouldRestoreDefeatedGuardian(phaseIndex, roomIndex, HasGuardianDefeatProgress("Scadryk.", phaseIndex));
        bool finalBossAlreadyDefeated = !smokeRun && ShouldRestoreFinalBossDefeat(phaseIndex, roomIndex,
            HasFinalBossDefeatProgress("Scadryk."));
        if (restoreOpenExit || guardianAlreadyDefeated || finalBossAlreadyDefeated) enemiesRemaining = 0;
        else SpawnRoomEnemies();
        if (audio != null) audio.SetContext(phaseIndex, false);
        if (!preserveRoomSession) ResetRoomSessionMetrics();
        hintStage = 0;
        progressHintSeconds = 0f;
        bool openingCoversFirstRoom = OpeningStoryCoversRoomStatus(showOpeningStory, phaseIndex, roomIndex);
        statusMessage = roomIndex == RoomsPerPhase - 1 ? GuardianIntroductions[phaseIndex] : RoomStories[phaseIndex * RoomsPerPhase + roomIndex];
        statusUntil = Time.time + (openingCoversFirstRoom ? 0f : roomIndex == RoomsPerPhase - 1 ? 8f : 6f);
        if (anchorsNeedSequence && anchorsActivated > 0 && anchorsActivated < anchorsRequired)
            ShowStatus(AnchorActivationFeedback(phaseIndex * RoomsPerPhase + roomIndex,
                anchorsActivated, anchorsRequired, InputBinding(2)), 6f);
        RecordCurrentRoomStory();
        if (restoreOpenExit) UnlockExit(restoringCheckpoint: true);
        else if (finalBossAlreadyDefeated)
        {
            UnlockExit(restoringCheckpoint: true);
            resumeEndingMemory = !HasReadEndingMemory("Scadryk.");
        }
        else if (ShouldResumeFinalGuardianInterlude(phaseIndex, roomIndex, guardianAlreadyDefeated, finalBossAlreadyDefeated))
        {
            resumeFinalGuardianInterlude = true;
            enemiesRemaining = 1;
            statusMessage = "O último guardião já foi vencido. A lembrança aguarda Nara.";
        }
        else if (guardianAlreadyDefeated)
        {
            UnlockExit();
            BuildPowerPracticeMarker();
        }
    }

    private void ResetRoomSessionMetrics()
    {
        roomActiveSeconds = 0f;
        roomDeaths = 0;
        roomHitsTaken = 0;
        unclearAttackMarks = 0;
        sessionInputMode = "unknown";
        roomSessionRecorded = false;
        System.Array.Clear(roomPowerUses, 0, roomPowerUses.Length);
        System.Array.Clear(roomPowerAvailableSeconds, 0, roomPowerAvailableSeconds.Length);
        coastalCurrentEntries = 0;
        coastalCurrentSeconds = 0f;
        roomSecretsRevealed = 0;
        shallowWaterSeconds = 0f;
        saltCrosswindSeconds = 0f;
        resonanceActivations = 0;
    }
    internal static string ObjectiveText(int phase, int room, int enemiesLeft, int anchorsDone, int anchorsNeeded,
        bool anchorsNeedPulse, bool anchorsNeedSequence, bool portalOpen, string combatLabel, string interactBinding, string pulseBinding)
    {
        int index = Mathf.Clamp(phase, 0, PhaseNames.Length - 1) * RoomsPerPhase + Mathf.Clamp(room, 0, RoomsPerPhase - 1);
        if (enemiesLeft > 0)
            return combatLabel + " · " + enemiesLeft + (enemiesLeft == 1 ? " restante" : " restantes");
        if (anchorsDone < anchorsNeeded)
        {
            if (anchorsNeedSequence)
                return (anchorsDone == 0 ? "Ressoar o farol" : "Ressoar o sino do recife") +
                    " (" + pulseBinding + ", " + anchorsDone + "/" + anchorsNeeded + ")";
            if (anchorsNeedPulse)
                return "Ressoar os cristais com o Pulso (" + pulseBinding + ", " + anchorsDone + "/" + anchorsNeeded + ")";
            return "Interagir com o vestígio marcado (" + interactBinding + ", " + anchorsDone + "/" + anchorsNeeded + ")";
        }
        if (portalOpen)
            return phase == PhaseNames.Length - 1 && room == RoomsPerPhase - 1
                ? "Atravessar o portal colossal (" + interactBinding + ")"
                : room == RoomsPerPhase - 1
                    ? "Atravessar o portal para o próximo bioma (" + interactBinding + ")"
                    : "Atravessar o portal para a próxima sala (" + interactBinding + ")";
        return RoomGoals[index];
    }

    internal static string CombatObjectiveLabel(int phase, int room, string guardianName, bool finalBossAwake, bool awaitingFinalMemory)
    {
        if (finalBossAwake) return "Derrotar o Arauto do Vazio";
        if (!string.IsNullOrWhiteSpace(guardianName)) return "Derrotar " + guardianName;
        if (awaitingFinalMemory && phase == PhaseNames.Length - 1 && room == RoomsPerPhase - 1)
            return "Escutar a última lembrança antes do despertar";
        return "Derrotar os Ecos";
    }

    internal static bool PortalCanBeEntered(bool portalExists, bool portalIsOpen) => portalExists && portalIsOpen;
    private bool RoomExitIsReady => PortalCanBeEntered(roomExit != null, roomExit != null && roomExit.IsOpen);
    private const float ExitInteractionRange = 1.9f;

    private bool TryGetTraversalPrompt(Vector2 position, out Vector2 target, out string action)
    {
        if (heraldBell != null && Vector2.Distance(position, heraldBell.transform.position) <= HeraldBellInteractionRange)
        {
            target = heraldBell.transform.position;
            action = "TOCAR O SINO";
            return true;
        }
        if (RoomExitIsReady && enemiesRemaining == 0 && anchorsActivated >= anchorsRequired &&
            Vector2.Distance(position, exitPosition) <= ExitInteractionRange)
        {
            target = exitPosition;
            action = phaseIndex == PhaseNames.Length - 1 && roomIndex == RoomsPerPhase - 1
                ? "ENCERRAR A JORNADA" : "ATRAVESSAR O PORTAL";
            return true;
        }
        target = Vector2.zero;
        action = null;
        return false;
    }

    internal static float PortalDiameterFor(int phase, int room)
    {
        if (phase == PhaseNames.Length - 1 && room == RoomsPerPhase - 1) return 8.5f;
        if (room == RoomsPerPhase - 1) return 3.8f;
        return 3.15f;
    }

    private string ActiveCombatObjectiveLabel() => CombatObjectiveLabel(phaseIndex, roomIndex,
        phaseGuardian != null ? phaseGuardian.name : null, finalBoss != null,
        phaseIndex == PhaseNames.Length - 1 && roomIndex == RoomsPerPhase - 1 && enemiesRemaining > 0 && phaseGuardian == null);

    private string ActiveObjectiveText(int lesson)
    {
        if (lesson != 0) return FirstRoomCombatInstruction(lesson, InputBinding(0), InputBinding(1));
        if (heraldBell != null) return "Toque o sino para despertar o Arauto (" + InputBinding(6) + ")";
        if (heraldArrivalMark != null) return "Afaste-se da marca ao norte. O Arauto surge ali.";
        if (phaseGuardian != null && enemiesRemaining > 0) return GuardianCombatObjective(phaseIndex);
        if (roomExit != null && !RoomExitIsReady) return "Aproxime-se enquanto o portal se abre.";
        return ObjectiveText(phaseIndex, roomIndex, enemiesRemaining, anchorsActivated, anchorsRequired,
            anchorsNeedPulse, anchorsNeedSequence, RoomExitIsReady, ActiveCombatObjectiveLabel(), InputBinding(6), InputBinding(2));
    }

    internal static string GuardianCombatObjective(int phase)
    {
        string name = GuardianNames[phase];
        string advice = phase switch
        {
            1 => "Evite as linhas e as marcas",
            2 => "Leia as marcas do sino",
            _ => ScadrykEnemyHealth.GuardianCounterplay(phase)
        };
        return "Derrote " + char.ToLowerInvariant(name[0]) + name.Substring(1) +
            ". " + advice + ".";
    }

    private bool IsFirstCombatRoom => phaseIndex == 0 && roomIndex == 0 && enemiesRemaining > 0;

    private bool FirstRoomAttackIsAnnounced()
    {
        if (!IsFirstCombatRoom) return false;
        foreach (ScadrykEnemyHealth enemy in activeEnemies)
            if (enemy != null && enemy.HasActiveWindup) return true;
        return false;
    }

    internal static int FirstRoomCombatLesson(int phase, int room, int enemies, bool landedCut, bool dodged, bool attackAnnounced)
    {
        if (phase != 0 || room != 0 || enemies <= 0) return 0;
        if (attackAnnounced && !dodged) return 2;
        if (!landedCut) return 1;
        return dodged ? 0 : 3;
    }

    internal static string FirstRoomCombatInstruction(int lesson, string attackBinding, string dodgeBinding) => lesson switch
    {
        1 => "Aproxime-se, mire no Eco e ataque (" + attackBinding + ").",
        2 => "Esquive do golpe marcado (" + dodgeBinding + ").",
        3 => "Observe o Eco. Quando o chão acender, esquive (" + dodgeBinding + ").",
        _ => string.Empty
    };

    internal void RecordFirstRoomCut()
    {
        if (phaseIndex == 0 && roomIndex == 0) firstRoomLandedCut = true;
    }

    internal void RecordFirstRoomDodge()
    {
        if (!firstRoomDodged && FirstRoomAttackIsAnnounced()) firstRoomDodged = true;
    }

    internal float ScheduleEnemyAttackStart(float requestedAt) =>
        ScadrykEnemyHealth.ReserveEnemyAttackSlot(ref nextEnemyAttackSlotAt, requestedAt);

    public void OnEnemyDefeated(ScadrykEnemyHealth enemy)
    {
        activeEnemies.Remove(enemy);
        string acquiredPower = null;
        if (enemy == phaseGuardian) phaseGuardian = null;
        if (enemy.IsFinalBoss)
        {
            if (!smokeRun) WriteFinalBossDefeatProgress("Scadryk.");
            ClearRoomProjectiles();
            finalBoss = null;
            enemiesRemaining = Mathf.Max(0, enemiesRemaining - 1);
            if (anchorsActivated >= anchorsRequired) UnlockExit();
            statusMessage = "O Arauto do Vazio caiu! Um portal colossal começa a se abrir.";
            statusUntil = Time.time + 9f;
            ShowMemory(EndingMemory, 10f);
            return;
        }

        if (enemy.IsBoss && player != null)
        {
            player.UnlockAbility(enemy.BiomeIndex);
            if (!smokeRun) WriteGuardianDefeatProgress("Scadryk.", enemy.BiomeIndex);
            string[] powers = { "Crescente Verdejante", "Estouro de Sal", "Rompante da Maré" };
            int powerIndex = Mathf.Clamp(enemy.BiomeIndex, 0, powers.Length - 1);
            if (worldSecret != null && RequiredWorldSecretPower() == powerIndex) worldSecretHintShown = false;
            acquiredPower = PowerAcquisitionHint(powerIndex, InputBinding(powerIndex + 3));
            ShowMemory(GuardianMemories[powerIndex], 7f);
        }

        enemiesRemaining = Mathf.Max(0, enemiesRemaining - 1);
        if (enemiesRemaining == 0)
        {
            ClearRoomProjectiles();
            if (phaseIndex == PhaseNames.Length - 1 && roomIndex == RoomsPerPhase - 1 && enemy.IsBoss)
            {
                if (player != null) player.RestoreHealth(player.MaxHealth);
                enemiesRemaining = 1;
                ShowStatus(acquiredPower != null ? FinalGuardianInterludeHint(InputBinding(5)) :
                    "Nara escuta a última lembrança antes que algo desperte além dos sinos.", 7f);
                QueueHeraldBellAfterMemory();
                return;
            }
            statusMessage = anchorsActivated >= anchorsRequired ? "Sala limpa. Interaja com a passagem (" + InputBinding(6) + ")." :
                anchorsNeedPulse ? "Sala limpa. Faça os objetos marcados ressoarem com o Pulso (" + InputBinding(2) + ")." :
                "Sala limpa. Interaja com o vestígio marcado (" + InputBinding(6) + ").";
            statusUntil = Time.time + 8f;
            if (player != null) player.RestoreHealth(22f);
            UnlockExit();
            if (acquiredPower != null)
            {
                BuildPowerPracticeMarker();
                ShowStatus(powerPracticeMarker != null ? acquiredPower + " Experimente no marco iluminado." : acquiredPower, 8f);
            }
        }
    }

    private void SpawnFinalBoss(Vector2 position)
    {
        if (audio != null) audio.SetContext(phaseIndex, true);
        enemiesRemaining = 1;
        var bossObject = new GameObject("O Arauto do Vazio — superchefe final");
        bossObject.transform.SetParent(levelRoot.transform);
        bossObject.transform.position = position;
        bossObject.transform.localScale = Vector3.one * HeraldScale;
        Sprite[] frames = LoadSheetRow("BossesEndgame", 0, false);

        var shadow = new GameObject("Final boss ground shadow"); shadow.transform.SetParent(bossObject.transform, false);
        shadow.transform.localPosition = new Vector3(0.12f, -0.24f, 0f); shadow.transform.localScale = new Vector3(1.25f, 0.58f, 1f);
        var shadowRenderer = shadow.AddComponent<SpriteRenderer>(); shadowRenderer.sprite = ScadrykEffects.SoftShadowSprite; shadowRenderer.color = new Color(0.06f, 0.015f, 0.055f, 0.92f); shadowRenderer.sortingOrder = 3;

        var volume = new GameObject("Final boss depth layer"); volume.transform.SetParent(bossObject.transform, false);
        volume.transform.localPosition = new Vector3(0f, -0.14f, 0f); volume.transform.localScale = new Vector3(1.025f, 1.025f, 1f);
        var volumeRenderer = volume.AddComponent<SpriteRenderer>(); volumeRenderer.sprite = frames != null && frames.Length > 0 ? frames[0] : CircleSprite; volumeRenderer.color = new Color(0.12f, 0.015f, 0.08f, 0.88f); volumeRenderer.sortingOrder = 3;

        var visual = new GameObject("Animated visual"); visual.transform.SetParent(bossObject.transform, false);
        var renderer = visual.AddComponent<SpriteRenderer>(); renderer.sprite = frames != null && frames.Length > 0 ? frames[0] : CircleSprite; renderer.color = Color.white; renderer.sortingOrder = 4;
        bossObject.AddComponent<CircleCollider2D>().radius = ScadrykEnemyHealth.FinalBossColliderRadius;
        bossObject.AddComponent<Rigidbody2D>();
        bossObject.AddComponent<ScadrykDepthSort>().SetBias(4);
        bossObject.AddComponent<ScadrykActorAnimator>().SetVisual(visual.transform, volumeRenderer);
        finalBoss = bossObject.AddComponent<ScadrykEnemyHealth>();
        finalBoss.ConfigureFinalBoss(frames);
        activeEnemies.Add(finalBoss);
        bossObject.AddComponent<ScadrykHealthBar>().Configure(false, true, 2.25f);
        statusMessage = PowerAcquisitionHint(2, InputBinding(5)) + " O Arauto desperta.";
        statusUntil = Time.time + 8f;
    }

    private IEnumerator AwakenHerald()
    {
        Vector2 position = roomCenter + Vector2.up * 4.6f;
        heraldArrivalMark = MakeDecoration(levelRoot.transform, "Herald arrival mark", position,
            Vector2.one * (HeraldArrivalRadius * 2f), new Color(0.78f, 0.49f, 0.95f, 0.56f), true, 2);
        float readyAt = Time.time + HeraldArrivalDelay;
        ShowStatus("O sino chamou o Arauto. Afaste-se da marca ao norte.", 4f);
        ScadrykAudio.PlayWarningFrom(ScadrykCue.FinalBossWarning, position.x, player.transform.position.x);
        while (IsPaused || Time.time < readyAt ||
            Vector2.Distance(player.transform.position, position) <= HeraldArrivalRadius + player.CollisionRadius + 0.12f)
            yield return null;

        heraldArrivalMark.SetActive(false);
        Destroy(heraldArrivalMark);
        heraldArrivalMark = null;
        heraldIntroRoutine = null;
        ScadrykEffects.Ring(position, HeraldArrivalRadius * 2f, new Color(0.78f, 0.49f, 0.95f, 0.8f), 0.36f);
        SpawnFinalBoss(position);
    }

    private IEnumerator PrepareHeraldBellAfterMemory()
    {
        while (showTitle || memoryModal || Time.time < memoryUntil) yield return null;
        heraldIntroRoutine = null;
        if (player == null || victory || finalBoss != null) yield break;

        BuildHeraldBell();
        BuildWitness(finalInterlude: true);
        ShowStatus(worldSecret != null ? FinalGuardianInterludeHint(InputBinding(5)) + " Nima espera ao sudoeste." :
            "Nima espera ao sudoeste. Toque o sino no centro quando estiver pronto.", 8f);
    }

    private void BuildHeraldBell()
    {
        Color accent = PhaseAccentColors[phaseIndex];
        heraldBell = MakeDecoration(levelRoot.transform, "Herald waking bell", roomCenter,
            Vector2.one * 1.25f, Color.white, true, 3);
        SpriteRenderer bellRenderer = heraldBell.GetComponent<SpriteRenderer>();
        bellRenderer.sprite = environmentSprites != null && environmentSprites.Length > 15
            ? environmentSprites[15] : CircleSprite;
        MakeDecoration(heraldBell.transform, "Herald bell ground marker", roomCenter,
            Vector2.one * 1.7f, new Color(accent.r, accent.g, accent.b, 0.55f), true, 2);
    }

    private void QueueHeraldBellAfterMemory()
    {
        if (heraldIntroRoutine != null) StopCoroutine(heraldIntroRoutine);
        heraldIntroRoutine = StartCoroutine(PrepareHeraldBellAfterMemory());
    }

    private void StartFinalGuardianInterlude()
    {
        if (!resumeFinalGuardianInterlude) return;
        resumeFinalGuardianInterlude = false;
        ShowMemory(GuardianMemories[PhaseNames.Length - 1], 7f);
        QueueHeraldBellAfterMemory();
    }

    private void UnlockExit(bool restoringCheckpoint = false)
    {
        if (roomExit != null || anchorsActivated < anchorsRequired) return;
        exitPosition = roomCenter + Vector2.right * 8.05f;
        bool finalPortal = phaseIndex == PhaseNames.Length - 1 && roomIndex == RoomsPerPhase - 1;
        bool phasePortal = roomIndex == RoomsPerPhase - 1;
        Color portalColor = finalPortal ? new Color(0.8f, 0.26f, 1f) : PhaseAccentColors[phaseIndex];
        float portalSize = PortalDiameterFor(phaseIndex, roomIndex);
        roomExit = ScadrykPortalVisual.Spawn(levelRoot.transform, exitPosition, portalSprite, portalColor, portalSize);
        roomExitUnlocked = true;
        if (ShouldShowReefBellMemory(phaseIndex, roomIndex, restoringCheckpoint))
        {
            DrawReefBellEcho();
            ShowMemory(ReefBellMemory, 8f);
        }
        if (!restoringCheckpoint && SupportsSavedRoomExit(phaseIndex, roomIndex)) SaveProgress(phaseIndex, roomIndex);
        ScadrykAudio.Play(ScadrykCue.Portal);
        statusMessage = finalPortal
            ? "O portal colossal do Vazio está se abrindo."
            : phasePortal
                ? "O portal para o próximo bioma está se abrindo."
                : phaseIndex == 1 && roomIndex == 1
                    ? "A rajada do desvio cessou. Explore ou siga pelo portal."
                : "O portal surgiu. Aproxime-se enquanto ele se abre.";
        statusUntil = Time.time + 5f;
    }

    public void TryUseExit(Vector2 playerPosition)
    {
        if (isPaused || victory || transitioning) return;
        if (enemiesRemaining > 0) { ShowStatus("Ainda restam ecos nesta sala.", 1.5f); return; }
        if (anchorsActivated < anchorsRequired)
        {
            ShowStatus(anchorsNeedPulse ? "Faça os sinais ressoarem com o Pulso (" + InputBinding(2) + ")." :
                "Interaja com o vestígio marcado (" + InputBinding(6) + ").", 2.5f);
            return;
        }
        if (Vector2.Distance(playerPosition, exitPosition) > ExitInteractionRange) { ShowStatus("Aproxime-se da passagem para avançar.", 1.5f); return; }
        if (!RoomExitIsReady)
        { ShowStatus("A passagem ainda está se abrindo.", 1.5f); return; }
        ClearRoomProjectiles();
        clearedRooms[roomIndex] = true;
        if (roomIndex < RoomsPerPhase - 1) StartCoroutine(TransitionThroughPortal(phaseIndex, roomIndex + 1));
        else if (phaseIndex < PhaseNames.Length - 1)
        {
            StartCoroutine(TransitionThroughPortal(phaseIndex + 1, 0));
        }
        else StartCoroutine(TransitionToVictory());
    }

    private IEnumerator TransitionThroughPortal(int nextPhase, int nextRoom)
    {
        transitioning = true;
        ScadrykPortalVisual exitPortal = roomExit;
        Vector2 start = player.transform.position;
        Vector2 target = exitPosition;
        float elapsed = 0f;
        const float enterDuration = 0.82f;
        ShowStatus("Nara atravessa o portal...", enterDuration + 0.5f);
        while (elapsed < enterDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / enterDuration);
            float eased = t * t * (3f - 2f * t);
            player.SetPortalTransitPose(Vector2.Lerp(start, target, eased), 1f - eased * 0.97f);
            if (elapsed >= enterDuration * 0.4f && exitPortal != null) exitPortal.BeginClose();
            yield return null;
        }
        player.SetPortalTransitPose(target, 0.025f);
        yield return FadeScreen(1f, 0.45f);

        BuildPhase(nextPhase, nextRoom, false);
        SaveProgress(nextPhase, nextRoom);
        Vector2 arrivalPosition = player.transform.position;
        ScadrykPortalVisual arrivalPortal = ScadrykPortalVisual.Spawn(levelRoot.transform, arrivalPosition, portalSprite, PhaseAccentColors[phaseIndex], 3.3f);
        player.SetPortalTransitPose(arrivalPosition, 0.025f);
        yield return new WaitForSeconds(0.12f);

        elapsed = 0f;
        const float emergeDuration = 0.82f;
        while (elapsed < emergeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / emergeDuration);
            float eased = t * t * (3f - 2f * t);
            player.SetPortalTransitPose(arrivalPosition, Mathf.Lerp(0.025f, 1f, eased));
            transitionFade = 1f - eased;
            yield return null;
        }
        player.SetPortalTransitPose(arrivalPosition, 1f);
        if (arrivalPortal != null) arrivalPortal.BeginClose();
        yield return new WaitForSeconds(0.35f);
        transitionFade = 0f;
        transitioning = false;
        if (roomIndex == RoomsPerPhase - 1) ShowStatus(GuardianIntroductions[phaseIndex], 8f);
        else ShowStatus("Você chegou a: " + PhaseNames[phaseIndex] + ".", 3f);
        if (pauseAfterPortal)
        {
            pauseAfterPortal = false;
            isPaused = true;
            overlaySelection = 0;
            ApplyPauseTimeScale();
        }
    }

    private IEnumerator TransitionToVictory()
    {
        ClearRoomProjectiles();
        int revealedSecrets = smokeRun ? 0 : CountWorldSecretsRevealed("Scadryk.");
        transitioning = true;
        ScadrykPortalVisual exitPortal = roomExit;
        Vector2 start = player.transform.position;
        Vector2 target = exitPosition;
        Vector2 nimaStart = target + new Vector2(-1.55f, 1.05f);
        var nimaObject = new GameObject("Nima crosses the restored threshold");
        if (levelRoot != null) nimaObject.transform.SetParent(levelRoot.transform, true);
        nimaObject.transform.position = nimaStart;
        nimaObject.transform.localScale = Vector3.one * WitnessScaleForPhase(2);
        var nimaRenderer = nimaObject.AddComponent<SpriteRenderer>();
        nimaRenderer.sprite = witnessSprite != null ? witnessSprite : CircleSprite;
        nimaRenderer.color = WitnessTintForPhase(2);
        nimaRenderer.sortingOrder = 16;
        if (!smokeRun) ScadrykAudio.Play(ScadrykCue.NimaFarewell);
        float elapsed = 0f;
        const float duration = 0.82f;
        while (elapsed < NimaDepartureDuration + duration)
        {
            elapsed += Time.deltaTime;
            float eased = NaraDepartureProgress(elapsed, duration);
            player.SetPortalTransitPose(Vector2.Lerp(start, target, eased), 1f - eased * 0.97f);
            float nimaProgress = NimaDepartureProgress(elapsed);
            nimaObject.transform.position = NimaDeparturePosition(nimaStart, target, nimaProgress);
            nimaObject.transform.localScale = Vector3.one * NimaDepartureScale(nimaProgress);
            Color nimaTint = WitnessTintForPhase(2);
            nimaTint.a *= NimaDepartureAlpha(nimaProgress);
            nimaRenderer.color = nimaTint;
            if (eased >= 0.5f && exitPortal != null) exitPortal.BeginClose();
            yield return null;
        }
        Destroy(nimaObject);
#if UNITY_EDITOR || SCADRYK_SMOKE
        nimaFarewellCompleted = true;
#endif
        yield return FadeScreen(1f, 0.45f);
        yield return ShowRestoredShore();
        RecordRoomSession();
        transitioning = false;
        pauseAfterPortal = false;
        transitionFade = 0f;
        victory = true;
        victoryOptionalSealCount = revealedSecrets;
        overlaySelection = 0;
        ScadrykAudio.Play(ScadrykCue.Victory);
        statusMessage = VictoryEndingTextForSecrets(victoryOptionalSealCount);
        if (!smokeRun) SaveCampaignEnding("Scadryk.", statusMessage);
    }

    internal static float NaraDepartureProgress(float elapsed, float duration) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - NimaDepartureDuration) / duration));

    private IEnumerator ShowRestoredShore()
    {
        Vector2 center = new Vector2(RoomSpacing * 5f, 0f);
        Transform shore = BuildRestoredShore(levelRoot.transform, center);
        Vector2 arrival = center + Vector2.left * 2.25f;
        ScadrykPortalVisual portal = ScadrykPortalVisual.Spawn(shore, arrival, portalSprite, PhaseAccentColors[2], 3.3f);
        player.SetPortalTransitPose(arrival, 0.025f);
        follow.SetTarget(null);
        follow.transform.position = new Vector3(center.x, center.y, -10f);
        if (audio != null) audio.SetContext(2, false);
        ShowStatus("O primeiro sino volta a chamar quem ficou na margem.", 3f);

        float elapsed = 0f;
        const float duration = 1.25f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transitionFade = 1f - progress;
            player.SetPortalTransitPose(Vector2.Lerp(arrival, center + Vector2.right * 0.75f, progress),
                Mathf.Lerp(0.025f, 1f, progress));
            yield return null;
        }
        if (portal != null) portal.BeginClose();
        if (!smokeRun) ScadrykAudio.Play(ScadrykCue.Memory);
        yield return new WaitForSeconds(0.5f);
    }

    private Transform BuildRestoredShore(Transform parent, Vector2 center)
    {
        var root = new GameObject("Restored shore epilogue");
        root.transform.SetParent(parent, false);
        var ground = MakeDecoration(root.transform, "Quiet coastal shore", center, new Vector2(38f, 16f),
            new Color(0.91f, 0.96f, 1f), false, -8);
        var renderer = ground.GetComponent<SpriteRenderer>();
        Sprite shoreArt = phaseApproachGroundSprites[2];
        if (shoreArt != null)
        {
            renderer.sprite = shoreArt;
            ground.transform.localScale = new Vector3(38f / shoreArt.bounds.size.x, 16f / shoreArt.bounds.size.y, 1f);
        }
        if (environmentSprites != null && environmentSprites.Length > 15)
        {
            PlaceProp(root.transform, 15, "The first bell rings again", center + new Vector2(2.65f, 1.15f),
                1.55f, false, Vector2.zero, Vector2.zero, ScadrykAmbientMotion.Glow, 0.55f);
            PlaceProp(root.transform, 14, "Lantern on the shore", center + new Vector2(-4.8f, 1.8f),
                1.15f, false, Vector2.zero, Vector2.zero);
        }
        return root.transform;
    }

    internal static float NimaDepartureProgress(float elapsed) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / NimaDepartureDuration));

    internal static Vector2 NimaDeparturePosition(Vector2 start, Vector2 target, float progress) =>
        Vector2.Lerp(start, target, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress)));

    internal static float NimaDepartureScale(float progress) =>
        WitnessScaleForPhase(2) * Mathf.Lerp(1f, 0.12f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress)));

    internal static float NimaDepartureAlpha(float progress) =>
        1f - Mathf.SmoothStep(0.38f, 1f, Mathf.Clamp01(progress));

    private IEnumerator FadeScreen(float targetAlpha, float duration)
    {
        float startAlpha = transitionFade;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            transitionFade = Mathf.Lerp(startAlpha, targetAlpha, Mathf.SmoothStep(0f, 1f, elapsed / duration));
            yield return null;
        }
        transitionFade = targetAlpha;
    }

    public void RestartCurrentRoom()
    {
        bool interludeWasPending = resumeFinalGuardianInterlude;
        string deathSource = player != null ? player.LastDamageSource : null;
        if (player != null) player.ResetCombatCooldowns();
        BuildPhase(phaseIndex, roomIndex, false, true, restoreOpenExit: roomExitUnlocked,
            restoreAnchorMask: activatedAnchorMask);
        resumeFinalGuardianInterlude = ShouldContinueFinalGuardianInterludeAfterRestart(interludeWasPending, resumeFinalGuardianInterlude);
        StartFinalGuardianInterlude();
        deathRecapSource = deathSource;
        ShowStatus(DeathRestartMessage(deathSource), 4.5f);
        deathRecapUntil = statusUntil;
    }

    internal static string DeathRestartMessage(string sourceLabel) => string.IsNullOrWhiteSpace(sourceLabel)
        ? "Você caiu. Vida restaurada. Poderes e memórias preservados."
        : "Você caiu para " + sourceLabel.Trim() + ". Vida restaurada. Poderes e memórias preservados.";

    public void RecordPlayerHitTaken() => roomHitsTaken++;

    public void RecordPlayerDeath()
    {
        roomDeaths++;
        if (audio != null) audio.ClearWarningCues();
    }

    private static void ClearRoomProjectiles()
    {
        foreach (ScadrykEnemyProjectile projectile in FindObjectsByType<ScadrykEnemyProjectile>())
            if (projectile != null)
            {
                projectile.gameObject.SetActive(false);
                Destroy(projectile.gameObject);
            }
    }

}
