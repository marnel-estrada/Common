using System;

using Unity.Entities;

namespace CommonEcs {
    /// <summary>
    /// Id twin of <see cref="SpriteManager"/> used purely as a query filter for the sprites of a manager.
    /// </summary>
    public readonly struct SpriteManagerId : ISharedComponentData, IEquatable<SpriteManagerId> {
        public readonly int id;

        public SpriteManagerId(int id) {
            this.id = id;
        }

        public bool Equals(SpriteManagerId other) {
            return this.id == other.id;
        }

        public override bool Equals(object obj) {
            return obj is SpriteManagerId other && Equals(other);
        }

        public override int GetHashCode() {
            return this.id;
        }

        public static bool operator ==(SpriteManagerId left, SpriteManagerId right) {
            return left.Equals(right);
        }

        public static bool operator !=(SpriteManagerId left, SpriteManagerId right) {
            return !left.Equals(right);
        }
    }
}
