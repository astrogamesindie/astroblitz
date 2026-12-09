// AstroCrawler - builds the SoundLibrary and sets mobile import settings.
//
// The mix lives in the table below: which clip each moment uses and how loud.
// The source clips came from the SCI-FI UI SFX pack and the Shift UI kit, and
// only the ones listed here were kept (Assets/AstroCrawler/Audio); the rest of
// both packs was moved out of the project to _Archive/.
//
// Re-running this overwrites the cue list, so tune volumes here rather than in
// the inspector if you want them to survive the next run.

using UnityEditor;

using UnityEngine;

namespace AstroCrawler
{
    public static class AstroCrawlerSoundBuilder
    {
        public const string AudioFolder = "Assets/AstroCrawler/Audio";
        public const string LibraryPath = AstroCrawlerAssetBuilder.DatabaseFolder + "/SoundLibrary.asset";

        private struct Entry
        {
            public Sound sound;
            public string clip;
            public float volume;
            public string layer;
            public float layerVolume;
            public float pitchJitter;
            public float cooldown;
            public float pitch;
            public bool keepTail;
        }

        private static Entry E(Sound sound, string clip, float volume, float cooldown = 0f,
            float jitter = 0f, string layer = null, float layerVolume = 1f, float pitch = 1f,
            bool keep = false)
        {
            return new Entry
            {
                sound = sound, clip = clip, volume = volume, cooldown = cooldown,
                pitchJitter = jitter, layer = layer, layerVolume = layerVolume, pitch = pitch,
                keepTail = keep
            };
        }

        // Language of the mix: clicks are plain taps, rising intervals mean
        // forward or reward, falling ones back or loss, rings are credits and
        // shields, glitches are damage and errors, impacts are the big beats.
        //
        // Out of combat the direction is cozy (08/12/2026): no glitch there, a
        // "no" is a soft low click, spending is one note and receiving is two
        // (Sfx.PlayReward), and sequences climb the pentatonic scale
        // (Sfx.PlayStep / PlayStreak). Combat keeps its own, harder language.
        //
        // Combat (08/12/2026), "satisfying with impact": glitch only for what
        // hurts or threatens the player (hit, boss shot); a kill is a short
        // tone that climbs while the kills keep coming; XP pickups tick higher
        // as the bar fills; a level-up has its own beat; the big beats keep
        // their tails. The cannon itself stays silent on purpose: it fires
        // all run long, and a sound on every shot would be the first to tire.
        private static readonly Entry[] Table =
        {
            // Buttons (08/12/2026): synthesized in G major pentatonic, the key of
            // the menu music, by Tools/audio/synth_cozy_ui.py. Wood for the
            // everyday touches, kalimba for selecting and starting a stage.
            // The files are ~12 dB louder than the old clicks, hence the low
            // volumes (matched on mean level, a little up for the warmer tone).
            E(Sound.Tap, "UI/Cozy/Cozy_Tap.wav", 0.16f, 0.03f),
            E(Sound.Back, "UI/Cozy/Cozy_Back.wav", 0.17f, 0.03f),
            E(Sound.Hover, "UI/High_Click_1.wav", 0.16f, 0.06f),
            E(Sound.Select, "UI/Cozy/Cozy_Select.wav", 0.14f, 0.05f),
            E(Sound.Navigate, "UI/Cozy/Cozy_Navigate.wav", 0.13f, 0.05f),
            E(Sound.Toggle, "UI/Cozy/Cozy_Toggle.wav", 0.12f, 0.05f),
            E(Sound.Play, "UI/Cozy/Cozy_Play.wav", 0.35f, 0.5f),
            // The coin count keeps the old Select click (the user likes it).
            E(Sound.CoinLanded, "UI/Click_Scoop_Up.wav", 0.9f, 0.05f),
            E(Sound.CardsDealt, "UI/Click_Combo_4_High.wav", 0.4f, 0.2f),
            E(Sound.UpgradeChosen, "UI/Tone1B_MajorTriadUp.wav", 0.9f, 0.2f),
            E(Sound.Purchase, "UI/Ring_Pitched_Up.wav", 1f, 0.1f, 0f, "UI/Tone1B_OctaveUp.wav", 0.7f),
            // Was Glitch_16 (an error buzz), then Click_Pitched_Down at 0.75: two
            // low wooden notes falling.
            E(Sound.Denied, "UI/Cozy/Cozy_Denied.wav", 0.12f, 0.15f),
            E(Sound.PauseOpen, "UI/Tone1C_FifthDown.wav", 0.8f, 0.1f),
            E(Sound.PauseClose, "UI/Tone1C_FifthUp.wav", 0.8f, 0.1f),
            E(Sound.ConfirmPrompt, "UI/Tone1C_TritoneDown.wav", 0.6f, 0.1f),
            // Neutral "it worked" (connection back): not a reward.
            E(Sound.Confirm, "UI/Tone1C_FifthUp.wav", 0.6f, 0.1f),
            // Receiving: played twice by Sfx.PlayReward, so the cooldown stays under its 0.13 s gap.
            E(Sound.Reward, "UI/Tone1B_OctaveUp.wav", 0.8f, 0.05f, 0f, "UI/Ring_Pitched_Up.wav", 1f),
            // The hangar's card flip: brighter than the in-run pick (UpgradeChosen alone).
            E(Sound.CardRevealed, "UI/Tone1B_MajorTriadUp.wav", 0.9f, 0.2f, 0f, "UI/Tone1B_OctaveUp.wav", 0.55f),

            E(Sound.WaveStart, "Partida/Reverse_Ring_2.wav", 0.55f, 0.5f),
            E(Sound.WaveCleared, "Partida/Tone1A_MajorTriadUp.wav", 0.8f, 0.5f),
            E(Sound.BossIncoming, "Partida/Impact_2_Top_End.wav", 0.8f, 1f, keep: true),
            E(Sound.Victory, "Partida/Tone1A_OctaveUp.wav", 0.9f, 1f, 0f, "Partida/Impact_2_Reso.wav", 0.6f, keep: true),
            // No glitch layer: the run still pays credits, a defeat should not sound like an error.
            E(Sound.Defeat, "Partida/Tone1C_MinorTriadDown.wav", 0.9f, 1f, keep: true),

            // Was Glitch_5, the harshest clip in the game (most energy above 4 kHz,
            // the noisiest); Glitch_13 keeps "damage = glitch" with less bite.
            E(Sound.ShipHit, "Partida/Glitch_13.wav", 0.4f, 0.12f, 0.08f),
            E(Sound.ShieldBlock, "Partida/Ring_Pitched_Down.wav", 0.7f, 0.1f, 0.04f),
            E(Sound.Heal, "Partida/Tone1A_FifthUp.wav", 0.5f, 0.3f),
            // Was Glitch_13, the same family as taking damage. Now a short tone,
            // tuned by CombatWorld (Sfx.PlayStreak): it climbs while kills keep coming.
            E(Sound.EnemyDown, "Reservado/Tone1A_Double.wav", 0.22f, 0.07f),
            E(Sound.BossDown, "Partida/Impact_2_Mid.wav", 0.9f, 1f, keep: true),
            E(Sound.MissileLaunch, "Partida/Click_Combo_5.wav", 0.4f, 0.15f, 0.05f),
            E(Sound.AreaAbility, "Partida/Reverse_Ring_2_Low.wav", 0.7f, 0.1f, 0.05f),

            // A soft tick per orb; RunController raises its pitch with the XP bar.
            // High_Click_1 is otherwise the mouse hover, never heard on a phone.
            E(Sound.XpPickup, "UI/High_Click_1.wav", 0.12f, 0.045f),
            // The level-up beat, before the cards: the victory tone a fifth up with a rising ring.
            E(Sound.LevelUp, "Partida/Tone1A_OctaveUp.wav", 0.8f, 0.3f, 0f, "Partida/Reverse_Ring_2.wav", 0.35f,
                pitch: 1.4983f, keep: true),
            // The boss firing at the ship: a threat, so glitch (was the player's own missile sound).
            E(Sound.BossShot, "Partida/Glitch_14.wav", 0.4f, 0.3f, 0.04f, pitch: 0.85f),
            // Mira (TargetMark): a lock-on ping (was the menu's Select click).
            E(Sound.TargetMarked, "Partida/Ring_Pitched_Down.wav", 0.5f, 0.2f, pitch: 1.5f),
        };

        private const string MusicClip = "Musica/Background.ogg";

        [MenuItem("Tools/AstroCrawler/Gerar SoundLibrary", false, 44)]
        public static void BuildSoundLibrary()
        {
            ApplyAudioImportSettings();

            AstroCrawlerAssetBuilder.EnsureFolder(AstroCrawlerAssetBuilder.DatabaseFolder);
            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.cues.Clear();
            var missing = 0;
            for (var i = 0; i < Table.Length; i++)
            {
                var entry = Table[i];
                var clip = Load(entry.clip);
                if (clip == null)
                {
                    missing++;
                    continue;
                }
                library.cues.Add(new SoundLibrary.Cue
                {
                    sound = entry.sound,
                    clip = clip,
                    volume = entry.volume,
                    layer = entry.layer != null ? Load(entry.layer) : null,
                    layerVolume = entry.layerVolume,
                    pitchJitter = entry.pitchJitter,
                    cooldown = entry.cooldown,
                    pitch = entry.pitch,
                    keepTail = entry.keepTail
                });
            }
            library.music = Load(MusicClip);
            EditorUtility.SetDirty(library);

            var database = AssetDatabase.LoadAssetAtPath<GameDatabase>(AstroCrawlerAssetBuilder.DatabasePath);
            if (database != null)
            {
                database.sounds = library;
                EditorUtility.SetDirty(database);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[AstroCrawler] SoundLibrary: " + library.cues.Count + " sons" +
                      (missing > 0 ? ", " + missing + " clipes nao encontrados" : "") +
                      (database != null ? ", ligada ao GameDatabase." : "; GameDatabase ausente."));
        }

        private static AudioClip Load(string relative)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "/" + relative);
            if (clip == null)
            {
                Debug.LogWarning("[AstroCrawler] Clipe nao encontrado: " + AudioFolder + "/" + relative);
            }
            return clip;
        }

        /// <summary>
        /// Phone-friendly import: effects mono and ADPCM (cheap to decode, a
        /// third of the size), short ones decompressed up front so the first
        /// tap has no latency; the music streamed as Vorbis.
        /// </summary>
        [MenuItem("Tools/AstroCrawler/Aplicar importacao de audio (mobile)", false, 45)]
        public static void ApplyAudioImportSettings()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder });
            for (var i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    continue;
                }

                var isMusic = path.Contains("/Musica/");
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                var settings = importer.defaultSampleSettings;

                if (isMusic)
                {
                    importer.forceToMono = false;
                    settings.loadType = AudioClipLoadType.Streaming;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.5f;
                }
                else if (path.Contains("/UI/Cozy/"))
                {
                    // The synthesized buttons are near-pure tones: ADPCM adds an
                    // audible hiss under a sine. Uncompressed they are ~0.5 MB in
                    // all, loaded once.
                    importer.forceToMono = true;
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = AudioCompressionFormat.PCM;
                }
                else
                {
                    importer.forceToMono = true;
                    settings.loadType = clip != null && clip.length > 1.5f
                        ? AudioClipLoadType.CompressedInMemory
                        : AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = AudioCompressionFormat.ADPCM;
                }
                settings.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
                settings.preloadAudioData = !isMusic;

                importer.defaultSampleSettings = settings;
                importer.loadInBackground = isMusic;
                importer.SaveAndReimport();
            }

            // The two large decorative textures are drawn small; full size
            // would cost several MB of texture memory on a phone for a glow.
            LimitTexture(AstroCrawlerAssetBuilder.ResourcesFolder + "/UI/Lens Flare.png", 512);
            LimitTexture(AstroCrawlerAssetBuilder.ResourcesFolder + "/UI/Background Glow.png", 256);
        }

        private static void LimitTexture(string path, int size)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.maxTextureSize == size)
            {
                return;
            }
            importer.maxTextureSize = size;
            importer.SaveAndReimport();
        }
    }
}
