using System.Collections.Generic;

namespace Common {
    public readonly struct SweepPruneComparer : IComparer<SweepPruneContainer.Node> {
        public int Compare(SweepPruneContainer.Node x, SweepPruneContainer.Node y) {
            if (x.value < y.value) {
                return -1;
            }

            if (x.value > y.value) {
                return 1;
            }

            // Equal
            return 0;
        }
    }
}
