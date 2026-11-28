using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace CommonEcs.UtilityBrain {
    [UpdateInGroup(typeof(UtilityBrainSystemGroup))]
    [UpdateAfter(typeof(IdentifyOptionsAndConsiderationsToExecuteSystem))]
    [UpdateBefore(typeof(WriteValuesToOwnersSystem))]
    public abstract partial class ConsiderationBaseSystem<TComponent, TProcessor> : JobSystemBase
        where TComponent : unmanaged, IConsiderationComponent
        where TProcessor : unmanaged, IConsiderationProcess<TComponent> {
        private EntityQuery query;
        private bool isFilterZeroSized;
        
        protected override void OnCreate() {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Consideration>()
                .WithAll<Consideration.ShouldExecute>()
                .WithAll<TComponent>()
                .Build(this);
            
            this.isFilterZeroSized = TypeManager.GetTypeInfo(TypeManager.GetTypeIndex<TComponent>()).IsZeroSized;
        }

        protected virtual bool CanExecute => true;

        protected override JobHandle OnUpdate(JobHandle inputDeps) {
            if (!this.CanExecute) {
                // Can't execute based on some logic. The deriving system might be waiting for something.
                return inputDeps;
            }
            
            NativeArray<int> chunkBaseEntityIndices = this.query.CalculateBaseEntityIndexArrayAsync(
                WorldUpdateAllocator, inputDeps, out JobHandle chunkBaseIndicesHandle);
            inputDeps = JobHandle.CombineDependencies(inputDeps, chunkBaseIndicesHandle);

            // Schedule the job depending on where the filter component has data or not
            if (this.isFilterZeroSized) {
                // The filter component has no data (like a tag component)
                ComputeConsiderationsEmptyDataJob emptyDataJob = new() {
                    chunkBaseEntityIndices = chunkBaseEntityIndices,
                    considerationType = GetComponentTypeHandle<Consideration>(),
                    processor = PrepareProcessor()
                };
                inputDeps = this.ShouldScheduleParallel ? emptyDataJob.ScheduleParallel(this.query, inputDeps) : 
                    emptyDataJob.Schedule(this.query, inputDeps);
            } else {
                // Filter component has data
                ComputeConsiderationsHasDataJob hasDataJob = new() {
                    chunkBaseEntityIndices = chunkBaseEntityIndices,
                    considerationType = GetComponentTypeHandle<Consideration>(),
                    filterType = GetComponentTypeHandle<TComponent>(),
                    processor = PrepareProcessor()
                };
                inputDeps = this.ShouldScheduleParallel ? hasDataJob.ScheduleParallel(this.query, inputDeps) : 
                    hasDataJob.Schedule(this.query, inputDeps);
            }
            
            // Don't forget to dispose
            inputDeps = chunkBaseEntityIndices.Dispose(inputDeps);

            return inputDeps;
        }
        
        /// <summary>
        /// There may be times that the action system might not want to schedule in parallel
        /// Like for cases when they write using ComponentLookup
        /// </summary>
        protected virtual bool ShouldScheduleParallel => true;

        protected abstract TProcessor PrepareProcessor();
        
        [BurstCompile]
        public struct ComputeConsiderationsHasDataJob : IJobChunk {
            [ReadOnly]
            public NativeArray<int> chunkBaseEntityIndices;

            public ComponentTypeHandle<Consideration> considerationType;

            public ComponentTypeHandle<TComponent> filterType;

            public TProcessor processor;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<Consideration> considerations = chunk.GetNativeArray(ref this.considerationType);
                
                NativeArray<TComponent> filters = chunk.GetNativeArray(ref this.filterType);
                
                this.processor.BeforeChunkIteration(chunk);

                ChunkEntityEnumeratorWithQueryIndex enumerator = new(
                    useEnabledMask, chunkEnabledMask, chunk.Count, ref this.chunkBaseEntityIndices, unfilteredChunkIndex);
                while (enumerator.NextEntity(out int i, out int queryIndex)) {
                    Consideration consideration = considerations[i];
                    TComponent filter = filters[i];
                    consideration.value = this.processor.ComputeUtility(consideration.agentEntity, filter, i, queryIndex);
                    
                    // Modify
                    considerations[i] = consideration;
                }
            }
        }
        
        [BurstCompile]
        public struct ComputeConsiderationsEmptyDataJob : IJobChunk {
            [ReadOnly]
            public NativeArray<int> chunkBaseEntityIndices;

            public ComponentTypeHandle<Consideration> considerationType;
            
            public TProcessor processor;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<Consideration> considerations = chunk.GetNativeArray(ref this.considerationType);
                
                TComponent defaultFilter = default; // This will be used if TActionFilter has no chunk (it's a tag component)
                
                this.processor.BeforeChunkIteration(chunk);

                ChunkEntityEnumeratorWithQueryIndex enumerator = new(
                    useEnabledMask, chunkEnabledMask, chunk.Count, ref this.chunkBaseEntityIndices, unfilteredChunkIndex);
                while (enumerator.NextEntity(out int i, out int queryIndex)) {
                    Consideration consideration = considerations[i];
                    
                    // Filter has no component. Just use default data.
                    consideration.value = this.processor.ComputeUtility(consideration.agentEntity, defaultFilter, i, queryIndex);
                    
                    // Modify
                    considerations[i] = consideration;
                }
            }
        }
    }
}