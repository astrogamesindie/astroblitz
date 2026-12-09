// AstroCrawler - the first-time user experience (FTUE): the guided first run
// and the menu introductions after it. The rules live in FtueState and in
// RunController (isTutorialRun); this file is what the player sees: a coach
// layer (a pulsing ring on the target, an arrow and one line of text), the
// lessons' timing, the slow motion while one is open and the skip button.
// See DOCUMENTACAO_TECNICA.md, "FTUE".

using TMPro;

using UnityEngine;
using UnityEngine.UI;

namespace AstroCrawler
{
    public partial class GameUI
    {
        // ------------------------------------------------------------------
        // Coach layer
        // ------------------------------------------------------------------

        private RectTransform coachRoot;
        private CanvasGroup coachGroup;
        private Image coachDim;
        private RectTransform coachRing;
        private RectTransform coachArrow;
        private RectTransform coachBubble;
        private TMP_Text coachText;
        private RectTransform coachTarget;
        private float coachHideAt = -1f;
        private string coachKey;

        private Button ftueSkipButton;

        /// <summary>Slow motion while a combat lesson waits for its tap.</summary>
        private const float LessonTimeScale = 0.1f;

        private bool CoachVisible => coachRoot != null && coachRoot.gameObject.activeSelf;

        private void BuildCoach()
        {
            if (coachRoot != null || safeRoot == null) return;
            coachRoot = UIFactory.NewRect(safeRoot, "FtueCoach");
            UIFactory.Stretch(coachRoot);
            coachGroup = UIFactory.Group(coachRoot);
            // Taps go through to the game: the coach points, it never blocks.
            coachGroup.blocksRaycasts = false;
            coachGroup.interactable = false;

            coachDim = UIFactory.Rect(coachRoot, "Dim", new Color(0.005f, 0.01f, 0.025f, 0.5f), ArtLibrary.Pixel);
            UIFactory.Stretch(coachDim.rectTransform);
            coachDim.raycastTarget = false;

            var ring = UIFactory.Rect(coachRoot, "Ring", UIFactory.Evolved, ArtLibrary.IconRingFrame);
            ring.preserveAspect = true;
            ring.raycastTarget = false;
            coachRing = ring.rectTransform;
            UIFactory.GlowShadow(ring, WithAlpha(UIFactory.Evolved, 0.6f), 24f, 0.08f);

            var arrow = UIFactory.Rect(coachRoot, "Arrow", UIFactory.Evolved, ArtLibrary.IconNext);
            arrow.preserveAspect = true;
            arrow.raycastTarget = false;
            coachArrow = arrow.rectTransform;
            coachArrow.sizeDelta = new Vector2(72f, 72f);

            var bubble = UIFactory.Panel9(coachRoot, "Bubble", new Color(0.03f, 0.05f, 0.09f, 0.96f));
            bubble.raycastTarget = false;
            coachBubble = bubble.rectTransform;
            coachBubble.anchorMin = coachBubble.anchorMax = new Vector2(0.5f, 0.5f);
            coachBubble.pivot = new Vector2(0.5f, 0.5f);
            coachBubble.sizeDelta = new Vector2(UIFactory.Pick(900f, 880f), 120f);
            UIFactory.GlowShadow(bubble, WithAlpha(UIFactory.Evolved, 0.35f), 20f, 0.06f);
            coachText = UIFactory.Label(coachBubble, "Text", "", UIFactory.TextBody, UIFactory.Ink,
                TextAlignmentOptions.Center, true);
            UIFactory.Stretch(coachText.rectTransform, 20f);
            coachText.enableAutoSizing = true;
            coachText.fontSizeMin = 26f;
            coachText.fontSizeMax = 40f;
            coachText.raycastTarget = false;
            UIFactory.AddUnderlay(coachText);

            coachRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Points at <paramref name="target"/> (null: text only, near the
        /// bottom) with one line. <paramref name="seconds"/> > 0 hides it by
        /// itself after that long (real time). The key keeps a repeated call
        /// from restarting the animation.
        /// </summary>
        private void ShowCoach(string key, RectTransform target, string text, bool dim, float seconds = -1f)
        {
            BuildCoach();
            if (coachRoot == null) return;
            coachTarget = target;
            coachText.text = text;
            coachDim.enabled = dim;
            coachRing.gameObject.SetActive(target != null);
            coachArrow.gameObject.SetActive(target != null);
            coachHideAt = seconds > 0f ? Time.unscaledTime + seconds : -1f;
            coachRoot.SetAsLastSibling();
            if (coachKey == key && coachRoot.gameObject.activeSelf) return;
            coachKey = key;
            coachRoot.gameObject.SetActive(true);
            FadeScreenIn(coachGroup, 0.2f);
            Juice.PopIn(coachBubble, 1f, 0.3f, 0f, true);
            PlaceCoach();
        }

        private void HideCoach(string key = null)
        {
            if (!CoachVisible || (key != null && coachKey != key)) return;
            coachKey = null;
            coachTarget = null;
            coachRoot.gameObject.SetActive(false);
        }

        /// <summary>Follows the target every frame: it may move, scale or animate in.</summary>
        private void PlaceCoach()
        {
            if (!CoachVisible) return;
            if (coachHideAt > 0f && Time.unscaledTime >= coachHideAt) { HideCoach(); return; }
            coachRoot.SetAsLastSibling();
            var height = coachRoot.rect.height;
            if (coachTarget == null || !coachTarget.gameObject.activeInHierarchy)
            {
                coachRing.gameObject.SetActive(false);
                coachArrow.gameObject.SetActive(false);
                coachBubble.anchoredPosition = new Vector2(0f, -height * 0.5f + UIFactory.Pick(260f, 420f));
                return;
            }
            coachRing.gameObject.SetActive(true);
            coachArrow.gameObject.SetActive(true);

            var centre = (Vector2)coachRoot.InverseTransformPoint(coachTarget.TransformPoint(coachTarget.rect.center));
            var scale = coachRoot.lossyScale.x > 0f ? coachTarget.lossyScale.x / coachRoot.lossyScale.x : 1f;
            var size = coachTarget.rect.size * scale;
            var diameter = Mathf.Max(size.x, size.y) + 36f;
            var pulse = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f);
            coachRing.anchoredPosition = centre;
            coachRing.sizeDelta = Vector2.one * diameter * pulse;

            // Arrow and bubble on the side with more room: above a target in
            // the lower half, below one in the upper half.
            var above = centre.y < 0f;
            var side = above ? 1f : -1f;
            var bob = 10f * Mathf.Sin(Time.unscaledTime * 5f);
            coachArrow.anchoredPosition = new Vector2(centre.x, centre.y + side * (diameter * 0.5f + 52f + bob));
            coachArrow.localRotation = Quaternion.Euler(0f, 0f, above ? -90f : 90f);
            var bubbleY = centre.y + side * (diameter * 0.5f + 120f + coachBubble.sizeDelta.y * 0.5f);
            var limit = height * 0.5f - coachBubble.sizeDelta.y * 0.5f - 24f;
            var halfWidth = coachRoot.rect.width * 0.5f - coachBubble.sizeDelta.x * 0.5f - 24f;
            coachBubble.anchoredPosition = new Vector2(Mathf.Clamp(centre.x, -halfWidth, halfWidth),
                Mathf.Clamp(bubbleY, -limit, limit));
        }

        // ------------------------------------------------------------------
        // Start-up
        // ------------------------------------------------------------------

        private bool ftueAutoStarted;

        /// <summary>
        /// Marks veterans (any progress at all) as past the FTUE, once, before
        /// anything is shown. Called from Bind.
        /// </summary>
        private void InitializeFtue()
        {
            var veteran = WelcomeLogin.Claimed > 0;
            for (var i = 0; i < config.ships.Count && !veteran; i++)
            {
                var id = config.ships[i].id;
                veteran = StageProgress.ClearedCount(id) > 0 || run.passiveUpgrades.TotalLevel(id) > 0;
            }
            FtueState.EnsureInitialized(veteran);
        }

        /// <summary>A new player goes straight into the guided run, once per launch.</summary>
        private void TickFtueAutoStart()
        {
            if (ftueAutoStarted || !FtueState.TutorialPending || run.phase != RunPhase.ShipSelection ||
                mainMenu == null || !mainMenu.gameObject.activeInHierarchy) return;
            if (updateGate != null && updateGate.BlocksPlay) return;
            ftueAutoStarted = true;
            var vanguard = config.GetShip(ShipUnlocks.FreeShipId);
            if (vanguard == null) return;
            selectedShipId = vanguard.id;
            passiveShipId = vanguard.id;
            PlayerPrefs.SetString(SelectedShipKey, vanguard.id);
            run.SelectStage(0, vanguard.id);
            run.SelectCampaign();
            StartSelectedShip();
        }

        // ------------------------------------------------------------------
        // The guided run
        // ------------------------------------------------------------------

        private float ftueRunClock;
        private bool ftueLessonSlow;
        private float ftueAmbushAt = -1f;
        private float ftueDefeatAt = -1f;
        private float ftueBossPromptEnd = -1f;

        /// <summary>Called every frame from Update.</summary>
        private void TickFtue()
        {
            TickFtueAutoStart();
            if (run.isTutorialRun) TickTutorialRun();
            else
            {
                if (ftueSkipButton != null) ftueSkipButton.gameObject.SetActive(false);
                // The guided run hides pause and speed until its first lesson;
                // every other run has them.
                if (pauseButton != null && !pauseButton.gameObject.activeSelf) pauseButton.gameObject.SetActive(true);
                if (speedButton != null && !speedButton.gameObject.activeSelf) speedButton.gameObject.SetActive(true);
                if (ftueLessonSlow) EndLessonSlow();
                TickMenuCoach();
            }
            PlaceCoach();
        }

        private void TickTutorialRun()
        {
            var fighting = run.phase == RunPhase.WaveInProgress;
            var abilityTaught = FtueState.IsLessonDone(FtueState.Lesson.Ability);

            // Pause and speed come back once the first lesson is done; the
            // skip button with them.
            if (pauseButton != null) pauseButton.gameObject.SetActive(abilityTaught);
            if (speedButton != null) speedButton.gameObject.SetActive(abilityTaught);
            BuildSkipButton();
            if (ftueSkipButton != null) ftueSkipButton.gameObject.SetActive(abilityTaught && fighting);

            if (!fighting)
            {
                if (ftueLessonSlow) EndLessonSlow();
                HideCoach("intro");
                HideCoach("ability");
                HideCoach("boss");
                HideCoach("ambush");
                TickTutorialDefeat();
                return;
            }
            HideCoach("revive");
            ftueRunClock += Time.deltaTime;
            var ship = run.ship;
            var ready = ship != null && ship.isAlive && ship.Special != null &&
                ship.SpecialCooldownLeft <= 0f && ship.SpecialActiveLeft <= 0f;

            // 1. The ship fires by itself (wave 1, first seconds).
            if (run.waveIndex == 1 && !FtueState.IsLessonDone(FtueState.Lesson.Intro))
            {
                ShowCoach("intro", null, L("Sua nave atira sozinha. Sobreviva!", "Your ship fires by itself. Survive!",
                    "Tu nave dispara sola. ¡Sobrevive!"), false, 3.5f);
                FtueState.MarkLesson(FtueState.Lesson.Intro);
            }

            // 2. The ability: a few seconds into wave 1, with enemies on screen.
            if (!abilityTaught)
            {
                if (run.waveIndex == 1 && ftueRunClock >= 8f && ready && world.aliveCount > 0 && specialControl != null)
                {
                    BeginLessonSlow();
                    ShowCoach("ability", specialControl.transform as RectTransform,
                        L("Toque para atirar o dobro!", "Tap to fire twice as fast!", "¡Toca para disparar el doble!"), true);
                }
                if (ship != null && ship.SpecialActiveLeft > 0f)
                {
                    FtueState.MarkLesson(FtueState.Lesson.Ability);
                    EndLessonSlow();
                    HideCoach("ability");
                }
            }

            // 4. The ambush: wave 6, the scripted defeat (before the one revive is spent).
            if (run.waveIndex == 6 && !FtueState.IsLessonDone(FtueState.Lesson.Revive) && !run.reviveSpent)
            {
                if (ftueAmbushAt < 0f)
                {
                    ftueAmbushAt = Time.unscaledTime + 2f;
                    ShowCoach("ambush", null, L("EMBOSCADA! Eles vêm de todos os lados!", "AMBUSH! They come from every side!",
                        "¡EMBOSCADA! ¡Vienen de todos lados!"), false, 4f);
                    Sfx.Play(Sound.BossIncoming);
                }
                else if (ftueDefeatAt < 0f && Time.unscaledTime >= ftueAmbushAt)
                {
                    run.TutorialAmbush();
                    ftueDefeatAt = Time.unscaledTime + 6f;
                }
                else if (ftueDefeatAt > 0f && Time.unscaledTime >= ftueDefeatAt)
                {
                    run.TutorialForceDefeat();
                }
            }

            // 5. The boss: use the ability on it.
            if (run.waveIndex >= RunController.WavesPerRun && world.boss != null &&
                !FtueState.IsLessonDone(FtueState.Lesson.Boss) && ready && specialControl != null)
            {
                if (ftueBossPromptEnd < 0f)
                {
                    ftueBossPromptEnd = Time.unscaledTime + 4f;
                    BeginLessonSlow();
                    ShowCoach("boss", specialControl.transform as RectTransform,
                        L("Use a habilidade no chefe!", "Use your ability on the boss!", "¡Usa la habilidad contra el jefe!"), true);
                }
            }
            if (ftueBossPromptEnd > 0f && (Time.unscaledTime >= ftueBossPromptEnd || (ship != null && ship.SpecialActiveLeft > 0f)))
            {
                ftueBossPromptEnd = 0f;
                FtueState.MarkLesson(FtueState.Lesson.Boss);
                EndLessonSlow();
                HideCoach("boss");
            }
        }

        /// <summary>The defeat screen of the guided run: only the free revive, explained.</summary>
        private void TickTutorialDefeat()
        {
            if (run.phase != RunPhase.Defeat || !run.CanRevive) return;
            if (againButton != null) againButton.gameObject.SetActive(false);
            if (endMenuButton != null) endMenuButton.gameObject.SetActive(false);
            if (reviveAdButton == null) return;
            reviveAdButton.gameObject.SetActive(true);
            reviveAdButton.interactable = true;
            SetButtonLabel(reviveAdButton, L("REVIVER · GRÁTIS", "REVIVE · FREE", "REVIVIR · GRATIS"));
            if (reviveAdStatus != null) reviveAdStatus.gameObject.SetActive(false);
            ShowCoach("revive", reviveAdButton.transform as RectTransform,
                L("Normalmente custa um vídeo. Este é por nossa conta.", "It usually costs a video. This one is on us.",
                    "Normalmente cuesta un video. Este corre por nuestra cuenta."), true);
        }

        /// <summary>The guided run's revive (WatchReviveAd hands it here): free, clears the swarm.</summary>
        private bool TryTutorialRevive()
        {
            if (!run.isTutorialRun || !run.CanRevive) return false;
            HideCoach("revive");
            if (againButton != null) againButton.gameObject.SetActive(true);
            if (endMenuButton != null) endMenuButton.gameObject.SetActive(true);
            if (run.TutorialRevive()) FtueState.MarkLesson(FtueState.Lesson.Revive);
            ftueAmbushAt = ftueDefeatAt = -1f;
            return true;
        }

        private void BeginLessonSlow()
        {
            if (ftueLessonSlow || run.phase != RunPhase.WaveInProgress) return;
            ftueLessonSlow = true;
            if (JuiceDirector.Instance != null) JuiceDirector.Instance.ClearHitStop();
            Time.timeScale = LessonTimeScale;
        }

        private void EndLessonSlow()
        {
            if (!ftueLessonSlow) return;
            ftueLessonSlow = false;
            if (run.phase == RunPhase.WaveInProgress && Time.timeScale > 0f) Time.timeScale = GameSpeed.Multiplier;
        }

        /// <summary>Resets the per-run lesson timers when a guided run starts.</summary>
        private void ResetTutorialRunState()
        {
            ftueRunClock = 0f;
            ftueAmbushAt = ftueDefeatAt = -1f;
            ftueBossPromptEnd = -1f;
            ftueLessonSlow = false;
        }

        private void BuildSkipButton()
        {
            if (ftueSkipButton != null || hudRoot == null) return;
            ftueSkipButton = UIFactory.Button(hudRoot, "FtueSkip", L("PULAR TUTORIAL", "SKIP TUTORIAL", "SALTAR TUTORIAL"),
                new Color(0.03f, 0.05f, 0.09f, 0.85f), UIFactory.InkDim, 24, Sound.Back);
            // Under the speed button: out of the way, but there.
            UIFactory.Place(ftueSkipButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(-24f, -312f),
                new Vector2(220f, 64f));
            Rebind(ftueSkipButton, SkipTutorial);
            ftueSkipButton.gameObject.SetActive(false);
        }

        /// <summary>Leaves the guided run for the menu; level 1 stays to be won, the menu tour still runs.</summary>
        private void SkipTutorial()
        {
            if (!run.isTutorialRun) return;
            FtueState.MarkTutorialDone();
            HideCoach();
            EndLessonSlow();
            run.Restart();
        }

        // Pick screen lessons (called from ShowEvolutionScreen and the refresh code).

        private bool TutorialHidesRefresh => run.isTutorialRun && run.tutorialPick == 1;

        private string TutorialPickHint()
        {
            if (!run.isTutorialRun) return null;
            if (run.tutorialPick == 1)
                return L("Subiu de nível! Escolha uma melhoria.", "Level up! Pick an upgrade.", "¡Subiste de nivel! Elige una mejora.");
            if (run.tutorialPick == 2 && !FtueState.IsLessonDone(FtueState.Lesson.Refresh))
                return L("Não gostou de uma carta? Troque por outra, de graça.", "Don't like a card? Swap it for free.",
                    "¿No te gusta una carta? Cámbiala gratis.");
            return null;
        }

        /// <summary>Points at the refresh pill of the card the lesson asks to swap, once the cards have landed.</summary>
        private void PointTutorialRefresh()
        {
            if (!run.isTutorialRun || run.tutorialPick != 2 || FtueState.IsLessonDone(FtueState.Lesson.Refresh)) return;
            var choices = run.cards.Choices;
            for (var i = 0; i < choices.Count && i < evolutionWidgets.Count; i++)
            {
                if (choices[i].definition.id != RunController.TutorialSwapCard) continue;
                var pill = evolutionWidgets[i].RefreshButtonRect;
                if (pill == null) return;
                ShowCoach("refresh", pill, L("Troque esta carta: a primeira troca é grátis.",
                    "Swap this card: the first swap is free.", "Cambia esta carta: el primer cambio es gratis."), false);
                return;
            }
        }

        private void TutorialPickMade()
        {
            if (!run.isTutorialRun) return;
            if (run.tutorialPick == 1) FtueState.MarkLesson(FtueState.Lesson.Pick);
            if (run.tutorialPick == 2) FtueState.MarkLesson(FtueState.Lesson.Refresh);
            HideCoach("refresh");
        }

        private void TutorialRefreshUsed()
        {
            if (!run.isTutorialRun) return;
            FtueState.MarkLesson(FtueState.Lesson.Refresh);
            HideCoach("refresh");
        }

        // ------------------------------------------------------------------
        // Menu introductions
        // ------------------------------------------------------------------

        private bool MenuBusy => WelcomePopupOpen || RewardsPopupOpen || StorePopupOpen || StarterPopupOpen ||
            LoginPromptOpen || BaseDeckRevealOpen || ReleaseNotesPopupOpen;

        private void TickMenuCoach()
        {
            var onMenu = run.phase == RunPhase.ShipSelection && mainMenu != null && mainMenu.gameObject.activeInHierarchy;
            if (!onMenu || FtueState.TutorialPending || MenuBusy)
            {
                HideCoach("menu");
                return;
            }

            var step = FtueState.CurrentMenuStep;
            // Steps without a screen to point at move on by themselves.
            if (step == FtueState.MenuStep.Welcome && !WelcomeLogin.CanClaimToday)
                FtueState.CompleteMenuStep(FtueState.MenuStep.Welcome);
            if (step == FtueState.MenuStep.AfterLevel2 && StageProgress.ClearedCount(ShipUnlocks.FreeShipId) >= 2)
                FtueState.CompleteMenuStep(FtueState.MenuStep.AfterLevel2);
            step = FtueState.CurrentMenuStep;

            RectTransform target = null;
            string text = null;
            switch (step)
            {
                case FtueState.MenuStep.Upgrades:
                    target = mainMenu.Find("Tile_" + MenuSection.Upgrades) as RectTransform;
                    text = L("Fique mais forte para sempre: melhore sua nave.", "Get stronger for good: upgrade your ship.",
                        "Hazte más fuerte para siempre: mejora tu nave.");
                    break;
                case FtueState.MenuStep.BaseDeck:
                    target = mainMenu.Find("Tile_" + MenuSection.BaseDeck) as RectTransform;
                    text = L("Sua carta nova já está no deck base.", "Your new card is in the base deck.",
                        "Tu carta nueva ya está en el mazo base.");
                    break;
                case FtueState.MenuStep.Play:
                    target = playButton != null ? playButton.transform as RectTransform : null;
                    text = L("Próximo: Nível 2. Vamos lá!", "Next: Level 2. Let's go!", "Siguiente: Nivel 2. ¡Vamos!");
                    break;
                case FtueState.MenuStep.Ships:
                    target = mainMenu.Find("Tile_" + MenuSection.Ships) as RectTransform;
                    text = string.Format(L("No {0}º dia de login você ganha créditos para uma nave nova.",
                        "On login day {0} you get credits for a new ship.", "El {0}º día de conexión ganas créditos para una nave nueva."),
                        WelcomeLogin.Days);
                    break;
                case FtueState.MenuStep.Daily:
                    if (FtueState.DaysSinceInstall >= 1 && rewardsButton != null)
                    {
                        target = rewardsButton.transform as RectTransform;
                        text = L("Seu presente diário chegou.", "Your daily gift is here.", "Tu regalo diario llegó.");
                    }
                    break;
                case FtueState.MenuStep.Squadron:
                    if (FtueState.DaysSinceInstall >= 1)
                    {
                        target = mainMenu.Find("StageSelect") as RectTransform;
                        text = L("Novo modo: monte sua esquadrilha.", "New mode: build your squadron.",
                            "Nuevo modo: arma tu escuadrilla.");
                    }
                    break;
            }

            if (target != null && text != null)
            {
                ShowCoach("menu", target, text, false);
                return;
            }
            HideCoach("menu");
            TickNextGiftCard();
        }

        /// <summary>Menu navigation reports here, so the step pointing at a screen completes when it opens.</summary>
        private void FtueMenuSectionOpened(MenuSection section)
        {
            HideCoach("menu");
            switch (section)
            {
                case MenuSection.Upgrades: FtueState.CompleteMenuStep(FtueState.MenuStep.Upgrades); break;
                case MenuSection.BaseDeck: FtueState.CompleteMenuStep(FtueState.MenuStep.BaseDeck); break;
                case MenuSection.Play: FtueState.CompleteMenuStep(FtueState.MenuStep.Play); break;
                case MenuSection.Ships: FtueState.CompleteMenuStep(FtueState.MenuStep.Ships); break;
                case MenuSection.Modes: FtueState.CompleteMenuStep(FtueState.MenuStep.Squadron); break;
            }
        }

        private void FtueRewardsOpened()
        {
            HideCoach("menu");
            FtueState.CompleteMenuStep(FtueState.MenuStep.Daily);
        }

        // ------------------------------------------------------------------
        // "Tomorrow" card
        // ------------------------------------------------------------------

        private bool nextGiftPending;

        /// <summary>A run ended: the next time the menu settles, say what tomorrow brings.</summary>
        private void FtueRunEnded()
        {
            nextGiftPending = true;
        }

        /// <summary>
        /// Back on the menu after a run, once today's welcome reward is
        /// collected: a short card with tomorrow's reward and the time left.
        /// </summary>
        private void TickNextGiftCard()
        {
            if (!nextGiftPending || WelcomeLogin.Finished || WelcomeLogin.CanClaimToday) return;
            nextGiftPending = false;
            var day = WelcomeLogin.NextDay;
            string reward;
            switch (WelcomeLogin.KindOf(day))
            {
                case WelcomeLogin.RewardKind.Card:
                    reward = L("uma carta do deck base", "a base deck card", "una carta del mazo base");
                    break;
                case WelcomeLogin.RewardKind.ShipCredits:
                    reward = L("créditos para uma nave nova", "credits for a new ship", "créditos para una nave nueva");
                    break;
                default:
                    reward = WelcomeLogin.CreditsFor(day) + L(" créditos", " credits", " créditos");
                    break;
            }
            var left = System.DateTime.Now.Date.AddDays(1) - System.DateTime.Now;
            var clock = string.Format("{0:00}:{1:00}", (int)left.TotalHours, left.Minutes);
            ShowCoach("tomorrow", null, string.Format(L("Amanhã: {0}. Libera em {1}.", "Tomorrow: {0}. Unlocks in {1}.",
                "Mañana: {0}. Se libera en {1}."), reward, clock), false, 5f);
        }
    }
}
