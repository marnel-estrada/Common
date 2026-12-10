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
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.resolverType.Update(ref state);
            this.resolvedType.Update(ref state);
            this.allPlanners.Update(ref state);

            IdentifyJob job = new() {
                resolverHandle = this.resolverType,
                resolvedEnableableType = this.resolvedType,
                allPlanners = this.allPlanners
            };
            state.Dependency = job.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct IdentifyJob : IJobChunk {
            public ComponentTypeHandle<ConditionResolver> resolverHandle;
            public ComponentTypeHandle<ConditionResolver.Resolved> resolvedEnableableType;

            [ReadOnly]
            public ComponentLookup<GoapPlanner> allPlanners;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<ConditionResolver> resolvers = chunk.GetNativeArray(ref this.resolverHandle);
                for (int i = 0; i < resolvers.Length; ++i) {
                    ConditionResolver resolver = resolvers[i];
                    GoapPlanner planner = this.allPlanners[resolver.plannerEntity];

                    // Set whether the condition is resolved or not
                    // Only planners that are resolving conditions need the required conditions buffer
                    // The mask is only valid while the planner is resolving conditions
                    bool isResolved = planner.state != PlanningState.RESOLVING_CONDITIONS
                        || !planner.requiredConditionsMask.IsSet(resolver.resultIndex);
                    chunk.SetComponentEnabled(ref this.resolvedEnableableType, i, isResolved);
                }
            }
        }
    }
}