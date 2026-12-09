// AstroCrawler - permanent upgrade selection, one pick per ship level.

using System;
using System.Collections.Generic;

namespace AstroCrawler
{
    /// <summary>
    /// Builds three upgrade choices for every level gained and tracks the permanent
    /// upgrades acquired during the run.
    /// Pure logic: no MonoBehaviour, no Unity API, so it can be unit tested.
    /// </summary>
    public class CardSystem
    {
        public const int ChoiceCount = 3;
        /// <summary>
        /// Base form, evolved form, then the maximum form. Every effect reads
        /// its parameters per level (CardDefinition.Param), and each level
        /// changes the card, so none of the three is a wasted pick.
        /// </summary>
        public const int MaxUpgradeLevel = 3;

        private readonly List<CardDefinition> pool = new List<CardDefinition>();
        private readonly List<RuntimeCard> choices = new List<RuntimeCard>();
        private readonly Dictionary<string, int> acquired = new Dictionary<string, int>();

        private int nextInstanceId;

        public event Action<CardDefinition> onUpgradeAcquired;

        public int acquiredCount
        {
            get
            {
                var total = 0;
                foreach (var pair in acquired) total += pair.Value;
                return total;
            }
        }

        public IReadOnlyList<RuntimeCard> Choices
        {
            get { return choices; }
        }

        /// <summary>
        /// Builds the upgrade pool: the base deck (every Common card) plus the
        /// ship's exclusive cards, keeping only those <paramref name="isUnlocked"/>
        /// accepts (null accepts everything).
        /// </summary>
        public void StartRun(ShipDefinition ship, GameConfig config, Func<CardDefinition, bool> isUnlocked = null)
        {
            pool.Clear();
            choices.Clear();
            acquired.Clear();
            nextInstanceId = 0;
            var seen = new HashSet<string>();

            for (var i = 0; i < config.cards.Count; i++)
            {
                var definition = config.cards[i];
                if (definition.category != CardCategory.Common) continue;
                if (isUnlocked != null && !isUnlocked(definition)) continue;
                if (seen.Add(definition.id)) pool.Add(definition);
            }

            for (var i = 0; i < ship.deck.Count; i++)
            {
                var definition = config.GetCard(ship.deck[i].cardId);
                if (definition == null || definition.category == CardCategory.Common) continue;
                if (isUnlocked != null && !isUnlocked(definition)) continue;
                if (seen.Add(definition.id)) pool.Add(definition);
            }
        }

        /// <summary>
        /// Adds another ship's exclusive cards to the pool mid-run (Squadron: a
        /// wingman joined). Cards already in the pool are skipped. Returns how
        /// many were added.
        /// </summary>
        public int AddShipCards(ShipDefinition ship, GameConfig config, Func<CardDefinition, bool> isUnlocked = null)
        {
            if (ship == null || config == null) return 0;
            var added = 0;
            for (var i = 0; i < ship.deck.Count; i++)
            {
                var definition = config.GetCard(ship.deck[i].cardId);
                if (definition == null || definition.category == CardCategory.Common) continue;
                if (isUnlocked != null && !isUnlocked(definition)) continue;
                if (pool.Exists(card => card.id == definition.id)) continue;
                pool.Add(definition);
                added++;
            }
            return added;
        }

        /// <summary>Cards that can come up in this run.</summary>
        public int PoolCount
        {
            get { return pool.Count; }
        }

        public bool IsEvolved(string cardId)
        {
            return UpgradeLevel(cardId) > 1;
        }

        public int UpgradeLevel(string cardId)
        {
            int level;
            return acquired.TryGetValue(cardId, out level) ? level : 0;
        }

        /// <summary>Card refreshes used on the choices on screen; PrepareChoices resets it.</summary>
        public int RefreshesThisPick { get; private set; }

        public void PrepareChoices()
        {
            choices.Clear();
            RefreshesThisPick = 0;
            var shuffled = new List<CardDefinition>();
            for (var i = 0; i < pool.Count; i++)
            {
                if (UpgradeLevel(pool[i].id) < MaxUpgradeLevel)
                {
                    shuffled.Add(pool[i]);
                }
            }
            shuffled.Shuffle();
            for (var i = 0; i < shuffled.Count && i < ChoiceCount; i++)
            {
                choices.Add(new RuntimeCard(nextInstanceId++, shuffled[i], this));
            }
        }

        /// <summary>
        /// Deals the choices from <paramref name="ids"/>, in that order, skipping
        /// any not in the pool or already maxed; the random draw fills what is
        /// left. The guided first run uses it for its scripted picks.
        /// </summary>
        public void PrepareChoicesFrom(IList<string> ids)
        {
            PrepareChoices();
            if (ids == null || ids.Count == 0) return;
            var picked = new List<CardDefinition>();
            for (var i = 0; i < ids.Count && picked.Count < ChoiceCount; i++)
            {
                var definition = pool.Find(card => card.id == ids[i]);
                if (definition != null && UpgradeLevel(definition.id) < MaxUpgradeLevel && !picked.Contains(definition))
                    picked.Add(definition);
            }
            if (picked.Count == 0) return;
            // Keep random cards for the slots the list could not fill, without repeats.
            for (var i = 0; i < choices.Count && picked.Count < ChoiceCount; i++)
                if (!picked.Contains(choices[i].definition)) picked.Add(choices[i].definition);
            choices.Clear();
            for (var i = 0; i < picked.Count; i++) choices.Add(new RuntimeCard(nextInstanceId++, picked[i], this));
        }

        /// <summary>
        /// Cards that could replace one of the choices: not maxed, and not one
        /// already on screen (the one leaving included, so it never comes back
        /// as itself).
        /// </summary>
        private List<CardDefinition> RefreshCandidates()
        {
            var candidates = new List<CardDefinition>();
            for (var i = 0; i < pool.Count; i++)
            {
                var definition = pool[i];
                if (UpgradeLevel(definition.id) >= MaxUpgradeLevel) continue;
                var onScreen = false;
                for (var c = 0; c < choices.Count; c++)
                {
                    if (choices[c].definition.id == definition.id) { onScreen = true; break; }
                }
                if (!onScreen) candidates.Add(definition);
            }
            return candidates;
        }

        /// <summary>Whether the choice at <paramref name="index"/> can be swapped for another card.</summary>
        public bool CanRefresh(int index)
        {
            return index >= 0 && index < choices.Count && RefreshCandidates().Count > 0;
        }

        /// <summary>
        /// Swaps one choice for a random card that is not on screen, in the same
        /// slot. The other choices stay. Counts towards RefreshesThisPick.
        /// </summary>
        public bool RefreshChoice(int index, IList<string> preferred = null)
        {
            if (index < 0 || index >= choices.Count) return false;
            var candidates = RefreshCandidates();
            if (candidates.Count == 0) return false;
            candidates.Shuffle();
            var next = candidates[0];
            // The guided first run promises a strong card: the first preferred
            // one that can come up wins over the random draw.
            if (preferred != null)
            {
                for (var i = 0; i < preferred.Count; i++)
                {
                    var match = candidates.Find(card => card.id == preferred[i]);
                    if (match != null) { next = match; break; }
                }
            }
            choices[index] = new RuntimeCard(nextInstanceId++, next, this);
            RefreshesThisPick++;
            return true;
        }

        public bool Acquire(RuntimeCard chosen)
        {
            if (chosen == null || !choices.Contains(chosen))
            {
                return false;
            }

            var id = chosen.definition.id;
            if (UpgradeLevel(id) >= MaxUpgradeLevel)
            {
                return false;
            }

            acquired[id] = UpgradeLevel(id) + 1;
            choices.Clear();
            if (onUpgradeAcquired != null) onUpgradeAcquired(chosen.definition);
            return true;
        }
    }
}
