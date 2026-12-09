// AstroCrawler - records the Japanese gameplay shots for the Google Ads creatives
// (banners I1-I3 and videos V1, V3, V4 of the Japan UA brief).
//
// Use in Play Mode with the Game view at 1080 x 1920
// (Tools > AstroCrawler > Tela > Celular retrato 16:9), then
// Tools > AstroCrawler > Anúncios > Gravar cenas (japonês).
// Every frame is written as a JPG to <project>/Trailer/raw_ads_ja/<shot>/ at a
// fixed 30 fps (Time.captureDeltaTime). Taps and key moments go to events.csv.
// It never touches Trailer/raw (the trailer shoot). The save and the language
// are captured first and put back at the end.
//
// Shots (one Vanguard-7 run for 01-03, so "before" and "after" are the same run):
//   01_early   - wave 1, right after a plain opening pick: the ship alone.
//   02_picks   - three level-up picks, each screen held so the cards can be read.
//   03_late    - the same run built up off camera, in a crowded wave.
//   03b_special- the Vanguard's Overdrive in that crowded wave.
//   04_stasis  - Null Specter at the boss: Temporal Stasis freezes everything.
//
// Squadron mode (Tools > AstroCrawler > Anúncios > Gravar Esquadrão (japonês)),
// written to <project>/Trailer/raw_ads_ja_sq/ (raw_ads_ja is left alone):
//   S1_solo    - the standard Vanguard alone, early in the run.
//   S2_pick    - level 3: the wingman screen (ship, then slot) and two ships firing.
//   S3_full    - level 9: the full triangle, four ships in a crowded wave.
//   S4_specials- the ship's special, then each wingman's button in turn.
// Editor only: private game methods are reached through reflection.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

using UnityEditor;

using UnityEngine;
using UnityEngine.UI;

using Object = UnityEngine.Object;

namespace AstroCrawler
{
    public static class AstroBlitzAdCapture
    {
        public const int Fps = 30;
        private const int JpgQuality = 95;
        private const int BusyStage = 7;
        private const int Width = 1080;
        private const int Height = 1920;
        private const string MenuRoot = "Tools/AstroCrawler/Anúncios/";

        // Cards that read well on video, best first. Same list as the trailer.
        private static readonly string[] VisualCards =
        {
            "double_attack", "chain_lightning", "missiles", "orbital_blades", "support_drones", "diagonal_shot",
            "plasma_aura", "black_hole", "solar_nova", "orbital_strike", "wild_volley", "piercing_shot", "shrapnel",
            "railgun"
        };

        private static string root;
        private static string shotDir;
        private static string shotName;
        private static int frame;
        private static readonly StringBuilder events = new StringBuilder();
        private static bool active;
        private static bool keepAlive;
        private static bool autoPick;
        private static string snapshot;
        private static int savedLanguage;
        private static int savedSquadronBest = -1;
        private const string SquadronBestKey = "AstroCrawler.Squadron.v1.best";

        private static Type gameViewType;

        public static bool Active { get { return active; } }

        private static void PumpGameView()
        {
            if (!active || gameViewType == null) return;
            foreach (var view in Resources.FindObjectsOfTypeAll(gameViewType)) ((EditorWindow)view).Repaint();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        [MenuItem(MenuRoot + "Gravar cenas (japonês)", false, 130)]
        public static void Record()
        {
            Start("raw_ads_ja", Director);
        }

        /// <summary>Squadron mode shots, in their own folder (raw_ads_ja is left alone).</summary>
        [MenuItem(MenuRoot + "Gravar Esquadrão (japonês)", false, 132)]
        public static void RecordSquadron()
        {
            Start("raw_ads_ja_sq", SquadronDirector);
        }

        [MenuItem(MenuRoot + "Gravar Esquadrão (japonês)", true)]
        private static bool CanRecordSquadron()
        {
            return CanRecord();
        }

        private static void Start(string folder, Func<GameManager, IEnumerator> director)
        {
            var game = GameManager.Instance;
            if (!EditorApplication.isPlaying || game == null || game.run == null || game.ui == null)
            {
                Debug.LogWarning("[AstroCrawler] Anúncios: entre no Play Mode e espere o menu antes de gravar.");
                return;
            }
            if (active || AstroCrawlerTrailerCapture.Active) return;
            if (AccountService.Instance != null && AccountService.Instance.SignedIn)
            {
                // The shoot unlocks ships and maxes upgrades; a signed-in session would upload that to Cloud Save.
                Debug.LogWarning("[AstroCrawler] Anúncios: saia da conta (Ajustes) antes de gravar, para o save alterado não ir para a nuvem.");
                return;
            }
            if (Screen.width != Width || Screen.height != Height)
            {
                Debug.LogWarning("[AstroCrawler] Anúncios: o Game view precisa estar em " + Width + " x " + Height +
                    " (Tools > AstroCrawler > Tela > Celular retrato 16:9); está em " + Screen.width + " x " + Screen.height + ".");
                return;
            }
            active = true;

            // WaitForEndOfFrame only fires when the Game view renders, and Unity stops
            // repainting it while the editor is in the background. Show it and keep it drawing.
            gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameViewType != null) EditorWindow.GetWindow(gameViewType, false, null, true);
            EditorApplication.update -= PumpGameView;
            EditorApplication.update += PumpGameView;

            root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Trailer", folder);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            events.Length = 0;
            events.AppendLine("shot,frame,kind,x,y,info");
            Status("start");

            game.StartCoroutine(Grabber());
            game.StartCoroutine(Helpers(game.run));
            game.StartCoroutine(director(game));
        }

        [MenuItem(MenuRoot + "Gravar cenas (japonês)", true)]
        private static bool CanRecord()
        {
            return EditorApplication.isPlaying && !active && !AstroCrawlerTrailerCapture.Active;
        }

        /// <summary>Stops the shoot early and puts the save back.</summary>
        [MenuItem(MenuRoot + "Parar e restaurar o save", false, 131)]
        public static void Abort()
        {
            if (!active) return;
            var game = GameManager.Instance;
            if (game != null) game.StopAllCoroutines();
            Restore(game);
        }

        [MenuItem(MenuRoot + "Parar e restaurar o save", true)]
        private static bool CanAbort()
        {
            return active;
        }

        // ------------------------------------------------------------------
        // Shot list
        // ------------------------------------------------------------------

        private static IEnumerator Director(GameManager game)
        {
            var run = game.run;
            var ui = game.ui;
            var config = game.config;
            yield return Prepare(game);

            // 1. One Vanguard run. The opening pick takes the least visual card,
            //    so the early shot shows the ship close to bare.
            keepAlive = true;
            autoPick = false;
            run.BeginRun(config.GetShip("vanguard"), BusyStage);
            yield return Until(() => run.phase == RunPhase.UpgradeSelection, 6f);
            if (run.phase == RunPhase.UpgradeSelection)
            {
                var plain = Plain(run);
                if (plain != null) run.ConfirmUpgrade(plain);
            }
            yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            yield return Wait(1.5f);
            Begin("01_early");
            yield return Wait(6f);
            End();

            // 2. Three level-up picks, each screen held long enough to read.
            Begin("02_picks");
            for (var i = 0; i < 3; i++)
            {
                yield return Wait(1.2f);
                run.AddXp(run.xpToNext);
                yield return Until(() => run.phase == RunPhase.UpgradeSelection, 3f);
                Mark("pick", null, "open " + i);
                yield return Wait(2.4f);
                TapCard(ui, run);
                yield return Wait(0.3f);
                yield return Until(() => run.phase == RunPhase.WaveInProgress, 3f);
                yield return Wait(2.2f);
            }
            End();

            // 3. The same run built up off camera, then a crowded late wave.
            autoPick = true;
            for (var i = 0; i < 7; i++)
            {
                run.AddXp(run.xpToNext);
                yield return Wait(0.25f);
                yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            }
            JumpToWave(run, 9);
            yield return Wait(3f);
            Begin("03_late");
            yield return Wait(12f);
            End();

            // Fire into a full wave, not the last stragglers of the one above.
            JumpToWave(run, 9);
            yield return Wait(2.5f);
            SetAuto(run.ship, "SpecialCooldownLeft", 0f);
            Begin("03b_special");
            yield return Wait(1f);
            var ability = Object.FindFirstObjectByType<ShipAbilityButton>();
            if (ability != null) Mark("tap", ability.transform, "special");
            run.ActivateShipSpecial();
            yield return Wait(6f);
            End();

            // 4. Null Specter at the boss: Temporal Stasis (3 s freeze).
            run.Restart();
            yield return Wait(0.3f);
            yield return BuildRun(run, config.GetShip("spectre"), 8);
            yield return Wait(2f);
            var world = Object.FindFirstObjectByType<CombatWorld>();
            JumpToWave(run, RunController.WavesPerRun);
            yield return Until(() => world != null && world.boss != null && world.boss.isAlive, 6f);
            yield return Wait(2.5f);
            SetAuto(run.ship, "SpecialCooldownLeft", 0f);
            Begin("04_stasis");
            yield return Wait(2.5f);
            var button = Object.FindFirstObjectByType<ShipAbilityButton>();
            if (button != null) Mark("tap", button.transform, "stasis");
            run.ActivateShipSpecial();
            yield return Wait(5f);
            // Keep the clip short: the boss goes down after the freeze.
            var elapsed = 0f;
            while (elapsed < 8f && run.phase != RunPhase.Victory && run.phase != RunPhase.Defeat)
            {
                if (world != null && world.boss != null && world.boss.isAlive)
                    world.boss.TakeDamage(world.boss.maxHp * 0.02f);
                yield return null;
                elapsed += 1f / Fps;
            }
            Mark("result", null, run.phase.ToString());
            yield return Wait(3f);
            End();

            Restore(game);
        }

        // Wingmen picked, in this order when offered: distinct colours and specials
        // that read on video. Null Specter (purple) is left out: as a wingman its hull
        // looked wrong on video (26/11/2026), so the Squadron ads fly without it.
        private static readonly string[] WingmanPreference = { "orion", "bastion", "aurora", "vanguard" };

        /// <summary>
        /// Squadron mode: the standard Vanguard alone, the level-3 wingman pick on
        /// camera, then the full triangle (three wingmen) and every special at once.
        /// </summary>
        private static IEnumerator SquadronDirector(GameManager game)
        {
            var run = game.run;
            var ui = game.ui;
            var config = game.config;
            yield return Prepare(game);

            keepAlive = true;
            autoPick = false;
            if (!run.SelectSquadron())
            {
                Status("could not select Squadron (phase " + run.phase + ")");
                Restore(game);
                yield break;
            }
            run.BeginRun(config.GetShip(ShipUnlocks.FreeShipId));
            yield return Until(() => run.phase == RunPhase.UpgradeSelection, 6f);
            if (run.phase == RunPhase.UpgradeSelection)
            {
                var plain = Plain(run);
                if (plain != null) run.ConfirmUpgrade(plain);
            }
            yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            JumpToWave(run, 3);
            yield return Wait(2f);

            // S1. The ship alone.
            Begin("S1_solo");
            yield return Wait(5f);
            End();

            // Level 2 off camera (an upgrade), so the next level is the wingman pick.
            autoPick = true;
            run.AddXp(run.xpToNext);
            yield return Wait(0.25f);
            yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            autoPick = false;
            yield return Wait(1f);

            // S2. Level 3: the wingman pick, both steps on camera, then two ships firing.
            Begin("S2_pick");
            yield return Wait(1.2f);
            run.AddXp(run.xpToNext);
            yield return Until(() => run.phase == RunPhase.UpgradeSelection, 3f);
            Mark("pick", null, "wingman open, level " + run.claimingLevel + ", wingman=" + run.isWingmanPick);
            yield return Wait(2.8f);
            TapWingmanOffer(ui, run);
            yield return Wait(2.2f);
            // Bottom-left: the top slot sits under the wave banner.
            TapWingmanCorner(ui, 1);
            yield return Wait(0.3f);
            yield return Until(() => run.phase == RunPhase.WaveInProgress, 3f);
            yield return Wait(4f);
            End();

            // Up to level 9 off camera: upgrades and two more wingmen. A level-up can be
            // swallowed by a wave transition, so keep going until the triangle is full.
            autoPick = true;
            for (var i = 0; i < 12 && run.wing != null && run.wing.FreeSlots > 0; i++)
            {
                run.AddXp(run.xpToNext);
                yield return Wait(0.25f);
                yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            }
            Status("wing free slots " + (run.wing != null ? run.wing.FreeSlots : -1) +
                ", wing specials " + run.ship.WingSpecialCount);
            JumpToWave(run, 9);
            yield return Wait(3f);

            // S3. The full triangle in a crowded wave.
            Begin("S3_full");
            yield return Wait(10f);
            End();

            // S4. Every special: the ship's own, then each wingman's button.
            JumpToWave(run, 9);
            yield return Wait(2.5f);
            SetAuto(run.ship, "SpecialCooldownLeft", 0f);
            for (var i = 0; i < run.ship.WingSpecialCount; i++)
            {
                var slot = run.ship.GetWingSpecial(i);
                if (slot != null) { slot.cooldownLeft = 0f; slot.activeLeft = 0f; }
            }
            Begin("S4_specials");
            yield return Wait(1f);
            var buttons = Object.FindObjectsByType<ShipAbilityButton>(FindObjectsSortMode.None);
            Transform own = null;
            var wingButtons = new Transform[SquadronWing.SlotCount];
            for (var i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i].isActiveAndEnabled) continue;
                var index = (int)Get(buttons[i], "wingIndex");
                if (index < 0) own = buttons[i].transform;
                else if (index < wingButtons.Length) wingButtons[index] = buttons[i].transform;
            }
            if (own != null) Mark("tap", own, "special own");
            run.ActivateShipSpecial();
            for (var i = 0; i < run.ship.WingSpecialCount; i++)
            {
                yield return Wait(0.7f);
                var slot = run.ship.GetWingSpecial(i);
                if (wingButtons[i] != null) Mark("tap", wingButtons[i], "special wing " + i + " " + (slot != null ? slot.owner.id : "?"));
                run.ActivateWingSpecial(i);
            }
            yield return Wait(6f);
            End();

            Restore(game);
        }

        /// <summary>Snapshot, Japanese, every ship open, filmable cards and hangar levels; back on the main menu.</summary>
        private static IEnumerator Prepare(GameManager game)
        {
            var run = game.run;
            var ui = game.ui;
            var config = game.config;

            snapshot = ProgressSnapshot.Capture(config);
            File.WriteAllText(Path.Combine(root, "save_backup.json"), snapshot);
            savedLanguage = (int)GameLocalization.Current;
            // Restarting a Squadron run records its score as the local best: keep the real one.
            savedSquadronBest = PlayerPrefs.HasKey(SquadronBestKey) ? PlayerPrefs.GetInt(SquadronBestKey) : -1;

            // The cloud-save login prompt opens over the menu for a signed-out player and
            // stays on top of the run; close it the same way the "Agora não" button does.
            if (AccountService.Instance != null) AccountService.Instance.DismissLoginPrompt();
            Call(ui, "CloseLoginPrompt");

            StageProgress.readOnly = true;
            GameSpeed.forceNormal = true;
            AudioListener.pause = true;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 1f / Fps;

            // Japanese, every ship open, the cards that film well, hangar upgrades
            // at 18 (a level real players reach) for every ship.
            GameLocalization.Set(GameLocalization.Language.Japanese);
            Call(ui, "RefreshLanguage");
            GameLanguageFonts.ApplyScene();
            for (var i = 0; i < config.ships.Count; i++)
                PlayerPrefs.SetInt("AstroCrawler.Ships.v1.unlocked." + config.ships[i].id, 1);
            for (var i = 0; i < 9; i++)
                PlayerPrefs.SetInt("AstroCrawler.BaseDeck.v1.unlocked." + VisualCards[i], 1);
            var levels = new int[8];
            for (var i = 0; i < levels.Length; i++) levels[i] = 18;
            for (var i = 0; i < config.ships.Count; i++) run.passiveUpgrades.OverrideLevels(config.ships[i].id, levels);

            if (run.phase != RunPhase.ShipSelection)
            {
                run.Restart();
                yield return Wait(0.3f);
            }
            Call(ui, "SelectShip", "vanguard");
            Call(ui, "GoToMainMenu");
            yield return Wait(1f);
        }

        // ------------------------------------------------------------------
        // Recording
        // ------------------------------------------------------------------

        private static void Begin(string name)
        {
            shotName = name;
            shotDir = Path.Combine(root, name);
            Directory.CreateDirectory(shotDir);
            frame = 0;
            Status("shot " + name);
        }

        private static void End()
        {
            Status("done " + shotName + " frames=" + frame);
            shotDir = null;
        }

        private static IEnumerator Grabber()
        {
            var endOfFrame = new WaitForEndOfFrame();
            var lastFrame = -1;
            var gaps = 0;
            var wrongSize = false;
            while (active)
            {
                yield return endOfFrame;
                if (shotDir == null)
                {
                    lastFrame = -1;
                    continue;
                }
                if (lastFrame >= 0 && Time.frameCount != lastFrame + 1 && ++gaps % 10 == 1)
                    Status("gap at " + shotName + " frame " + frame + " (" + gaps + " gaps)");
                lastFrame = Time.frameCount;
                var texture = ScreenCapture.CaptureScreenshotAsTexture();
                if (!wrongSize && (texture.width != Width || texture.height != Height))
                {
                    wrongSize = true;
                    Status("WRONG capture size " + texture.width + "x" + texture.height + " at " + shotName);
                }
                var bytes = texture.EncodeToJPG(JpgQuality);
                Object.Destroy(texture);
                File.WriteAllBytes(Path.Combine(shotDir, frame.ToString("D5") + ".jpg"), bytes);
                frame++;
            }
        }

        /// <summary>Keeps the ship alive and answers picks while the camera is off them.</summary>
        private static IEnumerator Helpers(RunController run)
        {
            var waiting = 0;
            while (active)
            {
                var ship = run.ship;
                if (keepAlive && ship != null && ship.isAlive && ship.hpFraction < 0.45f) ship.Heal(ship.maxHp);

                if (autoPick && run.phase == RunPhase.UpgradeSelection && !WarpTransition.Running)
                {
                    if (++waiting > 3)
                    {
                        waiting = 0;
                        if (run.isWingmanPick)
                        {
                            PlaceWingman(run);
                        }
                        else
                        {
                            var best = Best(run);
                            if (best != null) run.ConfirmUpgrade(best);
                        }
                    }
                }
                else
                {
                    waiting = 0;
                }
                yield return null;
            }
        }

        private static void Restore(GameManager game)
        {
            shotDir = null;
            keepAlive = false;
            autoPick = false;
            try
            {
                if (game != null && game.run != null)
                {
                    if (game.run.phase != RunPhase.ShipSelection) game.run.Restart();
                    ProgressSnapshot.Apply(game.config, snapshot);
                    game.run.passiveUpgrades.ReloadLevels();
                }
                if (savedSquadronBest >= 0) PlayerPrefs.SetInt(SquadronBestKey, savedSquadronBest);
                else PlayerPrefs.DeleteKey(SquadronBestKey);
                GameLocalization.Set((GameLocalization.Language)savedLanguage);
                if (game != null && game.ui != null) Call(game.ui, "RefreshLanguage");
                GameLanguageFonts.ApplyScene();
                PlayerPrefs.Save();
            }
            finally
            {
                StageProgress.readOnly = false;
                GameSpeed.forceNormal = false;
                AudioListener.pause = false;
                Time.captureDeltaTime = 0f;
                File.WriteAllText(Path.Combine(root, "events.csv"), events.ToString());
                Status("finished");
                active = false;
                EditorApplication.update -= PumpGameView;
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static IEnumerator Wait(float seconds)
        {
            var frames = Mathf.RoundToInt(seconds * Fps);
            for (var i = 0; i < frames; i++) yield return null;
        }

        private static IEnumerator Until(Func<bool> condition, float timeout)
        {
            var frames = Mathf.RoundToInt(timeout * Fps);
            for (var i = 0; i < frames && !condition(); i++) yield return null;
        }

        private static RuntimeCard Best(RunController run)
        {
            var choices = run.cards.Choices;
            if (choices.Count == 0) return null;
            var best = 0;
            var bestRank = int.MaxValue;
            for (var i = 0; i < choices.Count; i++)
            {
                var rank = Array.IndexOf(VisualCards, choices[i].definition.id);
                if (rank < 0) rank = 100 + i;
                if (rank < bestRank)
                {
                    bestRank = rank;
                    best = i;
                }
            }
            return choices[best];
        }

        /// <summary>The offered card with the least on-screen effect (not in VisualCards).</summary>
        private static RuntimeCard Plain(RunController run)
        {
            var choices = run.cards.Choices;
            if (choices.Count == 0) return null;
            for (var i = 0; i < choices.Count; i++)
                if (Array.IndexOf(VisualCards, choices[i].definition.id) < 0) return choices[i];
            return choices[choices.Count - 1];
        }

        private static void TapCard(GameUI ui, RunController run)
        {
            var widgets = Get(ui, "evolutionWidgets") as List<CardWidget>;
            var best = Best(run);
            if (best == null) return;
            if (widgets != null)
            {
                for (var i = 0; i < widgets.Count; i++)
                {
                    if (widgets[i] == null || widgets[i].card != best) continue;
                    Mark("tap", widgets[i].transform, "card " + best.definition.id);
                    var button = widgets[i].GetComponent<Button>();
                    if (button != null)
                    {
                        button.onClick.Invoke();
                        return;
                    }
                }
            }
            Mark("tap", null, "card " + best.definition.id + " (direct)");
            run.ConfirmUpgrade(best);
        }

        /// <summary>The offered wingman that films best (WingmanPreference), else the first.</summary>
        private static ShipDefinition PreferredWingman(RunController run)
        {
            var offers = run.WingmanOffers;
            if (offers.Count == 0) return null;
            for (var p = 0; p < WingmanPreference.Length; p++)
                for (var i = 0; i < offers.Count; i++)
                    if (offers[i].id == WingmanPreference[p]) return offers[i];
            return offers[0];
        }

        /// <summary>Off camera: the preferred wingman on the first free slot, bottom slots first.</summary>
        private static void PlaceWingman(RunController run)
        {
            var chosen = PreferredWingman(run);
            if (chosen == null || run.wing == null) return;
            int[] order = { 1, 2, 0 };
            for (var i = 0; i < order.Length; i++)
                if (!run.wing.IsOccupied(order[i]) && run.ConfirmWingman(chosen, order[i])) return;
        }

        /// <summary>On camera: taps the preferred ship's card on the wingman screen.</summary>
        private static void TapWingmanOffer(GameUI ui, RunController run)
        {
            if (!run.isWingmanPick)
            {
                Status("S2: the pick on screen is not a wingman pick");
                return;
            }
            var chosen = PreferredWingman(run);
            var buttons = Get(ui, "wingmanOfferButtons") as List<Button>;
            var offers = run.WingmanOffers;
            for (var i = 0; buttons != null && i < offers.Count && i < buttons.Count; i++)
            {
                if (offers[i] != chosen) continue;
                Mark("tap", buttons[i].transform, "wingman " + chosen.id);
                buttons[i].onClick.Invoke();
                return;
            }
            Status("S2: wingman offer button not found");
        }

        /// <summary>On camera: taps a slot of the triangle on the wingman screen.</summary>
        private static void TapWingmanCorner(GameUI ui, int slot)
        {
            var buttons = Get(ui, "wingmanCornerButtons") as List<Button>;
            if (buttons == null || slot >= buttons.Count)
            {
                Status("S2: corner button not found");
                return;
            }
            Mark("tap", buttons[slot].transform, "corner " + slot);
            buttons[slot].onClick.Invoke();
        }

        /// <summary>Starts a run in the busy sector and levels the ship up off camera.</summary>
        private static IEnumerator BuildRun(RunController run, ShipDefinition ship, int wave)
        {
            if (run.phase != RunPhase.ShipSelection)
            {
                run.Restart();
                yield return Wait(0.3f);
            }
            autoPick = true;
            keepAlive = true;
            run.BeginRun(ship, BusyStage);
            yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            for (var i = 0; i < 8; i++)
            {
                run.AddXp(run.xpToNext);
                yield return Wait(0.25f);
                yield return Until(() => run.phase == RunPhase.WaveInProgress, 4f);
            }
            JumpToWave(run, wave);
        }

        private static void JumpToWave(RunController run, int wave)
        {
            SetAuto(run, "waveIndex", wave - 1);
            Call(run, "StartNextWave");
        }

        /// <summary>Logs a moment of the current shot; a UI transform also gives its screen position.</summary>
        private static void Mark(string kind, Transform target, string info)
        {
            var x = -1f;
            var y = -1f;
            var rect = target as RectTransform;
            if (rect != null)
            {
                var canvas = rect.GetComponentInParent<Canvas>();
                var camera = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? canvas.rootCanvas.worldCamera : null;
                var corners = new Vector3[4];
                rect.GetWorldCorners(corners);
                var point = RectTransformUtility.WorldToScreenPoint(camera, (corners[0] + corners[2]) * 0.5f);
                x = point.x;
                y = Screen.height - point.y;
            }
            events.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0},{4:0},{5}",
                shotName ?? "-", frame, kind, x, y, info));
        }

        private static void Status(string line)
        {
            if (root == null) return;
            File.AppendAllText(Path.Combine(root, "status.txt"),
                DateTime.Now.ToString("HH:mm:ss") + " " + line + "\n");
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static object Call(object target, string method, params object[] args)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var methods = type.GetMethods(Any | BindingFlags.DeclaredOnly);
                for (var i = 0; i < methods.Length; i++)
                {
                    var m = methods[i];
                    if (m.Name != method) continue;
                    var parameters = m.GetParameters();
                    if (parameters.Length < args.Length) continue;
                    var values = new object[parameters.Length];
                    var ok = true;
                    for (var p = 0; p < parameters.Length; p++)
                    {
                        if (p >= args.Length)
                        {
                            if (!parameters[p].HasDefaultValue) { ok = false; break; }
                            values[p] = parameters[p].DefaultValue;
                            continue;
                        }
                        var kind = parameters[p].ParameterType;
                        values[p] = kind.IsEnum && args[p] is int ? Enum.ToObject(kind, args[p]) : args[p];
                    }
                    if (!ok) continue;
                    return m.Invoke(target, values);
                }
            }
            Status("missing method " + method);
            return null;
        }

        private static object Get(object target, string field)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var info = type.GetField(field, Any | BindingFlags.DeclaredOnly);
                if (info != null) return info.GetValue(target);
            }
            Status("missing field " + field);
            return null;
        }

        /// <summary>Sets an auto-property's private backing field.</summary>
        private static void SetAuto(object target, string property, object value)
        {
            var name = "<" + property + ">k__BackingField";
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var info = type.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (info == null) continue;
                info.SetValue(target, value);
                return;
            }
            Status("missing property " + property);
        }
    }
}
