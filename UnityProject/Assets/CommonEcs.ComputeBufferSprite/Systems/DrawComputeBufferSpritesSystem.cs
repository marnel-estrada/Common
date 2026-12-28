using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace CommonEcs {
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class DrawComputeBufferSpritesSystem : SystemBase {
        private static readonly Bounds BOUNDS = new(Vector2.zero, Vector3.one * 100);

        protected override void OnCreate() {
            // Jobs that access the arrays in the sprite manager all use ManagerAdded. Registering it here makes 
            // this.Dependency include those jobs so that sorting waits for them.
            new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<ManagerAdded>()
                .Build(this);
        }

        protected override void OnUpdate() {
            this.EntityManager.GetAllUniqueSharedComponents(
                out NativeList<ComputeBufferSpriteManager> spriteManagers, Allocator.Temp);
            
            // Note here that we start counting from 1 since the first entry is always a default one
            // In this case, the data of the manager has not been created. So we get a NullReferenceException
            // if we try to access the default entry at 0.
            for (int i = 1; i < spriteManagers.Length; i++) {
                ComputeBufferSpriteManager spriteManager = spriteManagers[i];
                SortIndices(ref spriteManager);
                spriteManager.Draw(BOUNDS);
            }
        }

        // Sorts the indices based on alpha
        private void SortIndices(ref ComputeBufferSpriteManager spriteManager) {
            int occupiedCount = spriteManager.OccupiedCount;
            if (occupiedCount == 0) {
                // Nothing to sort
                return;
            }

            JobHandle handle = this.Dependency;

            // We sort in a temporary array since the sorted indices in the sprite manager are not contiguous.
            // There's no need to clear as ResetSortedIndicesJob sets all values.
            NativeArray<int> sortedIndices = CollectionHelper.CreateNativeArray<int>(occupiedCount, 
                WorldUpdateAllocator, NativeArrayOptions.UninitializedMemory);
            ResetSortedIndicesJob resetJob = new() {
                sortedIndices = sortedIndices
            };
            JobHandle resetHandle = resetJob.ScheduleParallel(occupiedCount, 64, handle);

            NativeParallelHashSet<int> transparentIndices = new(occupiedCount, WorldUpdateAllocator);
            CollectTransparentIndicesJob collectTransparentIndicesJob = new() {
                float4Values = spriteManager.Float4Values,
                resultSet = transparentIndices.AsParallelWriter()
            };
            JobHandle collectHandle = 
                collectTransparentIndicesJob.ScheduleParallel(occupiedCount, 64, handle);
            
            handle = JobHandle.CombineDependencies(resetHandle, collectHandle);

            MoveTransparentIndicesToTheEndJob moveTransparentToTheEndJob = new() {
                transparentIndices = transparentIndices,
                sortedIndices = sortedIndices,
                spriteCount = occupiedCount
            };
            handle = moveTransparentToTheEndJob.Schedule(handle);
                
            // Sort the transparent entries by position and layer order
            // Note here that we only sort starting from the transparent entries
            SpriteIndexComparer comparer = new() {
                float4Values = spriteManager.Float4Values,
                intValues = spriteManager.IntValues
            };

            SortJob sortJob = new() {
                comparer = comparer,
                transparentIndices = transparentIndices,
                sortedIndices = sortedIndices,
                spriteCount = occupiedCount
            };
            handle = sortJob.Schedule(handle);

            // Copy the sorted result to the sprite manager
            SetSortedIndicesJob setSortedIndicesJob = new() {
                sortedIndices = sortedIndices,
                intValues = spriteManager.IntValues
            };
            handle = setSortedIndicesJob.ScheduleParallel(occupiedCount, 64, handle);
            
            handle.Complete();
        }
        
        [BurstCompile]
        private struct ResetSortedIndicesJob : IJobFor {
            [NativeDisableParallelForRestriction]
            public NativeArray<int> sortedIndices;
            
            public void Execute(int index) {
                this.sortedIndices[index] = index;
            }
        }

        [BurstCompile]
        private struct CollectTransparentIndicesJob : IJobFor {
            [ReadOnly]
            public NativeArray<float4> float4Values;
            
            public NativeParallelHashSet<int>.ParallelWriter resultSet;
            
            public void Execute(int index) {
                // The color is the third value of each sprite. Its w is the alpha.
                if (this.float4Values[(index * 3) + 2].w < 0.99f) {
                    this.resultSet.Add(index);
                }
            }
        }

        [BurstCompile]
        private struct MoveTransparentIndicesToTheEndJob : IJob {
            [ReadOnly]
            public NativeParallelHashSet<int> transparentIndices;

            public NativeArray<int> sortedIndices;

            public int spriteCount;
            
            public void Execute() {
                int lastCheckedIndex = spriteCount - 1; // Start at the end
                int firstTransparentIndex = spriteCount - this.transparentIndices.Count();

                foreach (int transparentIndex in this.transparentIndices) {
                    // Look for an index to swap
                    bool swapped = false;
                    do {
                        if (transparentIndex >= firstTransparentIndex) {
                            // This means that the index is already part of the transparent set at the end
                            // No need to move it.
                            break;
                        }
                        
                        if (lastCheckedIndex < 0) {
                            // Reached the end. No more index to swap
                            break;
                        }

                        if (transparentIndex >= lastCheckedIndex) {
                            // This means that the transparent index is already at the correct position
                            --lastCheckedIndex;
                            break;
                        }
                        
                        if (this.transparentIndices.Contains(lastCheckedIndex)) {
                            // Entry is transparent. Can't use this to swap.
                            --lastCheckedIndex;
                            continue;
                        }
                        
                        // At this point, we found a non-transparent entry
                        // We swap
                        sortedIndices[transparentIndex] = lastCheckedIndex;
                        sortedIndices[lastCheckedIndex] = transparentIndex;

                        --lastCheckedIndex;
                        
                        swapped = true;
                    } while (!swapped);
                }
            }
        }
        
        [BurstCompile]
        private struct SortJob : IJob {
            [ReadOnly]
            public SpriteIndexComparer comparer;

            [ReadOnly]
            public NativeParallelHashSet<int> transparentIndices;

            public NativeArray<int> sortedIndices;

            public int spriteCount;
            
            public void Execute() {
                int startIndex = spriteCount - transparentIndices.Count();
                SortUtils.Quicksort(ref this.sortedIndices, ref this.comparer, startIndex, this.spriteCount - 1);
            }
        }

        [BurstCompile]
        private struct SetSortedIndicesJob : IJobFor {
            [ReadOnly]
            public NativeArray<int> sortedIndices;

            // Each execution only writes to its own index * 3
            [NativeDisableParallelForRestriction]
            public NativeArray<int> intValues;

            public void Execute(int index) {
                this.intValues[index * 3] = this.sortedIndices[index];
            }
        }

        private struct SpriteIndexComparer : IComparer<int> {
            [ReadOnly]
            public NativeArray<float4> float4Values;

            [ReadOnly]
            public NativeArray<int> intValues;
            
            public int Compare(int a, int b) {
                // We multiply by negative value here because higher order means to be rendered later
                // This is also the calculation used in SpriteRendererIndexUv.shader.
                // We also negate the order value since we want the more positive z to be earlier in the rendering
                // More positive z means farther from the camera.
                // The position is in the first value of each sprite
                float4 aPos = this.float4Values[a * 3];
                float aOrder = -(aPos.z + (this.intValues[(a * 3) + 2] * -0.001f));

                float4 bPos = this.float4Values[b * 3];
                float bOrder = -(bPos.z + (this.intValues[(b * 3) + 2] * -0.001f));

                return aOrder.CompareTo(bOrder);
            }
        }
    }
}