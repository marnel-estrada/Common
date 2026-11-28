using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.UtilityBrain {
    /// <summary>
    /// Identifies which options and considerations can run by setting their shouldExecute value.
    /// The value is whatever their parent UtilityBrain value is (when its shouldExecute is true).
    /// </summary>
    [UpdateInGroup(typeof(UtilityBrainSystemGroup))]
    public partial struct IdentifyOptionsAndConsiderationsToExecuteSystem : ISystem {
        private EntityQuery optionsQuery;
        private EntityQuery considerationsQuery;

        private ComponentTypeHandle<UtilityOption> optionType;
        private ComponentTypeHandle<UtilityOption.ShouldExecute> optionShouldExecuteType;
        private ComponentLookup<UtilityBrain.ShouldExecute> allBrainShouldExecute;

        private ComponentTypeHandle<Consideration> considerationType;
        private ComponentTypeHandle<Consideration.ShouldExecute> considerationShouldExecuteType;
        private ComponentLookup<UtilityOption.ShouldExecute> allOptionShouldExecute;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.optionsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<UtilityOption>()
                .WithPresent<UtilityOption.ShouldExecute>()
                .Build(ref state);

            this.considerationsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Consideration>()
                .WithPresent<Consideration.ShouldExecute>()
                .Build(ref state);

            this.optionType = state.GetComponentTypeHandle<UtilityOption>(true);
            this.optionShouldExecuteType = state.GetComponentTypeHandle<UtilityOption.ShouldExecute>();
            this.allBrainShouldExecute = state.GetComponentLookup<UtilityBrain.ShouldExecute>(true);

            this.considerationType = state.GetComponentTypeHandle<Consideration>(true);
            this.considerationShouldExecuteType = state.GetComponentTypeHandle<Consideration.ShouldExecute>();
            this.allOptionShouldExecute = state.GetComponentLookup<UtilityOption.ShouldExecute>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.optionType.Update(ref state);
            this.optionShouldExecuteType.Update(ref state);
            this.allBrainShouldExecute.Update(ref state);

            this.considerationType.Update(ref state);
            this.considerationShouldExecuteType.Update(ref state);
            this.allOptionShouldExecute.Update(ref state);

            IdentifyOptionsJob identifyOptionsJob = new() {
                optionType = this.optionType,
                optionShouldExecuteType = this.optionShouldExecuteType,
                allBrainShouldExecute = this.allBrainShouldExecute
            };
            state.Dependency = identifyOptionsJob.ScheduleParallel(this.optionsQuery, state.Dependency);

            IdentifyConsiderationsJob identifyConsiderationsJob = new() {
                considerationType = this.considerationType,
                shouldExecuteType = this.considerationShouldExecuteType,
                allOptionShouldExecute = this.allOptionShouldExecute
            };
            state.Dependency = identifyConsiderationsJob.ScheduleParallel(this.considerationsQuery, state.Dependency);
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
