using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.UtilityBrain {
    [UpdateInGroup(typeof(UtilityBrainSystemGroup))]
    public partial struct ResolveBestOptionSystem : ISystem {
        private EntityQuery query;

        private ComponentTypeHandle<UtilityBrain> brainType;
        private ComponentTypeHandle<UtilityBrain.ShouldExecute> shouldExecuteType;
        private BufferTypeHandle<UtilityValueWithOption> valueBufferType;
        private ComponentLookup<DebugEntity> allDebug;

        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            this.query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<UtilityBrain>()
                .WithAll<UtilityBrain.ShouldExecute>()
                .Build(ref state);

            this.brainType = state.GetComponentTypeHandle<UtilityBrain>();
            this.shouldExecuteType = state.GetComponentTypeHandle<UtilityBrain.ShouldExecute>();
            this.valueBufferType = state.GetBufferTypeHandle<UtilityValueWithOption>(true);
            this.allDebug = state.GetComponentLookup<DebugEntity>(true);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state) {
            this.brainType.Update(ref state);
            this.shouldExecuteType.Update(ref state);
            this.valueBufferType.Update(ref state);
            this.allDebug.Update(ref state);

            ResolveBestOptionJob resolveBestOptionJob = new() {
                brainType = this.brainType,
                shouldExecuteType = this.shouldExecuteType,
                valueBufferType = this.valueBufferType,
                allDebug = this.allDebug
            };
            state.Dependency = resolveBestOptionJob.ScheduleParallel(this.query, state.Dependency);
        }
        
        [BurstCompile]
        private struct ResolveBestOptionJob : IJobChunk {
            public ComponentTypeHandle<UtilityBrain> brainType;
            public ComponentTypeHandle<UtilityBrain.ShouldExecute> shouldExecuteType;
            
            [ReadOnly]
            public BufferTypeHandle<UtilityValueWithOption> valueBufferType;

            [ReadOnly]
            public ComponentLookup<DebugEntity> allDebug;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<UtilityBrain> brains = chunk.GetNativeArray(ref this.brainType);
                BufferAccessor<UtilityValueWithOption> valuesList = chunk.GetBufferAccessor(ref this.valueBufferType);

                ChunkEntityEnumerator enumerator = new(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i)) {
                    UtilityBrain brain = brains[i];

                    if (this.allDebug[brain.agentEntity].enabled) {
                        int breakpoint = 0;
                        ++breakpoint;
                    }

                    DynamicBuffer<UtilityValueWithOption> values = valuesList[i];
                    brain.currentBestOption = ResolveBestOption(values);
                    
                    // Modify
                    brains[i] = brain;
                }
                
                // We also reset ShouldExecute here as the best option is already resolved
                chunk.SetComponentEnabledForAll(ref this.shouldExecuteType, false);
            }

            // Note here that we don't need to sort the values if we just want the best option
            // We can just traverse them and compare like trying to resolve the max value
            private static ValueTypeOption<Entity> ResolveBestOption(in DynamicBuffer<UtilityValueWithOption> values) {
                ValueTypeOption<Entity> bestOption = ValueTypeOption<Entity>.None;
                int bestRank = int.MinValue; // Rank of the best option
                float bestWeight = float.MinValue; // Weight of the best option 
                
                for (int i = 0; i < values.Length; ++i) {
                    UtilityValueWithOption current = values[i];
                    UtilityValue currentValue = current.value;
                    if (currentValue.multiplier.IsZero()) {
                        // Skip options that has zero multiplier
                        // It means that they are not to be selected
                        continue;
                    }
                    
                    if (IsBetterOption(current, bestRank, bestWeight)) {
                        // Found a better option
                        bestRank = currentValue.rank;
                        bestWeight = currentValue.Weight;
                        bestOption = ValueTypeOption<Entity>.Some(current.optionEntity);
                    }
                }
                
                return bestOption;
            }

            private static bool IsBetterOption(in UtilityValueWithOption utilValue, int bestRank,
                float bestWeight) {
                if (utilValue.value.rank > bestRank) {
                    // We have found a new better option
                    return true;
                }
                    
                if (utilValue.value.rank == bestRank) {
                    // Equal rank. Let's check weight instead.
                    return utilValue.value.Weight > bestWeight;
                }

                return false;
            }
        }
    }
}