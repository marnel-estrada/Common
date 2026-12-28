using Unity.Collections;
using Unity.Entities;

namespace CommonEcs {
    /// <summary>
    /// A system that disposes ComputeBufferSpriteManagers.
    /// </summary>
    [UpdateInGroup(typeof(ComputeBufferSpriteSystemGroup))]
    public partial class DisposeComputeBufferSpriteManagerSystem : SystemBase {
        protected override void OnUpdate() {
        }

        protected override void OnDestroy() {
            this.EntityManager.GetAllUniqueSharedComponents(
                out NativeList<ComputeBufferSpriteManager> spriteManagers, Allocator.Temp);
            
            // Note here that we start counting from 1 since the first entry is always a default one
            // In this case, the data of the manager has not been created. So we get a NullReferenceException
            // if we try to access the default entry at 0.
            for (int i = 1; i < spriteManagers.Length; i++) {
                spriteManagers[i].Dispose();
            }
        }
    }
}