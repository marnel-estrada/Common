using System;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;

namespace CommonEcs.Goap {
    /// <summary>
    /// An abstract base class for atom action systems
    /// </summary>
    /// <typeparam name="TActionFilter"></typeparam>
    /// <typeparam name="TProcessor"></typeparam>
    [UpdateInGroup(typeof(GoapSystemGroup))]
    [UpdateAfter(typeof(IdentifyAtomActionsThatCanExecuteSystem))]
    [UpdateBefore(typeof(EndAtomActionsSystem))]
    public abstract partial class AtomActionBaseSystem<TActionFilter, TProcessor> : JobSystemBase
        where TActionFilter : unmanaged, IAtomActionComponent
        where TProcessor : unmanaged, IAtomActionProcess<TActionFilter> {
        private EntityQuery query;
        protected bool isActionFilterHasArray;

        protected override void OnCreate() {
            this.query = PrepareQuery();
            RequireForUpdate(this.query);

            // Action has array if it's not zero sized
            this.isActionFilterHasArray = !TypeManager.GetTypeInfo(TypeManager.GetTypeIndex<TActionFilter>()).IsZeroSized;
        }

        protected virtual EntityQuery PrepareQuery() {
            return GetEntityQuery(typeof(AtomAction), typeof(TActionFilter));
        }

        protected virtual bool CanExecute => true;

        protected override JobHandle OnUpdate(JobHandle inputDeps) {
            if (!CanExecute) {
                return inputDeps;
            }

            TProcessor processor;
            if (this.ShouldPrepareProcessorWithJobHandle) {
                inputDeps = PrepareProcessorWithJobHandle(inputDeps, out processor);
            } else {
                processor = PrepareProcessor();
            }
            
            NativeArray<int> chunkBaseEntityIndices = this.query.CalculateBaseEntityIndexArrayAsync(
                WorldUpdateAllocator, inputDeps, out JobHandle chunkBaseIndicesHandle);
            inputDeps = JobHandle.CombineDependencies(inputDeps, chunkBaseIndicesHandle);
            ExecuteAtomActionJob executeAtomActionJob = new() {
                chunkBaseEntityIndices = chunkBaseEntityIndices,
                atomActionType = GetComponentTypeHandle<AtomAction>(),
                actionFilterType = GetComponentTypeHandle<TActionFilter>(),
                isActionFilterHasArray = this.isActionFilterHasArray, // Action filter has array if it's not zero sized
                processor = processor,
                allAgents = GetComponentLookup<GoapAgent>(true),
                allDebugEntities = GetComponentLookup<DebugEntity>(true)
            };

            try {
                inputDeps = this.ShouldScheduleParallel ?
                    executeAtomActionJob.ScheduleParallel(this.query, inputDeps) : executeAtomActionJob.Schedule(this.query, inputDeps);
                AfterJobScheduling(inputDeps);
                
                // Don't forget to dispose
                inputDeps = chunkBaseEntityIndices.Dispose(inputDeps);
                
                return inputDeps;
            } catch (InvalidOperationException e) {
                Debug.LogError(typeof(TActionFilter));
                Debug.LogError(e.Message);
                Debug.LogError(e.StackTrace);
                throw;
            }
        }

        protected virtual void AfterJobScheduling(in JobHandle handle) {
            // Routines like calling AddJobHandleForProducer() may be placed here
        }

        /// <summary>
        /// There may be times that the action system might not want to schedule in parallel
        /// Like for cases when they write using ComponentLookup
        /// </summary>
        protected virtual bool ShouldScheduleParallel => true;

        protected ref EntityQuery Query => ref this.query;

        protected abstract TProcessor PrepareProcessor();
        
        // Returns whether the processor should be prepared with JobHandle dependency. This may be used for cases
        // when the processor needs to execute another job first to function.
        protected virtual bool ShouldPrepareProcessorWithJobHandle => false;

        protected virtual JobHandle PrepareProcessorWithJobHandle(JobHandle inputDeps, out TProcessor processor) {
            processor = default;
            return inputDeps;
        }

        // We need this to be public so it can be referenced in AssemblyInfo
        [BurstCompile]
        public struct ExecuteAtomActionJob : IJobChunk {
            [ReadOnly]
            public NativeArray<int> chunkBaseEntityIndices;
            
            public ComponentTypeHandle<AtomAction> atomActionType;
            public ComponentTypeHandle<TActionFilter> actionFilterType;
            public bool isActionFilterHasArray;
            public TProcessor processor;

            [ReadOnly]
            public ComponentLookup<GoapAgent> allAgents;

            [ReadOnly]
            public ComponentLookup<DebugEntity> allDebugEntities;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<AtomAction> atomActions = chunk.GetNativeArray(ref this.atomActionType);

                NativeArray<TActionFilter> filterActions = this.isActionFilterHasArray 
                    ? chunk.GetNativeArray(ref this.actionFilterType) 
                    : default;

                this.processor.BeforeChunkIteration(chunk);

                DotsAssert.IsFalse(useEnabledMask);
                int baseEntityIndex = this.chunkBaseEntityIndices[unfilteredChunkIndex];

                if (this.isActionFilterHasArray) {
                    ExecuteHasData(chunk, baseEntityIndex, ref atomActions, ref filterActions);
                } else {
                    ExecuteNoData(chunk, baseEntityIndex, ref atomActions);
                }
            }

            private void ExecuteHasData(in ArchetypeChunk chunk, int baseEntityIndex,
                ref NativeArray<AtomAction> atomActions, ref NativeArray<TActionFilter> filterActions) {
                for (int i = 0; i < chunk.Count; i++) {
                    int queryIndex = baseEntityIndex + i;
                    AtomAction atomAction = atomActions[i];
                    GoapAgent agent = this.allAgents[atomAction.agentEntity];
                    DebugEntity debug = this.allDebugEntities[atomAction.agentEntity];
                    TActionFilter actionFilter = filterActions[i];

                    try {
                        if (debug.enabled) {
                            int breakpoint = 0;
                            ++breakpoint;
                        }

                        if (agent.state == AgentState.CLEANUP) {
                            // Time to cleanup
                            this.processor.Cleanup(ref atomAction, ref actionFilter, i, queryIndex);
                            continue;
                        }

                        if (!atomAction.canExecute) {
                            // The current atom action cannot execute yet
                            // Or not yet time to execute
                            continue;
                        }

                        ExecuteAction(ref atomAction, ref actionFilter, i, queryIndex);
                    } finally {
                        atomActions[i] = atomAction; // Modify
                        filterActions[i] = actionFilter; // Modify
                    }
                }
            }
            
            private void ExecuteNoData(in ArchetypeChunk chunk, int baseEntityIndex, ref NativeArray<AtomAction> atomActions) {
                TActionFilter defaultActionFilter = default; // This will be used if TActionFilter has no chunk (it's a tag component)
                for (int i = 0; i < chunk.Count; i++) {
                    int queryIndex = baseEntityIndex + i;
                    AtomAction atomAction = atomActions[i];
                    GoapAgent agent = this.allAgents[atomAction.agentEntity];
                    DebugEntity debug = this.allDebugEntities[atomAction.agentEntity];

                    try {
                        if (debug.enabled) {
                            int breakpoint = 0;
                            ++breakpoint;
                        }

                        if (agent.state == AgentState.CLEANUP) {
                            // Time to cleanup
                            this.processor.Cleanup(ref atomAction, ref defaultActionFilter, i, queryIndex);
                            continue;
                        }

                        if (!atomAction.canExecute) {
                            // The current atom action cannot execute yet
                            // Or not yet time to execute
                            continue;
                        }

                        ExecuteAction(ref atomAction, ref defaultActionFilter, i, queryIndex);
                    } finally {
                        atomActions[i] = atomAction; // Modify
                    }
                }
            }

            private void ExecuteAction(ref AtomAction atomAction, ref TActionFilter actionFilter, int chunkIndex, int queryIndex) {
                if (!atomAction.started) {
                    // We call Start() if not yet started
                    atomAction.result = this.processor.Start(ref atomAction, ref actionFilter, chunkIndex, queryIndex);
                    atomAction.started = true;

                    if (atomAction.result == GoapResult.FAILED || atomAction.result == GoapResult.SUCCESS) {
                        // No need to proceed to update if the Start already failed or succeeded
                        return;
                    }
                }

                atomAction.result = this.processor.Update(ref atomAction, ref actionFilter, chunkIndex, queryIndex);
            }
        }
    }
}