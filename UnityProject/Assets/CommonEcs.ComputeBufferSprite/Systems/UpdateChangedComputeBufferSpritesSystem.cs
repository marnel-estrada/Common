using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace CommonEcs {
    /// <summary>
    /// Filters sprites that changed and updates its values in the sprite manager.
    /// </summary>
    [UpdateInGroup(typeof(ComputeBufferSpriteSystemGroup))]
    [UpdateBefore(typeof(ResetComputeBufferSpriteChangedSystem))]
    public partial class UpdateChangedComputeBufferSpritesSystem : SystemBase {
        private EntityQuery spritesQuery;

        protected override void OnCreate() {
            this.spritesQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<ComputeBufferSprite>()
                .WithAll<ComputeBufferSprite.Changed>()
                .WithAll<ComputeBufferSpriteLayer>()
                .WithPresent<Active>()
                .WithAll<LocalTransform>()
                .WithAll<LocalToWorld>()
                .WithAll<ManagerAdded>()
                .Build(this);
            RequireForUpdate(this.spritesQuery);
        }

        protected override void OnUpdate() {
            this.EntityManager.GetAllUniqueSharedComponents(
                out NativeList<ComputeBufferSpriteManager> spriteManagers, Allocator.Temp);
            if (spriteManagers.Length <= 1) {
                // No sprite managers were created yet or they were already destroyed
                return;
            }
            
            // Note here that we start counting from 1 since the first entry is always a default one
            // In this case, the data of the manager has not been created. So we get a NullReferenceException
            // if we try to access the default entry at 0.
            ComputeBufferSpriteManager spriteManager = spriteManagers[1];

            UpdateSpritesJob updateSpritesJob = new() {
                spriteType = GetComponentTypeHandle<ComputeBufferSprite>(),
                managerAddedType = GetComponentTypeHandle<ManagerAdded>(),
                layerType = GetSharedComponentTypeHandle<ComputeBufferSpriteLayer>(),
                localTransformType = GetComponentTypeHandle<LocalTransform>(),
                worldTransformType = GetComponentTypeHandle<LocalToWorld>(),
                activeType = GetComponentTypeHandle<Active>(),
                float4Values = spriteManager.Float4Values,
                sizesAndPivots = spriteManager.SizesAndPivots,
                intValues = spriteManager.IntValues
            };
            this.Dependency = updateSpritesJob.ScheduleParallel(this.spritesQuery, this.Dependency);
        }
        
        /// <summary>
        /// This is faster than scheduling jobs for different changes
        /// </summary>
        [BurstCompile]
        private struct UpdateSpritesJob : IJobChunk {
            [ReadOnly]
            public ComponentTypeHandle<ComputeBufferSprite> spriteType;

            [ReadOnly]
            public ComponentTypeHandle<ManagerAdded> managerAddedType;

            [ReadOnly]
            public SharedComponentTypeHandle<ComputeBufferSpriteLayer> layerType;

            [ReadOnly]
            public ComponentTypeHandle<LocalTransform> localTransformType;
            
            [ReadOnly]
            public ComponentTypeHandle<LocalToWorld> worldTransformType;

            [ReadOnly]
            public ComponentTypeHandle<Active> activeType;
            
            [NativeDisableParallelForRestriction]
            public NativeArray<float4> float4Values;

            [NativeDisableParallelForRestriction]
            public NativeArray<float2> sizesAndPivots;
            
            [NativeDisableParallelForRestriction]
            public NativeArray<int> intValues;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<ComputeBufferSprite> sprites = chunk.GetNativeArray(ref this.spriteType);
                NativeArray<ManagerAdded> managerAddedComponents = chunk.GetNativeArray(ref this.managerAddedType);
                NativeArray<LocalTransform> localTransforms = chunk.GetNativeArray(ref this.localTransformType);
                NativeArray<LocalToWorld> worldTransforms = chunk.GetNativeArray(ref this.worldTransformType);
                ComputeBufferSpriteLayer layer = chunk.GetSharedComponent(this.layerType);

                ChunkEntityEnumerator enumerator = new(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i)) {
                    ComputeBufferSprite sprite = sprites[i];
                    LocalToWorld worldTransform = worldTransforms[i];
                    
                    int spriteManagerIndex = managerAddedComponents[i].managerIndex;
                    int float4Index = spriteManagerIndex * 3;
                    
                    // Position
                    // We negate the layer value since sprites at a higher layer should be at the front more
                    float3 position = worldTransform.Position;
                    position.z += ComputeBufferSpriteUtils.ComputeZPos(layer.value, position.y);
                    LocalTransform localTransform = localTransforms[i];
                    this.float4Values[float4Index] = new float4(position, localTransform.Scale);
                    
                    // Rotation
                    this.float4Values[float4Index + 1] = worldTransform.Rotation.value;
                    
                    // Size and pivot
                    int sizeIndex = spriteManagerIndex << 1;
                    this.sizesAndPivots[sizeIndex] = sprite.size;
                    this.sizesAndPivots[sizeIndex + 1] = sprite.pivot;
                    
                    // Color
                    this.float4Values[float4Index + 2] = sprite.ColorAsFloat4;
                    
                    // LayerOrder
                    int intIndex = spriteManagerIndex * 3;
                    this.intValues[intIndex + 2] = sprite.layerOrder;
                    
                    // Active
                    bool isActive = chunk.IsComponentEnabled(ref this.activeType, i);
                    this.intValues[intIndex + 1] = isActive ? 1 : 0;
                }
            }
        }
    }
}