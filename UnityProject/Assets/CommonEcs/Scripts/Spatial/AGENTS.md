# Sweep and prune

## Data (SweepPruneContainer)
- `masterList`: items (entity + Aabb2 box). Removed items stay as "none" (Entity.Null, box kept) and their
  index is pushed to `inactiveMasterIndices` for reuse by the next `Add`.
- `itemMap`: Entity -> SweepPruneItem.
- `sortedNodes` (private): one `Node` per masterList entry, `value` = box.Min.x, sorted by value. Only the
  x axis is maintained. Nodes are never removed; a reused index keeps its node.
- `maxWidth` (`NativeReference<float>`): widest active box along x. A NativeReference because the container
  is copied into jobs and SortJob must update the value every copy sees.

## SortNodes()
Refreshes every node's value from masterList, recomputes maxWidth over active items, then insertion sorts
(cheap since nodes stay mostly sorted between frames). Must run after Add/Remove/box updates and before
queries. `SweepPruneSystem.SortJob` calls it each frame after the add, remove and update jobs.

## Queries
- Sorting by min x alone can't find a box that spans the whole query range by binary search, because max x
  is not sorted. So a box overlapping a query starting at `queryMinX` starts no earlier than
  `queryMinX - maxWidth`: `LowerBound` binary searches that, then the query sweeps until a node's value is
  past the query's max x. Min and max nodes were considered; max nodes were dropped since queries never use
  them and they double the sort cost.
- `Contains(float2)`: `Aabb2.Contains` (tolerant compare).
- `Overlaps(Aabb2)`: interval test on both axes. `Aabb2.IsOverlapping` is NOT used: it only checks whether a
  corner of one box is inside the other, so it misses boxes that cross like a plus sign.
- `Overlaps(in Circle)`: closest point in the box (`math.clamp`) within the radius (squared distance).
- Results are in x order, not by distance. One very wide box raises maxWidth and makes every query sweep
  further.

## Tests
`YawgmothUnitySource/Assets/Game/Editor/Tests/SweepPruneContainerTest.cs` (Game.Tests, namespace Game,
category `CommonEcs.SweepPruneContainer`). Plain NUnit, no World. Includes a brute-force comparison over
random boxes. Call `SortNodes()` before querying in tests.

## Users
`EntitySelectionSystem`, `SelectionCirclePlacementSystem` (Contains) and `HasNearbyFemaleForMatingSystem`
(Overlaps with Circle) in the game project.
