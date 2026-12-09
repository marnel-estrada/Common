using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

using UnityEngine;

namespace CommonEcs.Goap {
    /// <summary>
    /// Atom actions should execute prior to this system
    ///
    /// Aside from a marker that ends atom actions, it's also the system that copies the atom action result
    /// into the agent result.
    /// </summary>
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(IdentifyAtomActionsThatCanExecuteSystem))]
    public partial struct EndAtomActionsSystem : ISystem {
        private EntityQuery atomActionsQuery;
        private EntityQuery agentsQuery;
        private EntityQuery plannersQuery;

        private EntityTypeHandle entityType;
        private ComponentTypeHandle<GoapAgent> agentType;
        private ComponentTypeHandle<AtomAction> atomActionType;
        private ComponentTypeHandle<GoapPlanner> plannerType;
        private ComponentTypeHandle<DebugEntity> debugEntityType;
        private ComponentLookup<GoapAgent> allAgents;
        private BufferLookup<ResolvedAction> allActionSets;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            // Note here that we only filter for atom actions that can execute
            this.atomActionsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<AtomAction>()
                .WithAll<AtomAction.CanExecute>()
                .Build(ref state);

            this.agentsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<GoapAgent>()
                .Build(ref state);

            this.plannersQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<GoapPlanner>()
                .Build(ref state);

            this.entityType = state.GetEntityTypeHandle();
            this.agentType = state.GetComponentTypeHandle<GoapAgent>();
            this.atomActionType = state.GetComponentTypeHandle<AtomAction>();
            this.plannerType = state.GetComponentTypeHandle<GoapPlanner>();
            this.debugEntityType = state.GetComponentTypeHandle<DebugEntity>();
            this.allAgents = state.GetComponentLookup<GoapAgent>();
            this.allActionSets = state.GetBufferLookup<ResolvedAction>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.entityType.Update(ref state);
            this.agentType.Update(ref state);
            this.atomActionType.Update(ref state);
            this.plannerType.Update(ref state);
            this.debugEntityType.Update(ref state);
            this.allAgents.Update(ref state);
            this.allActionSets.Update(ref state);

            ChangeStateFromCleanupToIdleJob changeFromCleanupToIdleJob = new() {
                agentType = this.agentType
            };
            state.Dependency = changeFromCleanupToIdleJob.ScheduleParallel(this.agentsQuery, state.Dependency);

            ProcessAtomActionsJob processAtomActionsJob = new() {
                atomActionType = this.atomActionType,
                allAgents = this.allAgents
            };
            state.Dependency = processAtomActionsJob.ScheduleParallel(this.atomActionsQuery, state.Dependency);

            // We try to reset the goal index first so that GoapAgent.state remains Executing.
            // Note that it is set to Idle in MoveToNextActionJob when last action failed or ended
            ResetPlannerGoalIndexJob resetGoalIndexJob = new() {
                plannerType = this.plannerType,
                allAgents = this.allAgents
            };
            state.Dependency = resetGoalIndexJob.ScheduleParallel(this.plannersQuery, state.Dependency);

            MoveToNextActionJob moveToNextActionJob = new() {
                entityType = this.entityType,
                agentType = this.agentType,
                debugEntityType = this.debugEntityType,
                allActionSets = this.allActionSets
            };
            state.Dependency = moveToNextActionJob.ScheduleParallel(this.agentsQuery, state.Dependency);
        }
        
        /// <summary>
        /// This is the system that changes the agent state from Cleanup to Idle
        /// We added Cleanup state so that actions have a chance to revert state after agent
        /// has completed executing an action.
        ///
        /// We execute this first to mark that the agent's actions have finished cleanup and can
        /// proceed to planning. Note that the jobs after this are the ones setting the state to
        /// Cleanup. After one frame, atom actions should have already executed their cleanup.
        /// </summary>
        [BurstCompile]
        private struct ChangeStateFromCleanupToIdleJob : IJobChunk {
            public ComponentTypeHandle<GoapAgent> agentType;
        
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapAgent> agents = chunk.GetNativeArray(ref this.agentType);
                
                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapAgent agent = agents[i];
                    if (agent.state != AgentState.CLEANUP) {
                        // Not yet cleaning up. Skip.
                        continue;
                    }

                    agent.state = AgentState.IDLE;
                    agents[i] = agent; // Modify
                }
            }
        }

        /// <summary>
        /// Routines like setting AtomAction.executing and setting GoapAgent.lastResult is done here
        /// </summary>
        [BurstCompile]
        private struct ProcessAtomActionsJob : IJobChunk {
            public ComponentTypeHandle<AtomAction> atomActionType;

            [NativeDisableParallelForRestriction]
            public ComponentLookup<GoapAgent> allAgents;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<AtomAction> atomActions = chunk.GetNativeArray(ref this.atomActionType);

                ChunkEntityEnumerator enumerator = new(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i)) {
                    AtomAction atomAction = atomActions[i];
                    GoapAgent agent = this.allAgents[atomAction.agentEntity];
                    agent.lastResult = atomAction.result;
                    
                    // We also set the executing flag so that AtomAction.MarkCanExecute() will not 
                    // be called again in IdentifyAtomActionsThatCanExecuteSystem.
                    // Note here that it is only executing if the last result was Running.
                    // If it was Success or Failed, then the atomAction is already done and
                    // no longer executing.
                    atomAction.executing = atomAction.result == GoapResult.RUNNING;

                    // Modify
                    atomActions[i] = atomAction;
                    this.allAgents[atomAction.agentEntity] = agent;
                }
            }
        }
        
        [BurstCompile]
        private struct ResetPlannerGoalIndexJob : IJobChunk {
            public ComponentTypeHandle<GoapPlanner> plannerType;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<GoapPlanner> planners = chunk.GetNativeArray(ref this.plannerType);
                
                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapPlanner planner = planners[i];
                    GoapAgent agent = this.allAgents[planner.agentEntity];
                    
                    if (agent.state != AgentState.EXECUTING) {
                        // Agent is not executing. We don't need to do anything.
                        continue;
                    }

                    if (agent.lastResult == GoapResult.FAILED || agent.lastResult == GoapResult.SUCCESS) {
                        // This means that the agent was executing and its last result was failed
                        // or success. In other words, the agent has done executing its current
                        // plan. So we reset the planner's goal index so it will plan for the
                        // main goal again.
                        planner.goalIndex = 0;
                        
                        // Modify
                        planners[i] = planner;
                    }
                }
            }
        }
        
        [BurstCompile]
        private struct MoveToNextActionJob : IJobChunk {
            [ReadOnly]
            public EntityTypeHandle entityType;
            
            public ComponentTypeHandle<GoapAgent> agentType;

            public ComponentTypeHandle<DebugEntity> debugEntityType;

            [ReadOnly]
            public BufferLookup<ResolvedAction> allActionSets;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<Entity> entities = chunk.GetNativeArray(this.entityType);
                NativeArray<GoapAgent> agents = chunk.GetNativeArray(ref this.agentType);
                NativeArray<DebugEntity> debugEntities = chunk.GetNativeArray(ref this.debugEntityType);
                
                DotsAssert.IsFalse(useEnabledMask);
                for (int i = 0; i < chunk.Count; i++) {
                    GoapAgent agent = agents[i];
                    if (agent.state != AgentState.EXECUTING) {
                        // Skip agents that are not executing
                        continue;
                    }

                    if (agent.lastResult == GoapResult.RUNNING) {
                        // Can't move or bail if the last result was running
                        continue;
                    }
                    
                    DebugEntity debug = debugEntities[i];

                    if (agent.lastResult == GoapResult.FAILED) {
                        // Bail the subsequent actions
                        // Agent should replan again
                        agent.state = AgentState.CLEANUP;

                        if (debug.enabled) {
                            // ReSharper disable once UseStringInterpolation (due to Burst)
                            Debug.Log($"Failed at action: {agent.currentActionIndex}, atomAction: {agent.currentAtomActionIndex}");
                        }
                    }

                    if (agent.lastResult == GoapResult.SUCCESS) {
                        MoveToNextAction(entities[i], ref agent, debug);
                    }
                    
                    // Modify
                    agents[i] = agent;
                }
            }

            private void MoveToNextAction(Entity agentEntity, ref GoapAgent agent, in DebugEntity debugEntity) {
                DynamicBuffer<ResolvedAction> actionSet = this.allActionSets[agent.plannerEntity];
                ResolvedAction currentAction = actionSet[agent.currentActionIndex];
                
                if (debugEntity.enabled) {
                    int breakpoint = 0;
                    ++breakpoint;
                }
                
                ++agent.currentAtomActionIndex;
                
                if (debugEntity.enabled) {
                    Debug.Log($"Agent {agentEntity.Index} moved atom action index: {agent.currentAtomActionIndex}");
                }
                
                if (agent.currentAtomActionIndex < currentAction.atomActionCount) {
                    // This means that there are still more atoms to execute
                    // We can't move to the next action
                    return;
                }

                // At this point, it means that we've reached the end of the atom actions of the action
                // We move to the next action
                ++agent.currentActionIndex;
                
                if (debugEntity.enabled) {
                    // ReSharper disable once UseStringInterpolation (due to Burst)
                    Debug.Log($"Agent {agentEntity.Index} moved action index: {agent.currentActionIndex}");
                }
                
                if (agent.currentActionIndex >= actionSet.Length) {
                    // This means that there are no more actions to execute
                    // Execution is done. We set state to Cleanup so that the agent will plan again.
                    agent.state = AgentState.CLEANUP;
                    return;
                }

                // We set to zero here as it is a new action to execute
                agent.currentAtomActionIndex = 0;
            }
        }
    }
}