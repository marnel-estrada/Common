namespace CommonEcs {
    /// <summary>
    /// A 128-length bit mask. Composed of 2 ulong values, which is 64bit each.
    /// </summary>
    public struct BitMask128 {
        private ulong low;
        private ulong high;

        public void Clear() {
            this.low = 0;
            this.high = 0;
        }

        public void Set(int index) {
            DotsAssert.IsTrue(index >= 0 && index < 128);
            ulong bit = 1UL << (index & 63);
            if (index < 64) {
                this.low |= bit;
            } else {
                this.high |= bit;
            }
        }

        public readonly bool IsSet(int index) {
            DotsAssert.IsTrue(index >= 0 && index < 128);
            ulong half = index < 64 ? this.low : this.high;
            return ((half >> (index & 63)) & 1UL) != 0;
        }
    }
}