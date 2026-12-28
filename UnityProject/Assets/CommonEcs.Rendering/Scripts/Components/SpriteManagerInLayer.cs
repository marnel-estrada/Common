using Unity.Entities;

namespace CommonEcs {
    /// <summary>
    /// The entities of the sprite managers that belong to a sprite layer.
    /// This is added to the entity with SpriteLayer by AddSpriteManagerToLayerSystem.
    /// </summary>
    [InternalBufferCapacity(4)]
    public readonly struct SpriteManagerInLayer : IBufferElementData {
        public readonly Entity managerEntity;

        public SpriteManagerInLayer(Entity managerEntity) {
            this.managerEntity = managerEntity;
        }
    }
}
