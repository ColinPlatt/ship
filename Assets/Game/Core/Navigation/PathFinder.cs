using System;
using System.Collections.Generic;
using Ship.Domain;

namespace Ship.Navigation
{
    /// <summary>A cell coordinate within a single navigation grid.</summary>
    public readonly record struct NavCell(int X, int Y)
    {
        /// <summary>Row-major index; used as the deterministic final tie-break in the open set.</summary>
        public int ToIndex() => (Y * NavigationGrid.Size) + X;
    }

    /// <summary>Outcome of a corridor search.</summary>
    public enum PathStatus
    {
        Found,
        /// <summary>Start or goal is not navigable for this profile at this tide.</summary>
        EndpointBlocked,
        /// <summary>Search exhausted the reachable set without reaching the goal.</summary>
        Unreachable,
        /// <summary>Search hit <c>maxExpansions</c> first; result is indeterminate, not "no path".</summary>
        ExpansionLimitReached,
    }

    public sealed class NavigationPath
    {
        public PathStatus Status { get; }
        public IReadOnlyList<NavCell> Cells { get; }
        /// <summary>Total cost in the integer units below; 0 when no path was found.</summary>
        public int Cost { get; }
        public int ExpandedCells { get; }

        internal NavigationPath(PathStatus status, IReadOnlyList<NavCell> cells, int cost, int expandedCells)
        {
            Status = status;
            Cells = cells;
            Cost = cost;
            ExpandedCells = expandedCells;
        }

        public bool Success => Status == PathStatus.Found;
    }

    /// <summary>
    /// Deterministic 8-connected A* over a <see cref="NavigationGrid"/>, producing the
    /// corridor called for by PLAN.md section 6. Theta*/Hybrid A* smoothing for
    /// constrained final approaches is a later step; this is the ordinary-corridor case.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Determinism is a hard requirement (PLAN.md section 6: paths are followed with
    /// deterministic fixed-tick kinematics, and section 3 makes the simulation
    /// replayable). Three things guarantee it, and all three matter:
    /// </para>
    /// <list type="number">
    /// <item>Costs and the heuristic are integers. No floating point enters the search,
    /// so there is no platform-dependent rounding.</item>
    /// <item>The open-set priority is the triple (f, h, cellIndex). Cell index is unique,
    /// so the ordering is <em>total</em> — no two entries ever compare equal, and the
    /// heap cannot break a tie by insertion accident.</item>
    /// <item>Neighbours are visited in a fixed compass order.</item>
    /// </list>
    /// <para>
    /// Costs use the standard integer octile approximation: 10 per orthogonal step,
    /// 14 per diagonal (14/10 approximates sqrt 2 to within 1%). The matching octile
    /// heuristic is admissible and consistent, so A* is optimal under these costs.
    /// </para>
    /// <para>
    /// Diagonal moves may not cut corners: both shared orthogonal neighbours must also
    /// be navigable. Without this a vessel could slip diagonally between two shoals
    /// that touch at a corner.
    /// </para>
    /// </remarks>
    public static class PathFinder
    {
        public const int OrthogonalCost = 10;
        public const int DiagonalCost = 14;

        /// <summary>Fixed compass order: N, NE, E, SE, S, SW, W, NW.</summary>
        private static readonly (int Dx, int Dy)[] Neighbours =
        {
            (0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1),
        };

        private static readonly NavCell[] EmptyCells = Array.Empty<NavCell>();

        /// <summary>
        /// Search for a corridor from <paramref name="start"/> to <paramref name="goal"/>.
        /// </summary>
        /// <param name="maxExpansions">
        /// Upper bound on expanded cells, so a pathological query cannot stall a tick.
        /// Defaults to the whole grid, which makes the search exhaustive.
        /// </param>
        public static NavigationPath FindPath(
            NavigationGrid grid,
            in NavigationProfile profile,
            ElevationCm tideLevelCm,
            NavCell start,
            NavCell goal,
            int maxExpansions = NavigationGrid.Size * NavigationGrid.Size)
        {
            if (grid is null) throw new ArgumentNullException(nameof(grid));
            if (maxExpansions <= 0) throw new ArgumentOutOfRangeException(nameof(maxExpansions));

            if (!grid.IsNavigable(profile, tideLevelCm, start.X, start.Y) ||
                !grid.IsNavigable(profile, tideLevelCm, goal.X, goal.Y))
            {
                return new NavigationPath(PathStatus.EndpointBlocked, EmptyCells, 0, 0);
            }

            if (start == goal)
            {
                return new NavigationPath(PathStatus.Found, new[] { start }, 0, 0);
            }

            const int cellCount = NavigationGrid.Size * NavigationGrid.Size;
            var gScore = new int[cellCount];
            var cameFrom = new int[cellCount];
            var closed = new bool[cellCount];
            Array.Fill(gScore, int.MaxValue);
            Array.Fill(cameFrom, -1);

            var startIndex = start.ToIndex();
            gScore[startIndex] = 0;

            // Priority is (f, h, index): total ordering, so pops are fully determined.
            var open = new OpenSet(NavigationGrid.Size);
            var startH = OctileHeuristic(start, goal);
            open.Push(start, startH, startH, startIndex);

            var expanded = 0;

            while (open.Count > 0)
            {
                var current = open.Pop();
                var currentIndex = current.ToIndex();

                if (closed[currentIndex]) continue;   // stale duplicate entry
                closed[currentIndex] = true;

                if (current == goal)
                {
                    return Reconstruct(cameFrom, goal, gScore[currentIndex], expanded);
                }

                if (++expanded >= maxExpansions)
                {
                    return new NavigationPath(PathStatus.ExpansionLimitReached, EmptyCells, 0, expanded);
                }

                foreach (var (dx, dy) in Neighbours)
                {
                    var nx = current.X + dx;
                    var ny = current.Y + dy;
                    if (!NavigationGrid.InBounds(nx, ny)) continue;

                    var neighbour = new NavCell(nx, ny);
                    var neighbourIndex = neighbour.ToIndex();
                    if (closed[neighbourIndex]) continue;

                    var isDiagonal = dx != 0 && dy != 0;
                    if (isDiagonal)
                    {
                        // No corner cutting: both shared orthogonal cells must be open.
                        //
                        // Load-bearing for any vessel narrower than one cell, where
                        // RequiredClearanceCells is zero and only the occupied cell is
                        // depth-checked. Without this, such a vessel would be routed
                        // diagonally between two shoals that touch at a corner, scraping
                        // both. For wider vessels the Chebyshev clearance footprint already
                        // covers these two cells and the check is redundant but harmless.
                        if (!grid.IsNavigable(profile, tideLevelCm, current.X + dx, current.Y) ||
                            !grid.IsNavigable(profile, tideLevelCm, current.X, current.Y + dy))
                        {
                            continue;
                        }
                    }

                    if (!grid.IsNavigable(profile, tideLevelCm, nx, ny)) continue;

                    var tentative = gScore[currentIndex] + (isDiagonal ? DiagonalCost : OrthogonalCost);
                    if (tentative >= gScore[neighbourIndex]) continue;

                    gScore[neighbourIndex] = tentative;
                    cameFrom[neighbourIndex] = currentIndex;
                    var h = OctileHeuristic(neighbour, goal);
                    open.Push(neighbour, tentative + h, h, neighbourIndex);
                }
            }

            return new NavigationPath(PathStatus.Unreachable, EmptyCells, 0, expanded);
        }

        /// <summary>
        /// Octile distance, matching the 10/14 step costs. Admissible and consistent:
        /// it never exceeds the true remaining cost.
        /// </summary>
        public static int OctileHeuristic(NavCell from, NavCell to)
        {
            var dx = Math.Abs(from.X - to.X);
            var dy = Math.Abs(from.Y - to.Y);
            var min = Math.Min(dx, dy);
            var max = Math.Max(dx, dy);
            return (DiagonalCost * min) + (OrthogonalCost * (max - min));
        }

        /// <summary>
        /// Binary min-heap over (f, h, cellIndex), used as A*'s open set.
        /// </summary>
        /// <remarks>
        /// Replaces <c>System.Collections.Generic.PriorityQueue</c>, which is .NET 6+ and
        /// absent from the netstandard2.1 profile Unity compiles against (see ADR-0003).
        ///
        /// Determinism is the reason this is hand-written rather than swapped for any
        /// convenient substitute. The comparison is lexicographic on (f, h, index), and
        /// cellIndex is unique per cell, so no two entries ever compare equal. That makes
        /// the ordering *total*: sift-up and sift-down can never resolve a tie by
        /// insertion accident, and the pop sequence is fully determined by the inputs.
        /// A heap ordered only on f would be correct for path cost but would return
        /// different corridors between runs.
        /// </remarks>
        private sealed class OpenSet
        {
            private struct Entry
            {
                public NavCell Cell;
                public int F;
                public int H;
                public int Index;
            }

            private Entry[] _items;
            private int _count;

            public OpenSet(int initialCapacity)
            {
                _items = new Entry[initialCapacity < 4 ? 4 : initialCapacity];
            }

            public int Count => _count;

            /// <summary>Strictly-ordered comparison; never returns 0 for distinct cells.</summary>
            private static bool IsLess(in Entry a, in Entry b)
            {
                if (a.F != b.F) return a.F < b.F;
                if (a.H != b.H) return a.H < b.H;
                return a.Index < b.Index;
            }

            public void Push(NavCell cell, int f, int h, int index)
            {
                if (_count == _items.Length)
                {
                    var grown = new Entry[_items.Length * 2];
                    System.Array.Copy(_items, grown, _count);
                    _items = grown;
                }

                _items[_count] = new Entry { Cell = cell, F = f, H = h, Index = index };
                var child = _count;
                _count++;

                while (child > 0)
                {
                    var parent = (child - 1) / 2;
                    if (!IsLess(_items[child], _items[parent])) break;
                    (_items[child], _items[parent]) = (_items[parent], _items[child]);
                    child = parent;
                }
            }

            public NavCell Pop()
            {
                var root = _items[0].Cell;
                _count--;
                _items[0] = _items[_count];
                _items[_count] = default;

                var parent = 0;
                while (true)
                {
                    var left = (2 * parent) + 1;
                    if (left >= _count) break;
                    var right = left + 1;

                    var smallest = left;
                    if (right < _count && IsLess(_items[right], _items[left])) smallest = right;
                    if (!IsLess(_items[smallest], _items[parent])) break;

                    (_items[smallest], _items[parent]) = (_items[parent], _items[smallest]);
                    parent = smallest;
                }
                return root;
            }
        }

        private static NavigationPath Reconstruct(int[] cameFrom, NavCell goal, int cost, int expanded)
        {
            var cells = new List<NavCell>();
            var index = goal.ToIndex();
            while (index >= 0)
            {
                cells.Add(new NavCell(index % NavigationGrid.Size, index / NavigationGrid.Size));
                index = cameFrom[index];
            }
            cells.Reverse();
            return new NavigationPath(PathStatus.Found, cells, cost, expanded);
        }
    }
}
