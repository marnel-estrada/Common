using Unity.Collections;
using Unity.Entities;

namespace CommonEcs {
    [UpdateAfter(typeof(SpriteLayerInstancesSystem))]
    [UpdateBefore(typeof(AddSpritesToLayerSystem))]
    [UpdateInGroup(typeof(Rendering2dSystemGroup))]
    public partial class AddSpriteManagerToLayerSystem : SystemBase {
        private EntityCommandBufferSystem commandBufferSystem;

        private EntityQuery query;
        private EntityQuery layersWithoutBufferQuery;
        private SharedComponentTypeHandle<SpriteManager> spriteManagerType;
        private BufferLookup<SpriteManagerInLayer> managersInLayerLookup;

        protected override void OnCreate() {
            this.commandBufferSystem = this.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            
            this.query = GetEntityQuery(typeof(SpriteManager), ComponentType.Exclude<Processed>(), 
                ComponentType.Exclude<Sprite>());
            
            this.layersWithoutBufferQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<SpriteLayer>()
                .WithNone<SpriteManagerInLayer>()
                .Build(this);
        }

        protected override void OnUpdate() {
            // Prepare the buffer of new layers so that code that creates layers doesn't have to add it.
            // This is a structural change so it must be done before getting the handles.
            if (!this.layersWithoutBufferQuery.IsEmpty) {
                this.EntityManager.AddComponent(this.layersWithoutBufferQuery, 
                    ComponentType.ReadWrite<SpriteManagerInLayer>());
            }
            
            this.spriteManagerType = GetSharedComponentTypeHandle<SpriteManager>();
            this.managersInLayerLookup = GetBufferLookup<SpriteManagerInLayer>();
            NativeArray<ArchetypeChunk> chunks = this.query.ToArchetypeChunkArray(WorldUpdateAllocator);

            EntityCommandBuffer commandBuffer = this.commandBufferSystem.CreateCommandBuffer();
            
            for (int i = 0; i < chunks.Length; ++i) {
                Process(chunks[i], ref commandBuffer);
            }
            
            chunks.Dispose();
        }
        
        private void Process(ArchetypeChunk chunk, ref EntityCommandBuffer commandBuffer) {
            SpriteManager manager = chunk.GetSharedComponent(this.spriteManagerType);
            if (manager.SpriteLayerEntity != Entity.Null) {
                // There's an assigned layer. We add the manager to such layer.
                if (this.managersInLayerLookup.TryGetBuffer(manager.SpriteLayerEntity, 
                        out DynamicBuffer<SpriteManagerInLayer> managersInLayer)) {
                    managersInLayer.Add(new SpriteManagerInLayer(manager.Owner));
                }
            }
            
            // We add this component so it will be skipped on the next frame
            commandBuffer.AddComponent(manager.Owner, new Processed());
        }
        
        private struct Processed : IComponentData {
        }
    }
}
