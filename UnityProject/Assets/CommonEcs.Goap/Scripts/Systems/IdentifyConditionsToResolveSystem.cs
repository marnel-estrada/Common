using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(PopulateRequiredConditionsSystem))]
    public partial struct IdentifyConditionsToResolveSystem : ISystem {
        private EntityQuery query;

        private ComponentTypeHandle<ConditionResolver> resolverType;
        private ComponentTypeHandle<ConditionResolver.Resolved> resolvedType;
        private ComponentLookup<GoapPlanner> allPlanners;
        private BufferLookup<RequiredCondition> allRequiredConditions;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<ConditionResolver>()
                .WithPresent<ConditionResolver.Resolved>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(ref state);

            this.resolverType = state.GetComponentTypeHandle<ConditionResolver>();
            this.resolvedType = state.GetComponentTypeHandle<ConditionResolver.Resolved>();
            this.allPlanners = state.GetComponentLookup<GoapPlanner>(true);
            this.allRequiredConditions = state.GetBufferLookup<RequiredCondition>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.resolverType.Update(ref state);
            this.resolvedType.Update(ref state);
            this.allPlanners.Update(ref state);
            this.allRequiredConditions.Update(ref state);

            IdentifyJob job = new() {
                resolverHandle = this.resolverType,
                resolvedEnableableType = this.resolvedType,
                allPlanners = this.allPlanners,
                allRequiredConditions = this.allRequiredConditions
            };
            state.Dependency = job.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct IdentifyJob : IJobChunk {
            public ComponentTypeHandle<ConditionResolver> resolverHandle;
            public ComponentTypeHandle<ConditionResolver.Resolved> resolvedEnableableType;

            [ReadOnly]
            public ComponentLookup<GoapPlanner> allPlanners;

            [ReadOnly]
            public BufferLookup<RequiredCondition> allRequiredConditions;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<ConditionResolver> resolvers = chunk.GetNativeArray(ref this.resolverHandle);
                for (int i = 0; i < resolvers.Length; ++i) {
                    ConditionResolver resolver = resolvers[i];
                    GoapPlanner planner = this.allPlanners[resolver.plannerEntity];

                    // Set whether the condition is resolved or not
                    // Only planners that are resolving conditions need the required conditions buffer
                    bool isResolved = planner.state != PlanningState.RESOLVING_CONDITIONS
                        || !ContainsConditionId(this.allRequiredConditions[resolver.plannerEntity], resolver.conditionId);
                    chunk.SetComponentEnabled(ref this.resolvedEnableableType, i, isResolved);
                }
            }

            // TODO Linear search for now. We can optimize this later by using a Bloom Filter.
            private static bool ContainsConditionId(in DynamicBuffer<RequiredCondition> requiredConditions,
                ConditionHashId conditionId) {
                for (int i = 0; i < requiredConditions.Length; ++i) {
                    if (requiredConditions[i].conditionId == conditionId) {
                        // Found a required condition that's equal to the specified one
                        return true;
                    }
                }

                return false;
            }
        }
    }
}