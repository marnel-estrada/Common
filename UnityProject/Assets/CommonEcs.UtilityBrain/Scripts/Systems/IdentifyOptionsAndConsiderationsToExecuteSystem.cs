using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace CommonEcs.UtilityBrain {
    /// <summary>
    /// Identifies which options and considerations can run by setting their shouldExecute value.
    /// The value is whatever their parent UtilityBrain value is (when its shouldExecute is true).
    /// </summary>
    [UpdateInGroup(typeof(UtilityBrainSystemGroup))]
    public partial class IdentifyOptionsAndConsiderationsToExecuteSystem : JobSystemBase {
        private EntityQuery optionsQuery;
        private EntityQuery considerationsQuery;

        protected override void OnCreate() {
            this.optionsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<UtilityOption>()
                .WithPresent<UtilityOption.ShouldExecute>()
                .Build(this);
            
            this.considerationsQuery = GetEntityQuery(typeof(Consideration));
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps) {
            IdentifyOptionsJob identifyOptionsJob = new() {
                optionType = GetComponentTypeHandle<UtilityOption>(true), 
                optionShouldExecuteType = GetComponentTypeHandle<UtilityOption.ShouldExecute>(),
                allBrainShouldExecute = GetComponentLookup<UtilityBrain.ShouldExecute>(true)
            };
            JobHandle handle = identifyOptionsJob.ScheduleParallel(this.optionsQuery, inputDeps);

            IdentifyConsiderationsJob identifyConsiderationsJob = new() {
                considerationType = GetComponentTypeHandle<Consideration>(true),
                shouldExecuteType = GetComponentTypeHandle<Consideration.ShouldExecute>(),
                allOptionShouldExecute = GetComponentLookup<UtilityOption.ShouldExecute>(true)
            };
            handle = identifyConsiderationsJob.ScheduleParallel(this.considerationsQuery, handle);
            
            return handle;
        }

        [BurstCompile]
        private struct IdentifyOptionsJob : IJobChunk {
            [ReadOnly]
            public ComponentTypeHandle<UtilityOption> optionType;
            
            public ComponentTypeHandle<UtilityOption.ShouldExecute> optionShouldExecuteType;

            [ReadOnly]
            public ComponentLookup<UtilityBrain.ShouldExecute> allBrainShouldExecute;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<UtilityOption> options = chunk.GetNativeArray(ref this.optionType);
                
                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    UtilityOption option = options[i];
                    bool brainShouldExecute = this.allBrainShouldExecute.IsComponentEnabled(option.utilityBrainEntity);
                    chunk.SetComponentEnabled(ref this.optionShouldExecuteType, i, brainShouldExecute);
                }
            }
        }

        [BurstCompile]
        private struct IdentifyConsiderationsJob : IJobChunk {
            [ReadOnly]
            public ComponentTypeHandle<Consideration> considerationType;

            public ComponentTypeHandle<Consideration.ShouldExecute> shouldExecuteType;

            [ReadOnly]
            public ComponentLookup<UtilityOption.ShouldExecute> allOptionShouldExecute;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<Consideration> considerations = chunk.GetNativeArray(ref this.considerationType);

                ChunkEntityEnumerator enumerator = new(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i)) {
                    Consideration consideration = considerations[i];
                    bool shouldExecute = this.allOptionShouldExecute.IsComponentEnabled(consideration.optionEntity);
                    chunk.SetComponentEnabled(ref this.shouldExecuteType, i, shouldExecute);
                }
            }
        }
    }
}