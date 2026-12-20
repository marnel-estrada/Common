using Unity.Mathematics;

namespace Common {
    public readonly struct Circle {
        public readonly float2 position;
        public readonly float radius;

        public Circle(float2 position, float radius) {
            this.position = position;
            this.radius = radius;
        }
    }
}