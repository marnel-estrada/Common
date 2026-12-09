using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace CommonEcs.Goap {
    [UpdateInGroup(typeof(GoapSystemGroup))]
    public partial struct ReplanSystem : ISystem {
        private EntityQuery atomActionsQuery;
        private EntityQuery plannersQuery;
        private EntityQuery agentsQuery;

        private ComponentTypeHandle<AtomAction> atomActionType;
        private ComponentTypeHandle<AtomAction.CanExecute> canExecuteType;
        private ComponentTypeHandle<GoapPlanner> plannerType;
        private ComponentTypeHandle<GoapAgent> agentType;
        private ComponentLookup<GoapAgent> allAgents;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.atomActionsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<AtomAction>()
                .WithPresentRW<AtomAction.CanExecute>()
                .Build(ref state);

            this.plannersQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapPlanner>()
                .Build(ref state);

            this.agentsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<GoapAgent>()
                .Build(ref state);

            this.atomActionType = state.GetComponentTypeHandle<AtomAction>();
            this.canExecuteType = state.GetComponentTypeHandle<AtomAction.CanExecute>();
            this.plannerType = state.GetComponentTypeHandle<GoapPlanner>();
            this.agentType = state.GetComponentTypeHandle<GoapAgent>();
            this.allAgents = state.GetComponentLookup<GoapAgent>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.atomActionType.Update(ref state);
            this.canExecuteType.Update(ref state);
            this.plannerType.Update(ref state);
            this.agentType.Update(ref state);
            this.allAgents.Update(ref state);

            ResetAtomActionsJob resetAtomActionsJob = new() {
                atomActionType = this.atomActionType,
                canExecuteType = this.canExecuteType,
                allAgents = this.allAgents
            };
            JobHandle resetAtomActionsHandle = resetAtomActionsJob.ScheduleParallel(this.atomActionsQuery, state.Dependency);

            ResetGoalIndexJob resetGoalIndexJob = new() {
                plannerType = this.plannerType,
                allAgents = this.allAgents
            };
            JobHandle resetGoalIndexHandle = resetGoalIndexJob.ScheduleParallel(this.plannersQuery, state.Dependency);

            // We can combine these two since it doesn't touch GoapAgent
            state.Dependency = JobHandle.CombineDependencies(resetAtomActionsHandle, resetGoalIndexHandle);

            SetCleanupStateJob setCleanupStateJob = new() {
                agentType = this.agentType
            };
            state.Dependency = setCleanupStateJob.ScheduleParallel(this.agentsQuery, state.Dependency);
        }
        
        [BurstCompile]
        private struct ResetAtomActionsJob : IJobChunk {
            public ComponentTypeHandle<AtomAction> atomActionType;
            public ComponentTypeHandle<AtomAction.CanExecute> canExecuteType;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<AtomAction> actions = chunk.GetNativeArray(ref this.atomActionType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    AtomAction action = actions[i];
                    GoapAgent agent = this.allAgents[action.agentEntity];
                    if (!agent.replanRequested) {
                        continue;
                    }

                    // Its agent has replanned
                    // We reset the states such that the action will no longer run
                    chunk.SetComponentEnabled(ref this.canExecuteType, i, false); // Set to can't execute
                    action.executing = false;
                    action.started = false;
                    action.result = GoapResult.FAILED;
                    
                    // Modify
                    actions[i] = action;
                }
            }
        }
        
        [BurstCompile]
        private struct ResetGoalIndexJob : IJobChunk {
            public ComponentTypeHandle<GoapPlanner> plannerType;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapPlanner> planners = chunk.GetNativeArray(ref this.plannerType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapPlanner planner = planners[i];
                    GoapAgent agent = this.allAgents[planner.agentEntity];
                    if (!agent.replanRequested) {
                        continue;
                    }
                    
                    // Its agent has replanned
                    // We reset goal index so it will plan for the main goal again
                    planner.goalIndex = 0;
                    
                    // Modify
                    planners[i] = planner;
                }
            }
        }
        
        [BurstCompile]
        private struct SetCleanupStateJob : IJobChunk {
            public ComponentTypeHandle<GoapAgent> agentType;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapAgent> agents = chunk.GetNativeArray(ref this.agentType);

                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapAgent agent = agents[i];
                    if (!agent.replanRequested) {
                        continue;
                    }

                    // We also reset other values here to ensure that they are in correct values
                    // such they would replan again
                    agent.lastResult = GoapResult.FAILED;
                    agent.state = AgentState.CLEANUP;
                
                    agent.replanRequested = false;
                    
                    // Modify
                    agents[i] = agent;
                }
            }
        }
    }
}