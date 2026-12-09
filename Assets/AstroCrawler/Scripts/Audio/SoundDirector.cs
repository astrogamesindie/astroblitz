// AstroCrawler - plays the interface and combat sounds, and the menu music.
//
// A fixed set of voices is reused round-robin instead of an AudioSource per
// sound: a busy wave fires a kill, a missile volley and a hit in the same
// frame, and allocating for each would show up on a phone. Audio ignores
// Time.timeScale, which is what the pause and the upgrade screen need - both
// freeze the game and both still click.

using System.Collections.Generic;

using UnityEngine;

namespace AstroCrawler
{
    /// <summary>Every moment in the game that makes a sound.</summary>
    public enum Sound
    {
        None,

        // Interface
        Tap,
        Back,
        Hover,
        Select,
        Navigate,
        Toggle,
        Play,
        CardsDealt,
        UpgradeChosen,
        Purchase,
        Denied,
        PauseOpen,
        PauseClose,
        ConfirmPrompt,

        // Run
        WaveStart,
        WaveCleared,
        BossIncoming,
        Victory,
        Defeat,

        // Combat
        ShipHit,
        ShieldBlock,
        Heal,
        EnemyDown,
        BossDown,
        MissileLaunch,
        AreaAbility,

        // Interface, added later. Kept at the end: SoundLibrary.asset stores
        // these as numbers, and inserting above would shift every saved cue.
        Confirm,
        Reward,
        CardRevealed,

        // Combat, added later (same rule: always at the end).
        XpPickup,
        LevelUp,
        BossShot,
        TargetMarked,

        // Interface: a coin landing on a counter. Split from Select so the
        // buttons could change timbre while the coin count kept its sound.
        CoinLanded
    }

    /// <summary>Call site shorthand: <c>Sfx.Play(Sound.Tap)</c>, safe before audio exists.</summary>
    public static class Sfx
    {
        public static void Play(Sound sound)
        {
            var director = SoundDirector.Instance;
            if (director != null)
            {
                director.Play(sound);
            }
        }

        /// <summary>
        /// Plays the sound tuned to a step of the major pentatonic scale
        /// (0 = as recorded, 3 = a fifth up, 5 = an octave up), optionally later.
        /// Any two steps sound right together, so sequences can climb freely.
        /// </summary>
        public static void PlayStep(Sound sound, int step, float delay = 0f)
        {
            var director = SoundDirector.Instance;
            if (director != null)
            {
                director.Play(sound, step, delay);
            }
        }

        /// <summary>Repeats in quick succession climb the scale; a pause sends it back to the root.</summary>
        public static void PlayStreak(Sound sound)
        {
            PlayStreak(sound, SoundDirector.StreakWindow, SoundDirector.StreakTop, 1);
        }

        /// <summary>
        /// Like <see cref="PlayStreak(Sound)"/>, tuned by the caller: repeats
        /// closer than <paramref name="window"/> seconds climb one step every
        /// <paramref name="perStep"/> plays, up to step <paramref name="top"/>.
        /// </summary>
        public static void PlayStreak(Sound sound, float window, int top, int perStep)
        {
            var director = SoundDirector.Instance;
            if (director != null)
            {
                director.PlayStreak(sound, window, top, perStep);
            }
        }

        /// <summary>Plays at a free pitch (1 = as recorded), for sounds that follow a value, not a scale.</summary>
        public static void PlayAtPitch(Sound sound, float pitch)
        {
            var director = SoundDirector.Instance;
            if (director != null)
            {
                director.PlayAtPitch(sound, pitch);
            }
        }

        /// <summary>
        /// The "receive" gesture of the menus: the reward note, then the same
        /// note a fifth up. Spending is one note (Purchase); receiving is two.
        /// </summary>
        public static void PlayReward()
        {
            PlayStep(Sound.Reward, 0);
            PlayStep(Sound.Reward, SoundDirector.RewardAnswerStep, SoundDirector.RewardAnswerDelay);
        }
    }

    public class SoundDirector : MonoBehaviour
    {
        public static SoundDirector Instance { get; private set; }

        private const int Voices = 12;
        private const float MusicFade = 1.2f;

        private const string SfxKey = "AstroCrawler.Audio.Sfx";
        private const string MusicKey = "AstroCrawler.Audio.Music";
        private const string MasterKey = "AstroCrawler.Audio.Master";

        /// <summary>Semitones of the major pentatonic scale; step 5 is the octave.</summary>
        private static readonly int[] Pentatonic = { 0, 2, 4, 7, 9 };

        /// <summary>Purchases closer than this keep climbing; slower ones start over.</summary>
        public const float StreakWindow = 1.2f;
        /// <summary>The streak stops climbing at a major sixth, before it turns shrill.</summary>
        public const int StreakTop = 4;

        /// <summary>A tail kept from being cut is protected for at most this long.</summary>
        private const float MaxKeptTail = 3.5f;

        public const int RewardAnswerStep = 3;
        public const float RewardAnswerDelay = 0.13f;

        private struct Scheduled
        {
            public Sound sound;
            public int step;
            public float at;
        }

        [SerializeField] private SoundLibrary library;

        private readonly Dictionary<Sound, SoundLibrary.Cue> cues = new Dictionary<Sound, SoundLibrary.Cue>();
        private readonly Dictionary<Sound, float> lastPlayed = new Dictionary<Sound, float>();
        /// <summary>Plays heard in the current streak of each sound (0 = the first one).</summary>
        private readonly Dictionary<Sound, int> streakCount = new Dictionary<Sound, int>();
        private readonly Dictionary<Sound, float> streakLast = new Dictionary<Sound, float>();
        private readonly List<Scheduled> scheduled = new List<Scheduled>();
        // NonSerialized: the editor serializes private fields across a script
        // reload, and an array restored as empty (or a source restored as a
        // fake null) would skip the creation below and throw on first use.
        [System.NonSerialized] private AudioSource[] voices;
        /// <summary>Per voice: until when it holds a kept tail (boss, victory) the round-robin must skip.</summary>
        [System.NonSerialized] private float[] keptUntil;
        [System.NonSerialized] private AudioSource music;
        private int nextVoice;
        private bool inRun;

        public bool sfxEnabled { get; private set; }
        public bool musicEnabled { get; private set; }

        public float masterVolume
        {
            get { return AudioListener.volume; }
        }

        private void Awake()
        {
            Instance = this;
        }

        public void Initialize(SoundLibrary source)
        {
            if (source != null)
            {
                library = source;
            }

            cues.Clear();
            lastPlayed.Clear();
            streakCount.Clear();
            streakLast.Clear();
            scheduled.Clear();
            if (library != null)
            {
                for (var i = 0; i < library.cues.Count; i++)
                {
                    var cue = library.cues[i];
                    if (cue != null && cue.clip != null)
                    {
                        cues[cue.sound] = cue;
                    }
                }
            }

            if (voices == null || voices.Length != Voices || voices[0] == null)
            {
                voices = new AudioSource[Voices];
                for (var i = 0; i < voices.Length; i++)
                {
                    voices[i] = NewSource(false);
                }
            }
            if (keptUntil == null || keptUntil.Length != Voices)
            {
                keptUntil = new float[Voices];
            }
            if (music == null)
            {
                music = NewSource(true);
            }

            sfxEnabled = PlayerPrefs.GetInt(SfxKey, 1) == 1;
            musicEnabled = PlayerPrefs.GetInt(MusicKey, 1) == 1;
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 1f));

            music.clip = library != null ? library.music : null;
            music.volume = 0f;
            if (musicEnabled && music.clip != null)
            {
                music.Play();
            }
        }

        private AudioSource NewSource(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        public void Play(Sound sound)
        {
            Play(sound, -1);
        }

        /// <summary>Plays now or after <paramref name="delay"/> unscaled seconds (works in the paused menus).</summary>
        public void Play(Sound sound, int step, float delay)
        {
            if (delay <= 0f)
            {
                Play(sound, step);
                return;
            }
            scheduled.Add(new Scheduled { sound = sound, step = step, at = Time.unscaledTime + delay });
        }

        public void PlayStreak(Sound sound)
        {
            PlayStreak(sound, StreakWindow, StreakTop, 1);
        }

        public void PlayStreak(Sound sound, float window, int top, int perStep)
        {
            perStep = Mathf.Max(1, perStep);
            var now = Time.unscaledTime;
            var count = 0;
            float last;
            int previous;
            if (streakLast.TryGetValue(sound, out last) && now - last < window &&
                streakCount.TryGetValue(sound, out previous))
            {
                count = Mathf.Min(previous + 1, top * perStep);
            }
            // Only a sound that was heard moves the streak: a play swallowed by
            // the cooldown must not make the next one skip a note.
            if (PlayCue(sound, Mathf.Min(count / perStep, top), 0f))
            {
                streakLast[sound] = now;
                streakCount[sound] = count;
            }
        }

        public void PlayAtPitch(Sound sound, float pitch)
        {
            PlayCue(sound, -1, Mathf.Max(0.1f, pitch));
        }

        /// <summary>Frequency ratio of a pentatonic step: 1 for step 0, 1.5 for 3, 2 for 5.</summary>
        public static float StepRatio(int step)
        {
            if (step <= 0)
            {
                return 1f;
            }
            var semitones = step / Pentatonic.Length * 12 + Pentatonic[step % Pentatonic.Length];
            return Mathf.Pow(2f, semitones / 12f);
        }

        private bool Play(Sound sound, int step)
        {
            return PlayCue(sound, step, 0f);
        }

        /// <summary>
        /// A negative <paramref name="step"/> means "as recorded, with the cue's
        /// jitter", unless <paramref name="freePitch"/> is above zero. Returns
        /// false when nothing played (muted, missing, cooldown).
        /// </summary>
        private bool PlayCue(Sound sound, int step, float freePitch)
        {
            if (!sfxEnabled || sound == Sound.None || voices == null)
            {
                return false;
            }

            SoundLibrary.Cue cue;
            if (!cues.TryGetValue(sound, out cue))
            {
                return false;
            }

            var now = Time.unscaledTime;
            float last;
            if (cue.cooldown > 0f && lastPlayed.TryGetValue(sound, out last) && now - last < cue.cooldown)
            {
                return false;
            }
            lastPlayed[sound] = now;

            // A tuned step is exact: jitter would put it out of the scale.
            var pitch = cue.pitch > 0f ? cue.pitch : 1f;
            if (step >= 0)
            {
                pitch *= StepRatio(step);
            }
            else if (freePitch > 0f)
            {
                pitch *= freePitch;
            }
            else if (cue.pitchJitter > 0f)
            {
                pitch *= 1f + Random.Range(-cue.pitchJitter, cue.pitchJitter);
            }
            PlayClip(cue.clip, cue.volume, pitch, cue.keepTail);
            if (cue.layer != null)
            {
                PlayClip(cue.layer, cue.layerVolume, pitch, cue.keepTail);
            }
            return true;
        }

        private void PlayClip(AudioClip clip, float volume, float pitch, bool keepTail)
        {
            // Round-robin: when all voices are busy the oldest one is cut. A
            // voice holding a kept tail (boss impact, victory) is skipped, so a
            // stream of kills cannot cut the big beat; if every voice is kept,
            // the oldest is cut anyway.
            var now = Time.unscaledTime;
            var index = nextVoice;
            for (var tries = 0; tries < voices.Length && keptUntil[index] > now; tries++)
            {
                index = (index + 1) % voices.Length;
            }
            nextVoice = (index + 1) % voices.Length;
            keptUntil[index] = keepTail && clip != null
                ? now + Mathf.Min(clip.length / Mathf.Max(0.1f, pitch), MaxKeptTail)
                : 0f;
            var voice = voices[index];
            voice.Stop();
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch;
            voice.Play();
        }

        /// <summary>Ducks the music under combat and brings it back in the menus.</summary>
        public void SetInRun(bool running)
        {
            inRun = running;
        }

        public void SetSfxEnabled(bool enabled)
        {
            sfxEnabled = enabled;
            PlayerPrefs.SetInt(SfxKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void SetMusicEnabled(bool enabled)
        {
            musicEnabled = enabled;
            PlayerPrefs.SetInt(MusicKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (music == null || music.clip == null)
            {
                return;
            }
            if (enabled && !music.isPlaying)
            {
                music.volume = 0f;
                music.Play();
            }
        }

        public void SetMasterVolume(float volume)
        {
            AudioListener.volume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MasterKey, AudioListener.volume);
        }

        /// <summary>Persists the slider once the drag ends, not on every frame of it.</summary>
        public void SaveSettings()
        {
            PlayerPrefs.Save();
        }

        private void Update()
        {
            TickScheduled();

            if (music == null || music.clip == null)
            {
                return;
            }

            var target = !musicEnabled || library == null ? 0f
                : inRun ? library.musicInRunVolume : library.musicVolume;
            music.volume = Mathf.MoveTowards(music.volume, target,
                Time.unscaledDeltaTime / MusicFade * Mathf.Max(0.05f, library != null ? library.musicVolume : 1f));

            if (!musicEnabled && music.isPlaying && music.volume <= 0.001f)
            {
                music.Stop();
            }
        }

        private void TickScheduled()
        {
            if (scheduled.Count == 0)
            {
                return;
            }
            var now = Time.unscaledTime;
            for (var i = scheduled.Count - 1; i >= 0; i--)
            {
                var entry = scheduled[i];
                if (now < entry.at)
                {
                    continue;
                }
                scheduled.RemoveAt(i);
                Play(entry.sound, entry.step);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
