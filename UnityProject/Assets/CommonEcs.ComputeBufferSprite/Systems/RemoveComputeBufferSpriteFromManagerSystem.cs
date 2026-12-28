using Unity.Collections;
using Unity.Entities;

namespace CommonEcs {
    /// <summary>
    /// We update this in PresentationSystemGroup since it doesn't use jobs. It will get in the way with
    /// job read/write rules if we update this in simulation group.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RemoveComputeBufferSpriteFromManagerSystem : SystemBase {
        private EntityCommandBufferSystem commandBufferSystem;
        
        private EntityQuery destroyedSpritesQuery;

        protected override void OnCreate() {
            this.commandBufferSystem = this.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            
            this.destroyedSpritesQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithNone<ComputeBufferSprite>()
                .WithAll<ManagerAdded>()
                .Build(this);
            RequireForUpdate(this.destroyedSpritesQuery);
        }
        
        private EntityTypeHandle entityType;
        private ComponentTypeHandle<ManagerAdded> addedType;

        protected override void OnUpdate() {
            this.EntityManager.GetAllUniqueSharedComponents(
                out NativeList<ComputeBufferSpriteManager> spriteManagers, Allocator.Temp);
            
            // Note here that we start counting from 1 since the first entry is always a default one
            // In this case, the data of the manager has not been created. So we get a NullReferenceException
            // if we try to access the default entry at 0.
            // Note that the manager may have already been destroyed before the sprites. We still continue in
            // this case so that ManagerAdded is removed and the destroyed entities are released.
            bool hasManager = spriteManagers.Length > 1;
            ComputeBufferSpriteManager spriteManager = hasManager ? spriteManagers[1] : default;
            
            this.entityType = GetEntityTypeHandle();
            this.addedType = GetComponentTypeHandle<ManagerAdded>();
            
            // We can't use Burst compiled jobs here since the data of the sprite
            // manager is a managed object
            NativeArray<ArchetypeChunk> chunks = this.destroyedSpritesQuery.ToArchetypeChunkArray(WorldUpdateAllocator);
            EntityCommandBuffer commandBuffer = this.commandBufferSystem.CreateCommandBuffer();

            for (int i = 0; i < chunks.Length; i++) {
                ProcessChunk(chunks[i], hasManager, ref spriteManager, ref commandBuffer);
            }

            chunks.Dispose();
        }

        private void ProcessChunk(ArchetypeChunk chunk, bool hasManager, ref ComputeBufferSpriteManager spriteManager,
            ref EntityCommandBuffer commandBuffer) {
            NativeArray<Entity> entities = chunk.GetNativeArray(this.entityType);
            NativeArray<ManagerAdded> addedComponents = chunk.GetNativeArray(ref this.addedType);

            for (int i = 0; i < chunk.Count; i++) {
                if (hasManager) {
                    spriteManager.Remove(addedComponents[i].managerIndex);
                }
                
                // We remove Manager added so the entity would be released
                commandBuffer.RemoveComponent<ManagerAdded>(entities[i]);
            }
        }
    }
}