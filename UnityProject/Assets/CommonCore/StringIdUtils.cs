using Common;
using Unity.Collections;

namespace CommonEcs {
    public static class StringIdUtils {
        public static int AsIntId(this string self) {
            Assertion.NotEmpty(self);
            return ToIntId(self);
        }
        
        /// <summary>
        /// Common way to convert a string id into an integer id.
        /// </summary>
        /// <param name="stringId"></param>
        /// <returns></returns>
        public static int ToIntId(string stringId) {
            Assertion.NotEmpty(stringId);
            return new FixedString64Bytes(stringId.Trim()).AsIntId();
        }

        public static int AsIntId(this FixedString64Bytes self) {
            return self.GetHashCode();
        }

        public static ValueTypeOption<int> AsIntIdOption(this string self) {
            return ToIntIdOption(self);
        }

        public static ValueTypeOption<int> ToIntIdOption(string s) {
            return string.IsNullOrWhiteSpace(s)
                ? ValueTypeOption<int>.None
                : AsIntIdOption(new FixedString64Bytes(s));
        }

        public static ValueTypeOption<int> AsIntIdOption(this FixedString64Bytes self) {
            return self.IsEmpty
                ? ValueTypeOption<int>.None
                : ValueTypeOption<int>.Some(self.GetHashCode());
        }

        public static int AsIntId(this FixedString32Bytes self) {
            return self.GetHashCode();
        }
    }
}