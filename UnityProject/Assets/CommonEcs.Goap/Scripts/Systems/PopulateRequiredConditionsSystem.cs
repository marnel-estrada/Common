using System;

using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    /// <summary>
    /// Populates the dynamic buffer of RequiredCondition elements based on the current goal
    /// of the planner
    /// </summary>
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(StartPlanningSystem))]
    public partial struct PopulateRequiredConditionsSystem : ISystem {
        private EntityQuery query;

        // Type handles
        private ComponentTypeHandle<GoapPlanner> plannerType;
        private BufferTypeHandle<RequiredCondition> requiredConditionType;
        private BufferTypeHandle<ConditionValueMap.Entry> bucketType;
        private ComponentLookup<GoapAgent> allAgents;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapPlanner, RequiredCondition>()
                .WithAll<ConditionValueMap.Entry>()
                .Build(ref state);

            this.plannerType = state.GetComponentTypeHandle<GoapPlanner>();
            this.requiredConditionType = state.GetBufferTypeHandle<RequiredCondition>();
            this.bucketType = state.GetBufferTypeHandle<ConditionValueMap.Entry>(true);
            this.allAgents = state.GetComponentLookup<GoapAgent>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.plannerType.Update(ref state);
            this.requiredConditionType.Update(ref state);
            this.bucketType.Update(ref state);
            this.allAgents.Update(ref state);

            PopulateJob populateJob = new() {
                plannerType = this.plannerType,
                requiredConditionType = this.requiredConditionType,
                bucketType = this.bucketType,
                allAgents = this.allAgents
            };
            state.Dependency = populateJob.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct PopulateJob : IJobChunk {
            public ComponentTypeHandle<GoapPlanner> plannerType;
            public BufferTypeHandle<RequiredCondition> requiredConditionType;
            
            [ReadOnly]
            public BufferTypeHandle<ConditionValueMap.Entry> bucketType;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapPlanner> planners = chunk.GetNativeArray(ref this.plannerType);
                BufferAccessor<RequiredCondition> requiredConditionsList = chunk.GetBufferAccessor(ref this.requiredConditionType);
                BufferAccessor<ConditionValueMap.Entry> buckets = chunk.GetBufferAccessor(ref this.bucketType);
                
                // This is used to keep track of actions that were already added
                NativeHashSet<int> addedActions = new(64, Allocator.Temp);

                for (int i = 0; i < chunk.Count; ++i) {
                    GoapPlanner planner = planners[i];
                    if (planner.state != PlanningState.RESOLVING_CONDITIONS) {
                        // No need to continue if planner is no longer resolving conditions
                        continue;
                    }

                    if (planner.currentGoal.IsSome) {
                        // We just reuse the hash set here to avoid frequent memory allocation
                        addedActions.Clear();
                        DynamicBuffer<RequiredCondition> requiredConditions = requiredConditionsList[i];
                        Process(ref planner, ref requiredConditions, ref addedActions);
                        
                        // Convert to a mask indexed by bucket index so resolvers can check with their resultIndex
                        DynamicBuffer<ConditionValueMap.Entry> bucket = buckets[i];
                        planner.requiredConditionsMask = ToMask(ref requiredConditions, ref bucket);
                        planners[i] = planner; // Modify
                    } else {
                        // Should have a current goal
                        throw new Exception("Planner is trying to plan but doesn't have a current goal.");
                    }
                }
            }

            private void Process(ref GoapPlanner planner, ref DynamicBuffer<RequiredCondition> requiredConditions, 
                ref NativeHashSet<int> addedActions) {
                // Clear first
                requiredConditions.Clear();

                GoapAgent agent = this.allAgents[planner.agentEntity];
                GoapDomain domain = agent.Domain;
                
                // Add the goal first since it may have a resolver
                Condition currentGoal = planner.currentGoal.ValueOr(default);
                requiredConditions.Add(new RequiredCondition(currentGoal.id));
                
                // Recurse to all preconditions of the goal until there are no actions left
                AddPreconditions(ref requiredConditions, ref addedActions, domain, currentGoal);
            }

            private void AddPreconditions(ref DynamicBuffer<RequiredCondition> requiredConditions, 
                ref NativeHashSet<int> addedActions, in GoapDomain domain, in Condition effect) {
                // We don't use match here because this needs to fast as much as possible
                ValueTypeOption<FixedList128Bytes<int>> foundActionIndices = domain.GetActionIndices(effect);
                if (foundActionIndices.IsNone) {
                    // No more actions for specified effect
                    return;
                }

                FixedList128Bytes<int> actionIndices = foundActionIndices.ValueOr(default);
                for (int i = 0; i < actionIndices.Length; ++i) {
                    GoapAction action = domain.GetAction(actionIndices[i]);

                    if (addedActions.Contains(action.id)) {
                        // The action was already added. We skip.
                        continue;
                    }
                    
                    AddPreconditions(ref requiredConditions, ref addedActions, action);
                    RecurseThroughPreconditions(ref requiredConditions, ref addedActions, domain, action);
                }
            }

            // Adds the preconditions of the specified action
            private static void AddPreconditions(ref DynamicBuffer<RequiredCondition> requiredConditions, 
                ref NativeHashSet<int> addedActions, in GoapAction action) {
                ConditionList10 preconditions = action.preconditions;
                for (int i = 0; i < preconditions.Count; ++i) {
                    requiredConditions.Add(new RequiredCondition(preconditions[i].id));
                }

                addedActions.Add(action.id);
            }

            private void RecurseThroughPreconditions(ref DynamicBuffer<RequiredCondition> requiredConditions, 
                ref NativeHashSet<int> addedActions, in GoapDomain domain, in GoapAction action) {
                ConditionList10 preconditions = action.preconditions;
                for (int i = 0; i < preconditions.Count; ++i) {
                    AddPreconditions(ref requiredConditions, ref addedActions, domain, preconditions[i]);
                }
            }

            private static BitMask128 ToMask(ref DynamicBuffer<RequiredCondition> requiredConditions,
                ref DynamicBuffer<ConditionValueMap.Entry> bucket) {
                BitMask128 mask = new();
                
                for (int i = 0; i < requiredConditions.Length; i++) {
                    int index = ConditionValueMap.IndexOf(ref bucket, requiredConditions[i].conditionId);
                    if (index >= 0) {
                        mask.Set(index);
                    }
                }

                return mask;
            } 
        }
    }
}