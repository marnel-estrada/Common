namespace CommonEcs {
    using Unity.Collections;
    using Unity.Entities;

    /// <summary>
    /// A system that disposes the NativeArray<Vector3> instance of each SpriteManager
    /// </summary>
    [UpdateInGroup(typeof(Rendering2dSystemGroup))]
    public partial class DisposeSpriteManagerSystem : SystemBase {
        protected override void OnUpdate() {
        }

        protected override void OnDestroy() {
            this.EntityManager.GetAllUniqueSharedComponents(out NativeList<SpriteManager> managers, Allocator.Temp);
            
            // Note here that we start at 1 because the first SpriteManager is the default value
            for (int i = 1; i < managers.Length; ++i) {
                managers[i].Dispose();
            }
        }
    }
}
