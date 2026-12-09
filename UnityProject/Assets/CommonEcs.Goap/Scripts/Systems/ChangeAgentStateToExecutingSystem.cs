using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(MoveToNextGoalIfPlanningFailedSystem))]
    public partial struct ChangeAgentStateToExecutingSystem : ISystem {
        private EntityQuery query;

        private ComponentTypeHandle<GoapAgent> agentType;
        private ComponentLookup<GoapPlanner> allPlanners;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapAgent>()
                .Build(ref state);

            this.agentType = state.GetComponentTypeHandle<GoapAgent>();
            this.allPlanners = state.GetComponentLookup<GoapPlanner>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.agentType.Update(ref state);
            this.allPlanners.Update(ref state);

            ChangeStateJob changeStateJob = new() {
                agentType = this.agentType,
                allPlanners = this.allPlanners
            };
            state.Dependency = changeStateJob.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct ChangeStateJob : IJobChunk {
            public ComponentTypeHandle<GoapAgent> agentType;

            [ReadOnly]
            public ComponentLookup<GoapPlanner> allPlanners;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapAgent> agents = chunk.GetNativeArray(ref this.agentType);
                for (int i = 0; i < agents.Length; ++i) {
                    GoapAgent agent = agents[i];
                    GoapPlanner planner = this.allPlanners[agent.plannerEntity];
                    if (agent.state != AgentState.PLANNING || planner.state != PlanningState.SUCCESS) {
                        continue;
                    }

                    // This means that planning has succeeded and agent can proceed to execute
                    // actions
                    agent.state = AgentState.EXECUTING;
                        
                    // Don't forget to reset this. It may retain the previous result of 
                    // success or fail.
                    agent.lastResult = GoapResult.RUNNING;
                        
                    // Also reset the variables needed for action execution
                    agent.currentActionIndex = 0;
                    agent.currentAtomActionIndex = 0;
                        
                    // Modify
                    agents[i] = agent;
                }
            }
        }
    }
}