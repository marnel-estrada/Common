using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace CommonEcs {
    // This is in the same group as DurationTimerSystem so that the timers are already updated when this runs
    [UpdateAfter(typeof(DurationTimerSystem))]
    [UpdateInGroup(typeof(ScalableTimeSystemGroup))]
    public partial class MoveByDurationSystem : JobSystemBase {
        private EntityQuery query;

        protected override void OnCreate() {
            this.query = GetEntityQuery(typeof(LocalTransform), ComponentType.ReadOnly<Move>(), 
                ComponentType.ReadOnly<DurationTimer>(), ComponentType.ReadOnly<Active>());
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps) {
            MoveJob job = new() {
                transformType = GetComponentTypeHandle<LocalTransform>(),
                moveType = GetComponentTypeHandle<Move>(true),
                timerType = GetComponentTypeHandle<DurationTimer>(true)
            };
            
            return job.ScheduleParallel(this.query, inputDeps);
        }

        [BurstCompile]
        private struct MoveJob : IJobChunk {
            public ComponentTypeHandle<LocalTransform> transformType;
            
            [ReadOnly]
            public ComponentTypeHandle<Move> moveType;
            
            [ReadOnly]
            public ComponentTypeHandle<DurationTimer> timerType;
            
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref this.transformType);
                NativeArray<Move> moves = chunk.GetNativeArray(ref this.moveType);
                NativeArray<DurationTimer> timers = chunk.GetNativeArray(ref this.timerType);

                ChunkEntityEnumerator enumerator = new(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i)) {
                    Move move = moves[i];
                    float3 newPosition = math.lerp(move.positionFrom, move.positionTo, timers[i].Ratio);
                    transforms[i] = transforms[i].WithPosition(newPosition); // Modify
                }
            }
        }
    }
}