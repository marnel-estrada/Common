using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace CommonEcs.Goap {
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(ReplanSystem))]
    public partial struct StartPlanningSystem : ISystem {
        private EntityQuery plannerQuery;
        private EntityQuery agentsQuery;

        private ComponentTypeHandle<GoapPlanner> plannerType;
        private BufferTypeHandle<ConditionValueMap.Entry> bucketType;
        private ComponentLookup<GoapAgent> allAgents;

        private EntityTypeHandle entityType;
        private ComponentTypeHandle<GoapAgent> agentType;
        private ComponentTypeHandle<DebugEntity> debugEntityType;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.plannerQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapPlanner, ConditionValueMap.Entry>()
                .Build(ref state);

            this.agentsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapAgent>()
                .Build(ref state);

            this.plannerType = state.GetComponentTypeHandle<GoapPlanner>();
            this.bucketType = state.GetBufferTypeHandle<ConditionValueMap.Entry>();
            this.allAgents = state.GetComponentLookup<GoapAgent>(true);

            this.entityType = state.GetEntityTypeHandle();
            this.agentType = state.GetComponentTypeHandle<GoapAgent>();
            this.debugEntityType = state.GetComponentTypeHandle<DebugEntity>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.plannerType.Update(ref state);
            this.bucketType.Update(ref state);
            this.allAgents.Update(ref state);
            this.entityType.Update(ref state);
            this.agentType.Update(ref state);
            this.debugEntityType.Update(ref state);

            StartPlanningJob startPlanningJob = new() {
                plannerType = this.plannerType,
                bucketType = this.bucketType,
                allAgents = this.allAgents
            };
            state.Dependency = startPlanningJob.ScheduleParallel(this.plannerQuery, state.Dependency);

            SetIdleAgentsWithGoalsToPlanningJob setToPlanningJob = new() {
                entityType = this.entityType,
                agentType = this.agentType,
                debugEntityType = this.debugEntityType
            };
            state.Dependency = setToPlanningJob.ScheduleParallel(this.agentsQuery, state.Dependency);
        }

        [BurstCompile]
        private struct StartPlanningJob : IJobChunk {
            public ComponentTypeHandle<GoapPlanner> plannerType;
            public BufferTypeHandle<ConditionValueMap.Entry> bucketType;
            
            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapPlanner> planners = chunk.GetNativeArray(ref this.plannerType);
                BufferAccessor<ConditionValueMap.Entry> buckets = 
                    chunk.GetBufferAccessor(ref this.bucketType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapPlanner planner = planners[i];
                    
                    GoapAgent agent = this.allAgents[planner.agentEntity];
                    if (agent.state != AgentState.IDLE) {
                        // Maybe the state is currently planning of executing
                        continue;
                    }
                
                    if (agent.goals.Count == 0) {
                        // No goals specified yet
                        continue;
                    }
                
                    DotsAssert.IsTrue(planner.goalIndex >= 0 && planner.goalIndex < agent.goals.Count);
                    planner.StartPlanning(agent.GetGoal(planner.goalIndex));
                    
                    // Reset the condition values
                    DynamicBuffer<ConditionValueMap.Entry> bucket = buckets[i];
                    ConditionsMap.ResetValues(ref bucket);
                    
                    // Modify
                    planners[i] = planner;
                }
            }
        }
        
        [BurstCompile]
        private struct SetIdleAgentsWithGoalsToPlanningJob : IJobChunk {
            [ReadOnly]
            public EntityTypeHandle entityType;
            
            public ComponentTypeHandle<GoapAgent> agentType;

            [ReadOnly]
            public ComponentTypeHandle<DebugEntity> debugEntityType;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<Entity> entities = chunk.GetNativeArray(this.entityType);
                NativeArray<GoapAgent> agents = chunk.GetNativeArray(ref this.agentType);
                NativeArray<DebugEntity> debugEntities = chunk.GetNativeArray(ref this.debugEntityType);
                
                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapAgent agent = agents[i];

                    if (agent.state != AgentState.IDLE || agent.goals.Count <= 0) {
                        continue;
                    }

                    // Agent must have started planning
                    agent.state = AgentState.PLANNING;

                    DebugEntity debugEntity = debugEntities[i];
                    if (debugEntity.enabled) {
                        Debug.Log($"Agent {entities[i].Index} has been set to AgentState.PLANNING.");
                    }
                        
                    // Modify
                    agents[i] = agent;
                }
            }
        }
    }
}