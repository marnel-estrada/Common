using System.Collections.Generic;

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace CommonEcs.Goap {
    /// <summary>
    /// Stored on the GoapTextDbSystem entity. Read it with
    /// EntityManager.GetComponentData<GoapTextDb>(handle of GoapTextDbSystem).
    /// </summary>
    public struct GoapTextDb : IComponentData {
        public NativeParallelHashMap<int, FixedString64Bytes> textMap;
        public GoapTextResolver resolver;
    }

    public partial struct GoapTextDbSystem : ISystem {
        [BurstCompile]
        public void OnCreate(ref SystemState state) {
            state.EntityManager.AddComponentData(state.SystemHandle, new GoapTextDb());

            // Need not run per frame
            state.Enabled = false;
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state) {
            if (!state.EntityManager.HasComponent<GoapTextDb>(state.SystemHandle)) {
                return;
            }

            GoapTextDb textDb = state.EntityManager.GetComponentData<GoapTextDb>(state.SystemHandle);
            if (textDb.textMap.IsCreated) {
                textDb.textMap.Dispose();
            }
        }

        /// <summary>
        /// Creates the text DB in the specified world. Replaces and disposes the previous one, if any.
        /// </summary>
        public static void CreateTextDb(World world, IReadOnlyDictionary<int, FixedString64Bytes> rawTextMap) {
            SystemHandle systemHandle = world.GetOrCreateSystem<GoapTextDbSystem>();
            EntityManager entityManager = world.EntityManager;

            GoapTextDb textDb = entityManager.GetComponentData<GoapTextDb>(systemHandle);
            if (textDb.textMap.IsCreated) {
                // Don't leak the previous one
                textDb.textMap.Dispose();
            }

            NativeParallelHashMap<int, FixedString64Bytes> textMap = new(rawTextMap.Count, Allocator.Persistent);
            foreach (KeyValuePair<int, FixedString64Bytes> entry in rawTextMap) {
                textMap.Add(entry.Key, entry.Value);
            }

            entityManager.SetComponentData(systemHandle, new GoapTextDb {
                textMap = textMap,
                resolver = new GoapTextResolver(textMap)
            });
        }
    }
}
