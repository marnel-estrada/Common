using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    /// <summary>
    /// Atom action systems should execute between IdentifyAtomActionsThatCanExecuteSystem and
    /// EndAtomActionsSystem.
    /// </summary>
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(ChangeAgentStateToExecutingSystem))]
    public partial struct IdentifyAtomActionsThatCanExecuteSystem : ISystem {
        private EntityQuery query;

        private ComponentTypeHandle<AtomAction> atomActionType;
        private ComponentTypeHandle<AtomAction.CanExecute> canExecuteType;
        private ComponentTypeHandle<AtomAction.Cleanup> cleanupType;
        private ComponentLookup<GoapAgent> allAgents;
        private ComponentLookup<DebugEntity> allDebugEntities;
        private BufferLookup<ResolvedAction> allActionSets;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<AtomAction>()
                .WithPresentRW<AtomAction.CanExecute, AtomAction.Cleanup>()
                .Build(ref state);

            this.atomActionType = state.GetComponentTypeHandle<AtomAction>();
            this.canExecuteType = state.GetComponentTypeHandle<AtomAction.CanExecute>();
            this.cleanupType = state.GetComponentTypeHandle<AtomAction.Cleanup>();
            this.allAgents = state.GetComponentLookup<GoapAgent>(true);
            this.allDebugEntities = state.GetComponentLookup<DebugEntity>(true);
            this.allActionSets = state.GetBufferLookup<ResolvedAction>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.atomActionType.Update(ref state);
            this.canExecuteType.Update(ref state);
            this.cleanupType.Update(ref state);
            this.allAgents.Update(ref state);
            this.allDebugEntities.Update(ref state);
            this.allActionSets.Update(ref state);

            IdentifyJob identifyJob = new() {
                atomActionType = this.atomActionType,
                canExecuteType = this.canExecuteType,
                cleanupType = this.cleanupType,
                allAgents = this.allAgents,
                allDebugEntities = this.allDebugEntities,
                allActionSets = this.allActionSets
            };
            state.Dependency = identifyJob.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct IdentifyJob : IJobChunk {
            public ComponentTypeHandle<AtomAction> atomActionType;
            public ComponentTypeHandle<AtomAction.CanExecute> canExecuteType;
            public ComponentTypeHandle<AtomAction.Cleanup> cleanupType;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            [ReadOnly]
            public ComponentLookup<DebugEntity> allDebugEntities;
            
            [ReadOnly]
            public BufferLookup<ResolvedAction> allActionSets;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<AtomAction> atomActions = chunk.GetNativeArray(ref this.atomActionType);
                for (int i = 0; i < atomActions.Length; ++i) {
                    AtomAction atomAction = atomActions[i];
                    GoapAgent agent = this.allAgents[atomAction.agentEntity];
                    DebugEntity debugEntity = this.allDebugEntities[atomAction.agentEntity];
                    
                    // Cleanup is enabled on every atom action of an agent for the frame it is in CLEANUP
                    chunk.SetComponentEnabled(ref this.cleanupType, i, agent.state == AgentState.CLEANUP);

                    try {
                        if (agent.state != AgentState.EXECUTING) {
                            // Agent owner is not executing
                            // We skip but we set canExecute to false so that the system that processes the action
                            // will not run this
                            // We disable CanExecute so that the system that processes the action will not run this
                            chunk.SetComponentEnabled(ref this.canExecuteType, i, false);
                            continue;
                        }

                        if (atomAction.executing) {
                            if (debugEntity.enabled) {
                                int breakpoint = 0;
                                ++breakpoint;
                            }
                            
                            // The atom action is already currently executing. We should not continue
                            // because if we do, we will call AtomAction.MarkCanExecute() which will reset
                            // the started flag. If we do this, Start() routines will be invoked again
                            // and this is a bug because the action could be stuck.
                            continue;
                        }

                        if (CanExecute(atomAction, agent)) {
                            if (debugEntity.enabled) {
                                int breakpoint = 0;
                                ++breakpoint;
                            }
                            
                            chunk.SetComponentEnabled(ref this.canExecuteType, i, true);
                            atomAction.MarkCanExecute();
                        } else {
                            // Reset this to false so that other systems that are using this will not
                            // mistake that the atom action is still running.
                            // Only one atom action should run per frame per agent.
                            chunk.SetComponentEnabled(ref this.canExecuteType, i, false);
                            atomAction.executing = false;
                        }
                    } finally {
                        // Modify
                        atomActions[i] = atomAction;
                    }   
                }
            }

            private bool CanExecute(in AtomAction atomAction, in GoapAgent agent) {
                // Note that the resolved actions are tied up to the planner entity
                DynamicBuffer<ResolvedAction> actionSet = this.allActionSets[agent.plannerEntity];
                int currentActionId = actionSet[agent.currentActionIndex].actionId;
                if (atomAction.actionId != currentActionId) {
                    // Not the action to carry out yet
                    return false;
                }

                // Returns true if the atom action's order is also the same as the agent's
                // currentAtomActionIndex
                return agent.currentAtomActionIndex == atomAction.orderIndex;
            }
        }
    }
}