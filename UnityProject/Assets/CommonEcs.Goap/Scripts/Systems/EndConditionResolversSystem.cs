using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    /// <summary>
    /// Condition resolvers system must run before this system.
    /// This will set to results to the conditionsMap of the planner.
    /// This runs in a single thread. There's no way around it.
    /// </summary>
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(IdentifyConditionsToResolveSystem))]
    public partial struct EndConditionResolversSystem : ISystem {
        private EntityQuery resolversQuery;
        private EntityQuery plannersQuery;

        private ComponentTypeHandle<ConditionResolver> resolverType;
        private ComponentTypeHandle<GoapPlanner> plannerType;
        private BufferLookup<ConditionValueMap.Entry> allBuckets;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.resolversQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<ConditionResolver>()
                .Build(ref state);

            this.plannersQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapPlanner>()
                .Build(ref state);

            this.resolverType = state.GetComponentTypeHandle<ConditionResolver>(true);
            this.plannerType = state.GetComponentTypeHandle<GoapPlanner>();
            this.allBuckets = state.GetBufferLookup<ConditionValueMap.Entry>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.resolverType.Update(ref state);
            this.plannerType.Update(ref state);
            this.allBuckets.Update(ref state);

            // This can run in parallel
            SetResultsToPlannerBucketJob setResultsJob = new() {
                resolverType = this.resolverType,
                allBuckets = this.allBuckets
            };
            state.Dependency = setResultsJob.ScheduleParallel(this.resolversQuery, state.Dependency);

            SetPlannerToResolvingActionsJob setToResolvingActionsJob = new() {
                plannerType = this.plannerType
            };
            state.Dependency = setToResolvingActionsJob.ScheduleParallel(this.plannersQuery, state.Dependency);
        }

        [BurstCompile]
        private struct SetResultsToPlannerBucketJob : IJobChunk {
            [ReadOnly]
            public ComponentTypeHandle<ConditionResolver> resolverType;

            [NativeDisableParallelForRestriction]
            public BufferLookup<ConditionValueMap.Entry> allBuckets;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<ConditionResolver> resolvers = chunk.GetNativeArray(ref this.resolverType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    ConditionResolver resolver = resolvers[i];
                    
                    // Set the value
                    DynamicBuffer<ConditionValueMap.Entry> bucket = this.allBuckets[resolver.plannerEntity];
                    bucket[resolver.resultIndex] = ConditionValueMap.Entry.Something(resolver.conditionId.hashCode, resolver.result);
                }
            }
        }
        
        [BurstCompile]
        private struct SetPlannerToResolvingActionsJob : IJobChunk {
            public ComponentTypeHandle<GoapPlanner> plannerType;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapPlanner> planners = chunk.GetNativeArray(ref this.plannerType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapPlanner planner = planners[i];
                    if (planner.state != PlanningState.RESOLVING_CONDITIONS) {
                        continue;
                    }

                    planner.state = PlanningState.RESOLVING_ACTIONS;
                    planners[i] = planner; // Modify
                }
            }
        }
    }
}