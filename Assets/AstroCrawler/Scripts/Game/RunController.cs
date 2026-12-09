// AstroCrawler - the run state machine (GDD 2).
//
// One run is: use the selected ship and stage, pick a starting upgrade, and
// survive ten waves that follow one another without a break. Kills drop XP;
// XP raises the ship's level, and every level is one permanent upgrade pick,
// taken in the middle of the fight with the game frozen. The boss sheds XP as
// it loses health, so the last wave has picks too. Death at any point ends it.
// This class owns that loop and nothing else - combat lives in CombatWorld,
// card rules in CardSystem, presentation in GameUI.

using System;

using UnityEngine;

namespace AstroCrawler
{
    public class RunController : MonoBehaviour
    {
        /// <summary>A full run is ten waves (GDD 1).</summary>
        public const int WavesPerRun = 10;

        public RunPhase phase { get; private set; }
        public int waveIndex { get; private set; }
        public int stageIndex { get; private set; }
        public RunMode mode { get; private set; }

        /// <summary>The ranked endless mode (score goes to the leaderboard).</summary>
        public bool isEndless => mode == RunMode.Endless;

        /// <summary>Squadron: default ship, a wingman instead of an upgrade every SquadronPickEvery levels.</summary>
        public bool isSquadron => mode == RunMode.Squadron;

        /// <summary>Endless or Squadron: waves never run out, the run ends on death.</summary>
        public bool isInfinite => mode != RunMode.Campaign;

        public bool endlessUnlocked => StageCatalog.EndlessUnlocked(config);
        public int completedWaves { get; private set; }
        public int earnedCredits => runCreditsPaid;
        public string modeName => isSquadron ? SquadronName : isEndless ? StageCatalog.EndlessName : StageCatalog.Name(stageIndex);
        public int waveTrackLength => isInfinite ? StageCatalog.EndlessCycleLength : WavesPerRun;
        public int waveTrackIndex => isInfinite ? Mathf.Max(0, waveIndex - 1) % StageCatalog.EndlessCycleLength : waveIndex - 1;

        public static string SquadronName => GameLocalization.Choose("MODO ESQUADRÃO", "SQUADRON MODE", "MODO ESCUADRÓN");

        /// <summary>Every this many levels the pick is a wingman instead of an upgrade (while a corner is free).</summary>
        public const int SquadronPickEvery = 3;

        private const string SquadronBestKey = "AstroCrawler.Squadron.v1.best";

        /// <summary>Best Squadron score on this device (kept apart from the endless ranking).</summary>
        public static int SquadronBest => PlayerPrefs.GetInt(SquadronBestKey, 0);

        public bool SelectEndless()
        {
            if (phase != RunPhase.ShipSelection || !endlessUnlocked) return false;
            mode = RunMode.Endless;
            return true;
        }

        /// <summary>Squadron is open from the start: it always flies the free ship.</summary>
        public bool SelectSquadron()
        {
            if (phase != RunPhase.ShipSelection) return false;
            mode = RunMode.Squadron;
            return true;
        }

        /// <summary>Back to the campaign, on the stage that was selected before.</summary>
        public void SelectCampaign()
        {
            if (phase == RunPhase.ShipSelection) mode = RunMode.Campaign;
        }

        // ------------------------------------------------------------------
        // Guided first run (FTUE)
        // ------------------------------------------------------------------

        /// <summary>
        /// The new player's first run: Campaign level 1 with the free ship
        /// while FtueState.TutorialPending. It plays the normal stage with a
        /// script on top (GameUI.Ftue): no level-1 pick, softer hits, a weaker
        /// boss, scripted picks, a scripted ambush and a free revive.
        /// </summary>
        public bool isTutorialRun { get; private set; }

        /// <summary>Hits taken in the guided run, and during its ambush.</summary>
        public const float TutorialDamageScale = 0.6f;
        public const float TutorialAmbushDamageScale = 8f;
        public const float TutorialBossHealthScale = 0.6f;

        /// <summary>The guided run's picks, in order (missing or locked cards are filled at random).</summary>
        public static readonly string[] TutorialFirstPick = { "double_attack", "engine_overload", "shield" };
        public static readonly string[] TutorialSecondPick = { "battle_fury", "piercing_shot", "missiles" };

        /// <summary>The card the refresh lesson asks the player to swap (Cura por Abate: nothing to heal yet).</summary>
        public const string TutorialSwapCard = "battle_fury";

        /// <summary>What the refresh lesson's swap brings in, first that can come up.</summary>
        public static readonly string[] TutorialSwapInto = { "black_hole", "wild_volley", "overdrive_recharge" };

        /// <summary>Card picks made in this guided run (1 = the first).</summary>
        public int tutorialPick { get; private set; }

        /// <summary>The scripted ambush: an interceptor swarm from every side, hitting hard.</summary>
        public void TutorialAmbush()
        {
            if (!isTutorialRun || phase != RunPhase.WaveInProgress || ship == null || !ship.isAlive) return;
            PlayerShip.IncomingDamageScale = TutorialAmbushDamageScale;
            for (var i = 0; i < 10; i++) world.SpawnOnRing(EnemyKind.Interceptor);
        }

        /// <summary>Ends the ambush in a defeat if the swarm has not done it yet (the lesson is the revive).</summary>
        public void TutorialForceDefeat()
        {
            if (!isTutorialRun || phase != RunPhase.WaveInProgress || ship == null || !ship.isAlive) return;
            ship.TakeDamage(ship.maxHp * 4f / Mathf.Max(0.01f, PlayerShip.IncomingDamageScale));
        }

        /// <summary>The guided run revives for free, once, and clears the swarm.</summary>
        public bool TutorialRevive()
        {
            if (!isTutorialRun || !CanRevive) return false;
            PlayerShip.IncomingDamageScale = TutorialDamageScale;
            // A copy: despawning takes the enemy out of the world's list.
            var swarm = new System.Collections.Generic.List<Enemy>(world.Enemies);
            for (var i = 0; i < swarm.Count; i++)
            {
                var enemy = swarm[i];
                if (enemy != null && enemy.isAlive && !enemy.isBoss) world.RemoveEnemy(enemy);
            }
            return ReviveFromReward();
        }

        // ------------------------------------------------------------------
        // Squadron
        // ------------------------------------------------------------------

        /// <summary>The allied ships of the current Squadron run; null in the other modes.</summary>
        public SquadronWing wing { get; private set; }

        /// <summary>True while the pick on screen is a wingman (ship + corner) rather than an upgrade.</summary>
        public bool isWingmanPick { get; private set; }

        private readonly System.Collections.Generic.List<ShipDefinition> wingmanOffers =
            new System.Collections.Generic.List<ShipDefinition>();

        /// <summary>The ships offered for the wingman pick on screen (up to three).</summary>
        public System.Collections.Generic.IReadOnlyList<ShipDefinition> WingmanOffers => wingmanOffers;

        /// <summary>The level the pick on screen pays for.</summary>
        public int claimingLevel => level - pendingPicksAfterThis;

        private bool ShouldOfferWingman()
        {
            return isSquadron && wing != null && wing.FreeSlots > 0 && !startingPick &&
                claimingLevel % SquadronPickEvery == 0;
        }

        /// <summary>
        /// Ships that can be offered as wingmen. The seasonal Christmas ships
        /// (noel, arvore, neve - ShipUnlocks.IsAvailableForAcquisition) stay
        /// out: they are not finished yet.
        /// </summary>
        public static bool IsWingmanEligible(ShipDefinition ship)
        {
            return ship != null && ShipUnlocks.IsAvailableForAcquisition(ship.id);
        }

        private bool PrepareWingmanOffers()
        {
            wingmanOffers.Clear();
            // The ship being flown is never offered as its own wingman.
            var flownId = ship != null && ship.definition != null ? ship.definition.id : null;
            var candidates = new System.Collections.Generic.List<ShipDefinition>();
            for (var i = 0; i < config.ships.Count; i++)
            {
                var candidate = config.ships[i];
                if (!IsWingmanEligible(candidate) || candidate.id == flownId || wing.Contains(candidate.id)) continue;
                candidates.Add(candidate);
            }
            // Every eligible ship already flies with us: repeats are allowed then
            // (still never the flown ship).
            if (candidates.Count == 0)
            {
                for (var i = 0; i < config.ships.Count; i++)
                {
                    var candidate = config.ships[i];
                    if (IsWingmanEligible(candidate) && candidate.id != flownId) candidates.Add(candidate);
                }
            }
            candidates.Shuffle();
            for (var i = 0; i < candidates.Count && wingmanOffers.Count < CardSystem.ChoiceCount; i++)
                wingmanOffers.Add(candidates[i]);
            return wingmanOffers.Count > 0;
        }

        // ------------------------------------------------------------------
        // Upgrade card refresh
        // ------------------------------------------------------------------

        /// <summary>
        /// Card refreshes that cost nothing on each upgrade pick screen; every
        /// one after that costs a rewarded ad (GameUI). Resets on the next pick.
        /// </summary>
        public const int FreeCardRefreshesPerPick = 1;

        /// <summary>The next refresh on this pick screen is free.</summary>
        public bool FreeCardRefreshLeft => cards.RefreshesThisPick < FreeCardRefreshesPerPick;

        /// <summary>The upgrade choice at <paramref name="index"/> can be swapped now.</summary>
        public bool CanRefreshChoice(int index)
        {
            return phase == RunPhase.UpgradeSelection && !isWingmanPick && cards.CanRefresh(index);
        }

        /// <summary>Swaps one upgrade choice for another card (the UI settles the cost first).</summary>
        public bool RefreshChoice(int index)
        {
            if (!CanRefreshChoice(index)) return false;
            // The guided run's lesson swap is promised a strong card.
            var preferred = isTutorialRun && cards.Choices[index].definition.id == TutorialSwapCard ? TutorialSwapInto : null;
            return cards.RefreshChoice(index, preferred);
        }

        /// <summary>Prepares the next pick: a wingman on every SquadronPickEvery-th level, else upgrades.</summary>
        private bool PrepareNextPick()
        {
            isWingmanPick = false;
            if (ShouldOfferWingman() && PrepareWingmanOffers())
            {
                isWingmanPick = true;
                return true;
            }
            if (isTutorialRun)
            {
                tutorialPick++;
                if (tutorialPick == 1) { cards.PrepareChoicesFrom(TutorialFirstPick); return cards.Choices.Count > 0; }
                if (tutorialPick == 2) { cards.PrepareChoicesFrom(TutorialSecondPick); return cards.Choices.Count > 0; }
            }
            cards.PrepareChoices();
            return cards.Choices.Count > 0;
        }

        /// <summary>Places the chosen ship on a free corner; resumes the fight like an upgrade pick.</summary>
        public bool ConfirmWingman(ShipDefinition chosen, int slot)
        {
            if (phase != RunPhase.UpgradeSelection || !isWingmanPick || ship == null || !ship.isAlive ||
                wing == null || chosen == null || !wingmanOffers.Contains(chosen))
            {
                return false;
            }
            if (!wing.Place(chosen, slot)) return false;
            // The wingman brings its special (a button next to the main one)
            // and its exclusive cards, which can now come up in the picks.
            ship.AddWingSpecial(chosen);
            var shipId = chosen.id;
            cards.AddShipCards(chosen, config, card => cardUnlocks.IsUnlocked(card, shipId));
            isWingmanPick = false;
            wingmanOffers.Clear();
            ResumeAfterPick();
            return true;
        }

        /// <summary>Endless points of this run (EndlessScore); 0 in the campaign.</summary>
        public int score { get; private set; }

        /// <summary>True when the endless run that just ended beat the local record.</summary>
        public bool newRecord { get; private set; }

        /// <summary>Ship level inside this run. Starts at 1; each further level is one pick.</summary>
        public int level { get; private set; }

        /// <summary>XP collected towards the next level.</summary>
        public int xp { get; private set; }

        public int xpToNext
        {
            get { return config != null ? config.progression.XpForLevel(level) : 1; }
        }

        public float xpFraction
        {
            get { return isMaxLevel ? 1f : Mathf.Clamp01(xp / (float)xpToNext); }
        }

        /// <summary>True once the ship reached the level cap; no more XP is dropped or counted.</summary>
        public bool isMaxLevel
        {
            get
            {
                if (isInfinite) return level >= 12;
                return config != null && config.progression.maxLevel > 0 &&
                    level >= config.progression.maxLevel;
            }
        }

        /// <summary>
        /// Levels already earned beyond the pick on screen. Several can arrive
        /// together; the pick screen uses this to name the level it is paying.
        /// </summary>
        public int pendingPicksAfterThis
        {
            get { return Mathf.Max(0, pendingPicks - 1); }
        }

        /// <summary>Enemies left in the current wave; see WaveController.RemainingEnemies.</summary>
        public int enemiesRemaining
        {
            get { return waves != null ? waves.RemainingEnemies() : 0; }
        }

        private const string SelectedStageKey = "AstroCrawler.SelectedStage";

        public CardSystem cards { get; private set; }
        public PlayerShip ship { get; private set; }
        public ShipDefinition shipDefinition { get; private set; }
        public PassiveUpgrades passiveUpgrades { get; private set; }

        /// <summary>Which base deck and exclusive cards can come up (CardUnlocks).</summary>
        public CardUnlocks cardUnlocks { get; private set; }

        /// <summary>Which ships the player owns (Vanguarda-7 free, the rest bought).</summary>
        public ShipUnlocks shipUnlocks { get; private set; }
        private float xpRemainder;

        public event Action<RunPhase> onPhaseChanged;
        public event Action<WaveDefinition> onWaveStarted;
        public event Action<int> onWaveCleared;

        /// <summary>Raised when collected XP crosses a level, with the new level.</summary>
        public event Action<int> onLevelUp;

        private GameConfig config;
        private CombatWorld world;
        private EffectRunner effects;
        private WaveController waves;

        // Levels earned whose pick has not been made yet. XP can arrive while
        // the game is paused for something else, or several levels at once.
        private int pendingPicks;

        // The pick shown before the first wave: confirming it starts the run
        // instead of resuming a fight.
        private bool startingPick;

        // A wave that was beaten while a pick was on screen; it is completed
        // when the fight resumes, or the run would stall with an empty arena.
        private bool waveClearPending;

        // Counts down the breather between a cleared wave and the next one.
        private float nextWaveTimer = -1f;

        private int bossDropsGiven;
        private float runTime;
        private bool reviveUsed;
        private int runCreditsPaid;

        /// <summary>True when the run that just ended beat its stage for the first time.</summary>
        public bool stageNewlyCleared { get; private set; }
        /// <summary>This run's one revive was already used.</summary>
        public bool reviveSpent => reviveUsed;

        public bool CanRevive => !isInfinite && phase == RunPhase.Defeat && !reviveUsed && ship != null && !ship.isAlive;

        public float runDuration
        {
            get { return runTime; }
        }

        public void Initialize(GameConfig config, CombatWorld world, EffectRunner effects, WaveController waves)
        {
            this.config = config;
            this.world = world;
            this.effects = effects;
            this.waves = waves;
            passiveUpgrades = new PassiveUpgrades();
            cardUnlocks = new CardUnlocks(config, passiveUpgrades);
            shipUnlocks = new ShipUnlocks(passiveUpgrades);
            stageIndex = Mathf.Clamp(PlayerPrefs.GetInt(SelectedStageKey, 0), 0, StageCatalog.Count - 1);

            cards = new CardSystem();
            level = 1;

            waves.onWaveCleared -= HandleWaveCleared;
            waves.onWaveCleared += HandleWaveCleared;
            world.onEnemyKilled -= HandleEnemyKilled;
            world.onEnemyKilled += HandleEnemyKilled;

            SetPhase(RunPhase.ShipSelection);
        }

        private void OnDestroy()
        {
            if (waves != null) waves.onWaveCleared -= HandleWaveCleared;
            if (world != null) world.onEnemyKilled -= HandleEnemyKilled;
        }

        private void Update()
        {
            if (phase != RunPhase.WaveInProgress)
            {
                return;
            }

            var dt = Time.deltaTime;
            runTime += dt;
            if (ship != null) ship.TickSpecial(dt);

            TickBossDrops();

            if (nextWaveTimer >= 0f)
            {
                nextWaveTimer -= dt;
                if (nextWaveTimer < 0f)
                {
                    StartNextWave();
                }
            }

            // Not while time is stopped: the pause menu and the upgrade
            // details hold the game at zero and a pick opening underneath
            // them would be answered blind.
            if (pendingPicks > 0 && Time.timeScale > 0f)
            {
                OpenLevelPick();
            }
        }

        // ------------------------------------------------------------------
        // Run lifecycle
        // ------------------------------------------------------------------

        /// <summary>
        /// Selects a stage for a ship. Refused (false) when that ship has not
        /// beaten the stage before it.
        /// </summary>
        public bool SelectStage(int index, string shipId)
        {
            if (phase != RunPhase.ShipSelection || index < 0 || index >= StageCatalog.Count) return false;
            if (!StageProgress.IsUnlocked(shipId, index)) return false;
            mode = RunMode.Campaign;
            SetStage(index);
            return true;
        }

        /// <summary>
        /// A different ship was picked: go back to the stage that ship is
        /// working on, which is not necessarily the one the last ship was on.
        /// </summary>
        public void SyncStageToShip(string shipId)
        {
            if (phase != RunPhase.ShipSelection) return;
            SetStage(StageProgress.CurrentStage(shipId));
        }

        /// <summary>Pulls the selected stage back inside what the ship has unlocked.</summary>
        public void ClampStageToShip(string shipId)
        {
            if (!StageProgress.IsUnlocked(shipId, stageIndex))
            {
                SetStage(StageProgress.CurrentStage(shipId));
            }
        }

        private void SetStage(int index)
        {
            stageIndex = Mathf.Clamp(index, 0, StageCatalog.Count - 1);
            PlayerPrefs.SetInt(SelectedStageKey, stageIndex);
            ProgressSnapshot.SaveLocal();
        }

        /// <summary>Starts a run in a given stage, which also becomes the selected one.</summary>
        public void BeginRun(ShipDefinition definition, int stage)
        {
            mode = RunMode.Campaign;
            stageIndex = Mathf.Clamp(stage, 0, StageCatalog.Count - 1);
            PlayerPrefs.SetInt(SelectedStageKey, stageIndex);
            ProgressSnapshot.SaveLocal();
            BeginRun(definition);
        }

        public bool CanActivateSpecial => phase == RunPhase.WaveInProgress && Time.timeScale > 0f &&
            ship != null && ship.isAlive && ship.Special != null && ship.Special.kind != ShipSpecialKind.None &&
            ship.SpecialCooldownLeft <= 0f && ship.SpecialActiveLeft <= 0f &&
            (StoreUpdateGate.Instance == null || !StoreUpdateGate.Instance.BlocksPlay) &&
            (AndroidAds.Instance == null || !AndroidAds.Instance.Showing);

        public bool ActivateShipSpecial()
        {
            return CanActivateSpecial && ship.ActivateSpecial();
        }

        /// <summary>A Squadron wingman's special (index in PlayerShip's borrowed specials).</summary>
        public bool CanActivateWingSpecial(int index) => phase == RunPhase.WaveInProgress && Time.timeScale > 0f &&
            ship != null && ship.CanActivateWingSpecial(index) &&
            (StoreUpdateGate.Instance == null || !StoreUpdateGate.Instance.BlocksPlay) &&
            (AndroidAds.Instance == null || !AndroidAds.Instance.Showing);

        public bool ActivateWingSpecial(int index)
        {
            return CanActivateWingSpecial(index) && ship.ActivateWingSpecial(index);
        }

        public void BeginRun(ShipDefinition definition)
        {
            if (StoreUpdateGate.Instance != null && StoreUpdateGate.Instance.BlocksPlay) return;
            if (isEndless && !endlessUnlocked) return;
            // Restarting from the pause menu ends the endless run that was going.
            if (phase == RunPhase.WaveInProgress || phase == RunPhase.UpgradeSelection) RecordEndlessScore();
            TearDown();

            // Squadron always flies the free default ship, whatever the hangar has selected.
            if (isSquadron)
            {
                var standard = config.GetShip(ShipUnlocks.FreeShipId);
                if (standard != null) definition = standard;
            }
            shipDefinition = definition;
            runTime = 0f;
            waveIndex = 0;

            var shipId = definition.id;
            cards.StartRun(definition, config, card => cardUnlocks.IsUnlocked(card, shipId));
            effects.ResetForRun();

            var prefab = PrefabLibrary.Active != null ? PrefabLibrary.Active.playerShip : null;
            if (prefab != null)
            {
                ship = Instantiate(prefab);
            }
            else
            {
                ship = new GameObject("PlayerShip").AddComponent<PlayerShip>();
            }
            ship.Setup(definition, world, effects, passiveUpgrades);
            ship.onDied += HandleShipDied;

            effects.AttachRun(ship, cards);
            if (isSquadron) wing = SquadronWing.Create(world, effects);

            isTutorialRun = FtueState.TutorialPending && mode == RunMode.Campaign && stageIndex == 0 &&
                definition.id == ShipUnlocks.FreeShipId;
            PlayerShip.IncomingDamageScale = isTutorialRun ? TutorialDamageScale : 1f;
            world.bossHealthScale = isTutorialRun ? TutorialBossHealthScale : 1f;
            if (isTutorialRun)
            {
                // Play before reading: the guided run starts on the fight; the
                // first pick comes with level 2.
                StartNextWave();
                return;
            }

            // Level 1 comes with a pick, so no ship meets wave 1 bare.
            cards.PrepareChoices();
            if (cards.Choices.Count == 0)
            {
                StartNextWave();
                return;
            }

            startingPick = true;
            Time.timeScale = 0f;
            SetPhase(RunPhase.UpgradeSelection);
        }

        private void TearDown()
        {
            waves.Stop();
            world.ClearAll();
            world.ClearPool();
            Projectile.ResetPool();
            Impact.ClearAll();
            XpOrb.ClearAll();

            level = 1;
            xp = 0;
            xpRemainder = 0f;
            pendingPicks = 0;
            startingPick = false;
            waveClearPending = false;
            nextWaveTimer = -1f;
            bossDropsGiven = 0;
            reviveUsed = false;
            isTutorialRun = false;
            tutorialPick = 0;
            PlayerShip.IncomingDamageScale = 1f;
            if (world != null) world.bossHealthScale = 1f;
            runCreditsPaid = 0;
            completedWaves = 0;
            stageNewlyCleared = false;
            score = 0;
            newRecord = false;
            isWingmanPick = false;
            wingmanOffers.Clear();
            if (wing != null)
            {
                Destroy(wing.gameObject);
                wing = null;
            }

            if (JuiceDirector.Instance != null)
            {
                // A hit stop surviving a teardown would start the next run at
                // 5% speed.
                JuiceDirector.Instance.ClearHitStop();
                JuiceDirector.Instance.ClearNumbers();
            }

            if (ship != null)
            {
                ship.onDied -= HandleShipDied;
                Destroy(ship.gameObject);
                ship = null;
            }

            Time.timeScale = 1f;
        }

        /// <summary>Abandons the current run and returns to ship selection.</summary>
        public void Restart()
        {
            // Keep the finished stage on the result screen, then select its
            // successor before the menu refreshes. Defeat keeps the same stage.
            if (!isEndless && phase == RunPhase.Victory && shipDefinition != null && !StageProgress.readOnly)
            {
                var next = Mathf.Min(stageIndex + 1, StageCatalog.Count - 1);
                if (StageProgress.IsUnlocked(shipDefinition.id, next)) SetStage(next);
            }
            // Quitting an endless run from the pause menu still counts its points.
            if (phase == RunPhase.WaveInProgress || phase == RunPhase.UpgradeSelection) RecordEndlessScore();
            TearDown();
            effects.ResetForRun();
            SetPhase(RunPhase.ShipSelection);
        }

        // ------------------------------------------------------------------
        // Waves
        // ------------------------------------------------------------------

        private void StartNextWave()
        {
            nextWaveTimer = -1f;
            waveIndex++;

            var wave = isInfinite ? StageCatalog.GetEndlessWave(config, waveIndex) : StageCatalog.GetWave(config, stageIndex, waveIndex);
            if (wave == null)
            {
                Debug.LogError("[AstroCrawler] Stage " + (stageIndex + 1) + ", wave " +
                    waveIndex + " is not defined; ending the run.");
                FinishRun(!isInfinite);
                return;
            }

            bossDropsGiven = 0;
            Time.timeScale = GameSpeed.Multiplier;
            if (phase != RunPhase.WaveInProgress)
            {
                SetPhase(RunPhase.WaveInProgress);
            }
            world.healthScale = isInfinite ? StageCatalog.EndlessHealthScale(waveIndex) : StageCatalog.HealthScale(stageIndex, waveIndex);
            world.stageLevel = isInfinite ? Mathf.Min(StageCatalog.Count - 1, 2 + (waveIndex - 1) / StageCatalog.EndlessCycleLength)
                : stageIndex;
            waves.StartWave(wave);

            if (onWaveStarted != null)
            {
                onWaveStarted(wave);
            }
        }

        private void HandleWaveCleared()
        {
            if (phase == RunPhase.UpgradeSelection && !startingPick)
            {
                waveClearPending = true;
                return;
            }
            if (phase != RunPhase.WaveInProgress)
            {
                return;
            }
            CompleteWave();
        }

        private void CompleteWave()
        {
            completedWaves = waveIndex;
            if (isInfinite)
            {
                score += EndlessScore.ForWave(waveIndex);
                PayEndlessProgress();
            }
            if (onWaveCleared != null)
            {
                onWaveCleared(waveIndex);
            }

            if (!isInfinite && waveIndex >= WavesPerRun)
            {
                Time.timeScale = 1f;
                FinishRun(true);
                return;
            }

            // The next wave follows by itself. The breather lets the last orbs
            // fly home and the "wave cleared" banner be read.
            nextWaveTimer = Mathf.Max(0f, config.progression.waveBreak);
        }

        private void PayEndlessProgress()
        {
            if (completedWaves == 0) return;
            passiveUpgrades.Award(completedWaves, false, shipDefinition.id, runCreditsPaid, StageCatalog.RewardScale(4));
            runCreditsPaid += passiveUpgrades.lastReward;
        }

        /// <summary>Saves the record and sends the run to the ranking (death or quitting mid-run).</summary>
        private void RecordEndlessScore()
        {
            // Debug runs (every stage open, free credits) stay out of the record and the ranking.
            if (!isInfinite || score <= 0 || DebugMode.Enabled) return;
            if (isSquadron)
            {
                // Squadron keeps a local best only: the ranking is the endless mode's.
                newRecord = score > SquadronBest;
                if (newRecord)
                {
                    PlayerPrefs.SetInt(SquadronBestKey, score);
                    PlayerPrefs.Save();
                }
                return;
            }
            newRecord = EndlessScore.Record(score);
            // Every run is sent, not only records: the platform keeps the best
            // one, and a record set offline still reaches the ranking later.
            var leaderboards = Leaderboards.EnsureCreated();
            if (leaderboards != null) leaderboards.Submit(Mathf.Max(score, EndlessScore.Best));
        }

        /// <summary>
        /// Evolution guarantee: a run that cleared at least GuaranteeMinWaves
        /// waves (win or loss) always leaves the player able to buy something -
        /// the ship's next level or the next base deck card, whichever is
        /// cheaper. Only the missing credits are paid. Deaths in the first
        /// waves are left out so dying on purpose does not farm levels.
        /// </summary>
        public const int GuaranteeMinWaves = 2;

        /// <summary>Guarantees paid in a row without a campaign victory (saved on the device).</summary>
        private const string GuaranteeStreakKey = "AstroCrawler.Guarantee.v1.streak";

        /// <summary>Guarantees in a row that keep the base requirement; each one after that asks one more wave.</summary>
        public const int GuaranteeFreeStreak = 2;

        /// <summary>Credits the guarantee added to the last result (already inside lastReward).</summary>
        public int guaranteeBonus { get; private set; }

        /// <summary>
        /// Waves a run must clear to be guaranteed. Losing on purpose in the
        /// first waves would farm levels, so after GuaranteeFreeStreak paid
        /// guarantees without a victory, each new one asks one wave more; a
        /// campaign victory starts over. Simulated: honest play is unchanged,
        /// dying in wave 3 on purpose drops from ~34 to ~9 levels per hour.
        /// </summary>
        public static int GuaranteeWavesNeeded
        {
            get
            {
                var streak = Mathf.Max(0, PlayerPrefs.GetInt(GuaranteeStreakKey, 0));
                return GuaranteeMinWaves + Mathf.Max(0, streak - GuaranteeFreeStreak);
            }
        }

        private void ApplyEvolutionGuarantee(int clearedWaves, bool campaignVictory)
        {
            guaranteeBonus = 0;
            if (StageProgress.readOnly || shipDefinition == null) return;
            if (campaignVictory) PlayerPrefs.SetInt(GuaranteeStreakKey, 0);
            if (clearedWaves < GuaranteeWavesNeeded) return;
            var cheapest = CheapestEvolution(shipDefinition.id);
            if (cheapest == int.MaxValue) return;
            var missing = cheapest - passiveUpgrades.credits;
            if (missing <= 0) return;
            passiveUpgrades.AddToLastReward(missing);
            guaranteeBonus = missing;
            if (!campaignVictory) PlayerPrefs.SetInt(GuaranteeStreakKey, PlayerPrefs.GetInt(GuaranteeStreakKey, 0) + 1);
        }

        /// <summary>Price of the cheapest thing the player can still buy to get stronger; MaxValue when nothing is left.</summary>
        public int CheapestEvolution(string shipId)
        {
            var cheapest = int.MaxValue;
            if (passiveUpgrades.AvailableLevels(shipId) > 0) cheapest = passiveUpgrades.Cost(shipId, 1);
            if (cardUnlocks != null && cardUnlocks.LockedBaseCount() > 0)
                cheapest = Mathf.Min(cheapest, cardUnlocks.NextCost);
            return cheapest;
        }

        private void HandleShipDied()
        {
            // Freeze the actual wave, including its spawn coroutine, until revive or teardown.
            waves.SetSuspended(true);
            if (JuiceDirector.Instance != null) JuiceDirector.Instance.ClearHitStop();
            Time.timeScale = 0f;
            FinishRun(false);
        }

        public bool ReviveFromReward()
        {
            if (!CanRevive) return false;
            reviveUsed = true;
            ship.Revive();
            waves.SetSuspended(false);
            Time.timeScale = GameSpeed.Multiplier;
            SetPhase(RunPhase.WaveInProgress);
            return true;
        }

        private void FinishRun(bool victory)
        {
            if (phase == RunPhase.Victory || phase == RunPhase.Defeat) return;
            if (victory)
            {
                XpOrb.ClearAll();
                pendingPicks = 0;
                nextWaveTimer = -1f;
            }
            victory = victory && !isInfinite;
            var cleared = victory ? WavesPerRun : completedWaves;
            passiveUpgrades.Award(cleared, victory, shipDefinition.id, runCreditsPaid,
                StageCatalog.RewardScale(isInfinite ? 4 : stageIndex));
            ApplyEvolutionGuarantee(cleared, victory);
            runCreditsPaid += passiveUpgrades.lastReward;
            RecordEndlessScore();
            if (victory)
            {
                if (isTutorialRun) FtueState.MarkTutorialDone();
                stageNewlyCleared = StageProgress.MarkCleared(shipDefinition.id, stageIndex);
                // Persist immediately in case the app closes on the result screen,
                // without changing stageIndex used by results/rewards/PlayNextLevel.
                var next = Mathf.Min(stageIndex + 1, StageCatalog.Count - 1);
                if (!StageProgress.readOnly && StageProgress.IsUnlocked(shipDefinition.id, next))
                {
                    PlayerPrefs.SetInt(SelectedStageKey, next);
                    ProgressSnapshot.SaveLocal();
                }
            }
            SetPhase(victory ? RunPhase.Victory : RunPhase.Defeat);
        }

        // ------------------------------------------------------------------
        // XP and levels
        // ------------------------------------------------------------------

        private void HandleEnemyKilled(Enemy enemy, bool byPlayerDamage)
        {
            // Scored before the XP checks: the level cap (12 in endless) stops XP, not points.
            if (isInfinite && byPlayerDamage && phase == RunPhase.WaveInProgress && ship != null && ship.isAlive &&
                enemy.definition != null)
            {
                score += EndlessScore.ForKill(enemy.definition.xp, waveIndex);
            }
            // Ramming the hull pays nothing: XP is for what the build destroys.
            if (!byPlayerDamage || isMaxLevel || ship == null || !ship.isAlive || enemy.definition == null)
            {
                return;
            }
            XpOrb.Spawn(enemy.transform.position, enemy.definition.xp, config.progression, AddXp);
        }

        /// <summary>
        /// Credits collected XP. Only counts here; the pick itself opens from
        /// Update, because this is reached from inside a kill that is still
        /// being processed when the orb budget is full.
        /// </summary>
        public void AddXp(int amount)
        {
            if (amount <= 0 || ship == null || !ship.isAlive ||
                phase == RunPhase.Victory || phase == RunPhase.Defeat || phase == RunPhase.ShipSelection)
            {
                return;
            }

            // Ima Gravitacional: bonus XP, keeping the fraction for the next orb.
            var bonus = effects != null ? effects.XpBonus : 0f;
            if (bonus > 0f || isInfinite)
            {
                var scaled = amount * (1f + bonus) * (isInfinite ? StageCatalog.EndlessXpScale : 1f) + xpRemainder;
                amount = Mathf.FloorToInt(scaled);
                xpRemainder = scaled - amount;
            }
            xp += amount;
            var leveledUp = false;
            while (!isMaxLevel && xp >= xpToNext)
            {
                xp -= xpToNext;
                level++;
                pendingPicks++;
                leveledUp = true;
                if (onLevelUp != null)
                {
                    onLevelUp(level);
                }
            }
            if (isMaxLevel)
            {
                xp = 0;
            }

            // The ear follows the bar: each orb ticks a little higher as it
            // fills, and the orb that fills it plays the level-up beat instead.
            if (leveledUp)
            {
                Sfx.Play(Sound.LevelUp);
            }
            else if (!isMaxLevel)
            {
                Sfx.PlayAtPitch(Sound.XpPickup, Mathf.Lerp(XpTickLowPitch, XpTickHighPitch, xpFraction));
            }
        }

        /// <summary>Pitch of the XP pickup tick with the bar empty and almost full.</summary>
        private const float XpTickLowPitch = 0.9f;
        private const float XpTickHighPitch = 1.5f;

        /// <summary>
        /// The boss is one enemy and would otherwise pay XP only by dying, when
        /// the run is already over. Instead it sheds a full level of XP each
        /// time its health crosses an evenly spaced mark.
        /// </summary>
        private void TickBossDrops()
        {
            var boss = world.boss;
            var steps = config.progression.bossLevelDrops;
            if (boss == null || !boss.isAlive || steps <= 0 || isMaxLevel)
            {
                return;
            }

            // The whole fight's health: the two halves after the split count together.
            while (bossDropsGiven < steps &&
                   world.BossHealthFraction <= 1f - (bossDropsGiven + 1f) / (steps + 1f))
            {
                bossDropsGiven++;
                XpOrb.Burst(boss.transform.position, xpToNext, config.progression.bossDropOrbs,
                    config.progression, AddXp);
            }
        }

        private void OpenLevelPick()
        {
            if (!PrepareNextPick())
            {
                // Every upgrade in the deck is already evolved: the level
                // still counts, there is just nothing left to choose.
                pendingPicks = 0;
                return;
            }

            if (JuiceDirector.Instance != null)
            {
                // Its saved time scale must not come back over the freeze.
                JuiceDirector.Instance.ClearHitStop();
            }
            Time.timeScale = 0f;
            SetPhase(RunPhase.UpgradeSelection);
        }

        // ------------------------------------------------------------------
        // Player actions
        // ------------------------------------------------------------------

        /// <summary>
        /// Commits the upgrade for the level on screen. The starting pick
        /// launches wave 1; every other one returns to the fight it froze,
        /// unless more levels are waiting, in which case the next pick follows.
        /// </summary>
        public bool ConfirmUpgrade(RuntimeCard chosen)
        {
            if (phase != RunPhase.UpgradeSelection || isWingmanPick || ship == null || !ship.isAlive)
            {
                return false;
            }

            if (!cards.Acquire(chosen))
            {
                return false;
            }

            if (startingPick)
            {
                startingPick = false;
                effects.ResolvePermanent(chosen);
                StartNextWave();
                return true;
            }

            effects.ResolvePermanent(chosen);
            ResumeAfterPick();
            return true;
        }

        /// <summary>
        /// One mid-fight pick was paid: the next waiting pick follows, or the
        /// fight the pick froze resumes.
        /// </summary>
        private void ResumeAfterPick()
        {
            pendingPicks = Mathf.Max(0, pendingPicks - 1);
            if (pendingPicks > 0)
            {
                if (PrepareNextPick())
                {
                    SetPhase(RunPhase.UpgradeSelection);
                    return;
                }
                pendingPicks = 0;
            }

            isWingmanPick = false;
            Time.timeScale = GameSpeed.Multiplier;
            SetPhase(RunPhase.WaveInProgress);

            if (waveClearPending)
            {
                waveClearPending = false;
                CompleteWave();
            }
        }

        /// <summary>
        /// Puts a new GameSpeed into effect. Only a running wave plays at
        /// speed; a frozen screen (upgrade pick, pause) picks it up when it
        /// lets go of time.
        /// </summary>
        public void ApplyGameSpeed()
        {
            if (phase != RunPhase.WaveInProgress || Time.timeScale == 0f)
            {
                return;
            }

            // A hit stop would restore the old speed when it ends.
            if (JuiceDirector.Instance != null)
            {
                JuiceDirector.Instance.ClearHitStop();
            }
            Time.timeScale = GameSpeed.Multiplier;
        }

        private void SetPhase(RunPhase next)
        {
            phase = next;
            if (onPhaseChanged != null)
            {
                onPhaseChanged(next);
            }
        }
    }
}
