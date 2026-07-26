using System;
using System.Collections.Generic;
using Ship.Domain;

namespace Ship.Navigation
{
    /// <summary>
    /// Identity of a cached corridor. PLAN.md section 6 requires caching by vessel
    /// profile, tide band, terrain revision and restriction revision — all four are
    /// here, plus the endpoints.
    /// </summary>
    /// <remarks>
    /// Tide is keyed by <em>band index</em> rather than water level. Within a band the
    /// level is constant, so one entry serves the whole band; keying on the level
    /// would work but would silently collide between two bands that happen to share
    /// a level while differing in transit-window state.
    /// </remarks>
    public readonly record struct NavigationCacheKey(
        NavigationProfile Profile,
        int TideBandIndex,
        int TerrainRevision,
        int RestrictionRevision,
        NavCell Start,
        NavCell Goal);

    /// <summary>
    /// Bounded cache of computed corridors, keyed by everything that can change the
    /// answer. Entries are evicted when the terrain or restriction revision they were
    /// computed against is superseded, so a stale corridor can never be handed out
    /// after a dredge or a new restriction.
    /// </summary>
    /// <remarks>
    /// <para>
    /// PLAN.md section 6 also wants terrain edits to invalidate only intersecting
    /// navigation sectors. This implementation is coarser: any terrain revision bump
    /// drops every entry for that tile. That is correct but wasteful, and it is the
    /// obvious thing to sharpen once sectors exist. It is deliberately not faked here
    /// — a sector index that does not yet exist cannot be consulted.
    /// </para>
    /// <para>
    /// Eviction is least-recently-used with a deterministic tie-break on insertion
    /// sequence, so two runs that issue the same queries evict the same entries. A
    /// cache whose eviction varied would reintroduce the non-determinism the
    /// pathfinder works to avoid, because a miss and a hit must return equal paths
    /// but a miss also advances nothing else.
    /// </para>
    /// </remarks>
    public sealed class NavigationCache
    {
        private sealed class Entry
        {
            public NavigationPath Path = null!;
            public long LastUsedSequence;
        }

        private readonly Dictionary<NavigationCacheKey, Entry> _entries = new();
        private readonly int _capacity;
        private long _sequence;

        public int Capacity => _capacity;
        public int Count => _entries.Count;
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public int Evictions { get; private set; }

        public NavigationCache(int capacity = 256)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _capacity = capacity;
        }

        /// <summary>
        /// Return the cached corridor for <paramref name="key"/>, computing and storing
        /// it via <paramref name="compute"/> on a miss.
        /// </summary>
        public NavigationPath GetOrCompute(NavigationCacheKey key, Func<NavigationPath> compute)
        {
            if (compute is null) throw new ArgumentNullException(nameof(compute));

            if (_entries.TryGetValue(key, out var existing))
            {
                Hits++;
                existing.LastUsedSequence = ++_sequence;
                return existing.Path;
            }

            Misses++;
            var path = compute();

            if (_entries.Count >= _capacity) EvictLeastRecentlyUsed();
            _entries[key] = new Entry { Path = path, LastUsedSequence = ++_sequence };
            return path;
        }

        /// <summary>Look up without computing. Does not count as a hit or a miss.</summary>
        public bool TryPeek(NavigationCacheKey key, out NavigationPath path)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                path = entry.Path;
                return true;
            }
            path = null!;
            return false;
        }

        /// <summary>
        /// Drop every entry computed against a superseded terrain revision. Call after
        /// applying terrain deltas. Returns the number of entries removed.
        /// </summary>
        public int InvalidateTerrainRevisionsBelow(int currentTerrainRevision)
            => RemoveWhere(k => k.TerrainRevision < currentTerrainRevision);

        /// <summary>As above, for restriction revisions.</summary>
        public int InvalidateRestrictionRevisionsBelow(int currentRestrictionRevision)
            => RemoveWhere(k => k.RestrictionRevision < currentRestrictionRevision);

        public void Clear()
        {
            _entries.Clear();
            _sequence = 0;
        }

        public void ResetStatistics()
        {
            Hits = 0;
            Misses = 0;
            Evictions = 0;
        }

        private int RemoveWhere(Func<NavigationCacheKey, bool> predicate)
        {
            // Materialise first: cannot mutate the dictionary while enumerating it.
            List<NavigationCacheKey>? doomed = null;
            foreach (var key in _entries.Keys)
            {
                if (!predicate(key)) continue;
                (doomed ??= new List<NavigationCacheKey>()).Add(key);
            }
            if (doomed is null) return 0;
            foreach (var key in doomed) _entries.Remove(key);
            return doomed.Count;
        }

        private void EvictLeastRecentlyUsed()
        {
            var oldestSequence = long.MaxValue;
            var found = false;
            NavigationCacheKey victim = default;

            foreach (var pair in _entries)
            {
                if (pair.Value.LastUsedSequence >= oldestSequence) continue;
                oldestSequence = pair.Value.LastUsedSequence;
                victim = pair.Key;
                found = true;
            }

            if (!found) return;
            _entries.Remove(victim);
            Evictions++;
        }
    }
}
