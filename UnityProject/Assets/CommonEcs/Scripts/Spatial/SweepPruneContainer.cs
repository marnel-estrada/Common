using CommonEcs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Common {
    /// <summary>
    /// The sweep and prune algorithm is housed here so we don't pass around individual
    /// data containers when we schedule jobs.
    /// Each item has a Node holding its box's min x. Nodes are sorted by that value. Queries binary search
    /// the first node that could overlap (query min x - widest box width), then sweep until the query max x.
    /// SortNodes() must be called after items are added, removed or moved, before querying.
    /// </summary>
    public struct SweepPruneContainer {
        // Made this public so the items can be updated in a parallel job
        public NativeParallelHashMap<Entity, SweepPruneItem> itemMap;

        // Maintains items in a list so we can index them.
        // Nodes reference items by their index here.
        // Made this public so the items can be updated in a parallel job
        public NativeList<SweepPruneItem> masterList;

        // One node per masterList entry, sorted by Node.value (box.Min.x)
        private NativeList<Node> sortedNodes;

        // The widest box along x among active items. A NativeReference so that the value computed
        // in SortJob is seen by every copy of this container.
        private NativeReference<float> maxWidth;

        // We store inactive positions here so we can reuse them
        private NativeStack<int> inactiveMasterIndices;

        public SweepPruneContainer(int initialCapacity, Allocator allocator) {
            this.itemMap = new NativeParallelHashMap<Entity, SweepPruneItem>(initialCapacity, allocator);
            this.masterList = new NativeList<SweepPruneItem>(initialCapacity, allocator);
            this.sortedNodes = new NativeList<Node>(initialCapacity, allocator);
            this.maxWidth = new NativeReference<float>(0, allocator);
            this.inactiveMasterIndices = new NativeStack<int>(initialCapacity, allocator);
        }

        public void Dispose() {
            this.itemMap.Dispose();
            this.masterList.Dispose();
            this.sortedNodes.Dispose();
            this.maxWidth.Dispose();
            this.inactiveMasterIndices.Dispose();
        }

        /// <summary>
        /// Adds an item. Call SortNodes() before querying.
        /// </summary>
        /// <param name="entity"></param>
        /// <param name="box"></param>
        public void Add(Entity entity, Aabb2 box) {
            if (this.inactiveMasterIndices.Count > 0) {
                // There are inactive master indices. We reuse one.
                // Its node is still in sortedNodes. Its value is refreshed in SortNodes().
                int masterIndex = this.inactiveMasterIndices.Pop();
                SweepPruneItem item = new(entity, box, masterIndex);
                this.itemMap[entity] = item;
                this.masterList[masterIndex] = item;
            } else {
                // There are no inactive master indices. We add to the masterList.
                int masterIndex = this.masterList.Length;
                SweepPruneItem item = new(entity, box, masterIndex);
                this.itemMap[entity] = item;
                this.masterList.Add(item);

                // We also add a node since it's a new entry
                this.sortedNodes.Add(new Node(masterIndex, box.Min.x));
            }
        }

        /// <summary>
        /// Removes the item
        /// </summary>
        /// <param name="entity"></param>
        public void Remove(Entity entity) {
            if (!this.itemMap.TryGetValue(entity, out SweepPruneItem item)) {
                // Entity was not added in sweep and prune
                return;
            }

            // Note here that we don't remove entries from the masterList or its node.
            // We are just setting them to none. The box is retained but the entity is null.
            this.masterList[item.masterListIndex] = item.AsNone;
            this.inactiveMasterIndices.Push(item.masterListIndex);

            this.itemMap.Remove(entity);
        }

        /// <summary>
        /// Refreshes node values from the current boxes in masterList, recomputes the widest box,
        /// then sorts the nodes.
        /// </summary>
        public void SortNodes() {
            float widest = 0;
            for (int i = 0; i < this.sortedNodes.Length; i++) {
                Node node = this.sortedNodes[i];
                SweepPruneItem item = this.masterList[node.masterListIndex];
                node.value = item.box.Min.x;
                this.sortedNodes[i] = node; // Modify

                if (!item.IsNone) {
                    widest = math.max(widest, item.box.Size.x);
                }
            }

            this.maxWidth.Value = widest;

            // Insertion sort is fast here since nodes are mostly sorted from the previous frame
            NativeContainerUtils.InsertionSort(ref this.sortedNodes, new SweepPruneComparer());
        }

        /// <summary>
        /// Queries for items that contains the specified linear position
        /// </summary>
        /// <param name="position"></param>
        /// <param name="resultList"></param>
        public void Contains(float2 position, ref NativeList<Entity> resultList) {
            resultList.Clear();

            for (int i = ResolveStartIndex(position.x); i < this.sortedNodes.Length; i++) {
                Node node = this.sortedNodes[i];
                if (!node.value.TolerantLesserThanOrEquals(position.x)) {
                    // Found the disjoint. The remaining boxes start further right.
                    return;
                }

                SweepPruneItem item = this.masterList[node.masterListIndex];
                if (!item.IsNone && item.box.Contains(position)) {
                    resultList.Add(item.entity);
                }
            }
        }

        /// <summary>
        /// Queries for items that overlaps the specified box
        /// </summary>
        /// <param name="box"></param>
        /// <param name="resultList"></param>
        public void Overlaps(Aabb2 box, ref NativeList<Entity> resultList) {
            resultList.Clear();

            float2 queryMin = box.Min;
            float2 queryMax = box.Max;
            for (int i = ResolveStartIndex(queryMin.x); i < this.sortedNodes.Length; i++) {
                Node node = this.sortedNodes[i];
                if (node.value > queryMax.x) {
                    // Found the disjoint. The remaining boxes start further right.
                    return;
                }

                SweepPruneItem item = this.masterList[node.masterListIndex];
                if (item.IsNone) {
                    // Skip none items
                    continue;
                }

                // Interval test on both axes. itemMin.x <= queryMax.x is already known from the node.
                // Aabb2.IsOverlapping() isn't used since it only checks if a corner of one box is
                // inside the other, which misses boxes that cross each other.
                float2 itemMin = item.box.Min;
                float2 itemMax = item.box.Max;
                if (itemMax.x >= queryMin.x && itemMin.y <= queryMax.y && itemMax.y >= queryMin.y) {
                    resultList.Add(item.entity);
                }
            }
        }

        /// <summary>
        /// Queries for items whose box overlaps the specified circle
        /// </summary>
        /// <param name="circle"></param>
        /// <param name="resultList"></param>
        public void Overlaps(in Circle circle, ref NativeList<Entity> resultList) {
            resultList.Clear();

            float2 center = circle.position;
            float radiusSquared = circle.radius * circle.radius;
            float circleMaxX = center.x + circle.radius;
            for (int i = ResolveStartIndex(center.x - circle.radius); i < this.sortedNodes.Length; i++) {
                Node node = this.sortedNodes[i];
                if (node.value > circleMaxX) {
                    // Found the disjoint. The remaining boxes start further right.
                    return;
                }

                SweepPruneItem item = this.masterList[node.masterListIndex];
                if (item.IsNone) {
                    // Skip none items
                    continue;
                }

                // Closest point in the box to the circle's center
                float2 closestPoint = math.clamp(center, item.box.Min, item.box.Max);
                if (math.distancesq(center, closestPoint) <= radiusSquared) {
                    resultList.Add(item.entity);
                }
            }
        }

        // A box that overlaps a query starting at queryMinX can't start further left than
        // queryMinX - maxWidth. Returns the index of the first node that could overlap.
        private readonly int ResolveStartIndex(float queryMinX) {
            return LowerBound(queryMinX - this.maxWidth.Value);
        }

        // Returns the index of the first node whose value is >= value, or sortedNodes.Length if none
        private readonly int LowerBound(float value) {
            int left = 0;
            int right = this.sortedNodes.Length;
            while (left < right) {
                int mid = left + (right - left) / 2;
                if (this.sortedNodes[mid].value < value) {
                    left = mid + 1;
                } else {
                    right = mid;
                }
            }

            return left;
        }

        public struct Node {
            // The min x of the item's box
            public float value;
            public readonly int masterListIndex;

            public Node(int masterListIndex, float value) {
                this.masterListIndex = masterListIndex;
                this.value = value;
            }
        }
    }
}
