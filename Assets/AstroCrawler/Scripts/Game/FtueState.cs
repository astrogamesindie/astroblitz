// AstroCrawler - first-time user experience (FTUE) state.
//
// A new player opens the game straight into a guided run (Campaign, level 1,
// Vanguarda-7) and only then meets the menu, one screen at a time. This class
// holds what has been taught and decides what may open by itself meanwhile
// (pop-ups, the starter offer, interstitial ads). The two progress keys travel
// with the save in the cloud, so a player who reinstalls does not see it again.
// See DOCUMENTACAO_TECNICA.md, "FTUE".

using System;

using UnityEngine;

namespace AstroCrawler
{
    public static class FtueState
    {
        public const string TutorialDoneKey = "AstroCrawler.Ftue.v1.tutorialDone";
        public const string MenuStepKey = "AstroCrawler.Ftue.v1.menuStep";
        private const string LessonsKey = "AstroCrawler.Ftue.v1.lessons";
        private const string InstallDayKey = "AstroCrawler.Ftue.v1.installDay";
        private const string ResultsDayKey = "AstroCrawler.Ftue.v1.resultsDay";
        private const string ResultsCountKey = "AstroCrawler.Ftue.v1.resultsCount";

        /// <summary>What the guided run teaches, one bit each.</summary>
        [Flags]
        public enum Lesson
        {
            None = 0,
            Intro = 1,
            Ability = 2,
            Pick = 4,
            Refresh = 8,
            Revive = 16,
            Boss = 32
        }

        /// <summary>
        /// Menu introductions after the guided run, in order. Each step points
        /// at one screen; reaching it moves to the next.
        /// </summary>
        public enum MenuStep
        {
            Upgrades = 0,
            Welcome = 1,
            BaseDeck = 2,
            Play = 3,
            AfterLevel2 = 4,
            Ships = 5,
            Daily = 6,
            Squadron = 7,
            Done = 8
        }

        /// <summary>The first result screen of the day that may show an interstitial (D1 onwards).</summary>
        public const int InterstitialFromResult = 3;

        /// <summary>
        /// Called at start-up (every boot; it only acts on a missing key). A player with any progress (a stage beaten,
        /// a welcome reward collected, a ship level bought) is a veteran: the
        /// FTUE is marked done for them and nothing is held back.
        /// </summary>
        public static void EnsureInitialized(bool veteran)
        {
            if (!PlayerPrefs.HasKey(InstallDayKey)) PlayerPrefs.SetInt(InstallDayKey, WelcomeLogin.Today);
            // Only when the key is missing: a fresh install, or progress wiped
            // (the editor's ZERAR ATRIBUTOS), which also replays the lessons.
            if (!PlayerPrefs.HasKey(TutorialDoneKey))
            {
                PlayerPrefs.SetInt(TutorialDoneKey, veteran ? 1 : 0);
                PlayerPrefs.SetInt(MenuStepKey, veteran ? (int)MenuStep.Done : (int)MenuStep.Upgrades);
                if (!veteran) PlayerPrefs.SetInt(LessonsKey, 0);
            }
            PlayerPrefs.Save();
        }

        /// <summary>The guided run has not been won (or skipped) yet.</summary>
        public static bool TutorialPending => PlayerPrefs.GetInt(TutorialDoneKey, 1) == 0;

        public static void MarkTutorialDone()
        {
            if (!TutorialPending) return;
            PlayerPrefs.SetInt(TutorialDoneKey, 1);
            ProgressSnapshot.SaveLocal();
        }

        public static bool IsLessonDone(Lesson lesson) => (PlayerPrefs.GetInt(LessonsKey, 0) & (int)lesson) != 0;

        public static void MarkLesson(Lesson lesson)
        {
            PlayerPrefs.SetInt(LessonsKey, PlayerPrefs.GetInt(LessonsKey, 0) | (int)lesson);
            PlayerPrefs.Save();
        }

        public static MenuStep CurrentMenuStep =>
            (MenuStep)Mathf.Clamp(PlayerPrefs.GetInt(MenuStepKey, (int)MenuStep.Done), 0, (int)MenuStep.Done);

        /// <summary>Moves to the step after <paramref name="from"/>, only if that is the current one.</summary>
        public static void CompleteMenuStep(MenuStep from)
        {
            if (CurrentMenuStep != from) return;
            PlayerPrefs.SetInt(MenuStepKey, (int)from + 1);
            ProgressSnapshot.SaveLocal();
        }

        /// <summary>Whole days since the game was first opened on this device.</summary>
        public static int DaysSinceInstall => Mathf.Max(0, WelcomeLogin.Today - PlayerPrefs.GetInt(InstallDayKey, WelcomeLogin.Today));

        /// <summary>The welcome calendar waits until the first upgrade screen was shown.</summary>
        public static bool WelcomeAllowed => !TutorialPending && CurrentMenuStep >= MenuStep.Welcome;

        /// <summary>Release notes and other start-up sheets wait for the guided run.</summary>
        public static bool StartupPopupsAllowed => !TutorialPending;

        /// <summary>
        /// The login request and the starter offer come after level 2 is won,
        /// when the player has something worth saving (the offer's 24 h only
        /// start then, because StarterPack starts its clock on first look).
        /// </summary>
        public static bool AfterLevel2 => !TutorialPending && CurrentMenuStep >= MenuStep.AfterLevel2 &&
            (CurrentMenuStep == MenuStep.Done || StageProgress.ClearedCount(ShipUnlocks.FreeShipId) >= 2);

        /// <summary>
        /// Counts a result screen and says whether it may end in an
        /// interstitial: never on the install day, and on later days only from
        /// the InterstitialFromResult-th result of the day.
        /// </summary>
        public static bool CountResultAndAllowInterstitial()
        {
            if (TutorialPending) return false;
            var today = WelcomeLogin.Today;
            var count = PlayerPrefs.GetInt(ResultsDayKey, int.MinValue) == today ? PlayerPrefs.GetInt(ResultsCountKey, 0) : 0;
            count++;
            PlayerPrefs.SetInt(ResultsDayKey, today);
            PlayerPrefs.SetInt(ResultsCountKey, count);
            PlayerPrefs.Save();
            return DaysSinceInstall >= 1 && count >= InterstitialFromResult;
        }
    }
}
