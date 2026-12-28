using System.Collections.Generic;

using Unity.Collections;
using Unity.Entities;

namespace CommonEcs {
    /// <summary>
    /// A utility class that aids in SharedComponent chunk iteration
    /// </summary>
    public class SharedComponentQuery<T> where T : unmanaged, ISharedComponentData {
        private readonly ComponentSystemBase system;
        private EntityManager entityManager;
    
        [ReadOnly]
        private SharedComponentTypeHandle<T> sharedComponentType;
    
        private readonly List<T> sharedComponents = new();
        private readonly List<int> indices = new();
    
        public SharedComponentQuery(ComponentSystemBase system, EntityManager entityManager) {
            this.system = system;
            this.entityManager = entityManager;
        }
    
        /// <summary>
        /// Common update routines
        /// </summary>
        public void Update() {
            this.sharedComponentType = this.system.GetSharedComponentTypeHandle<T>();
            
            this.sharedComponents.Clear();
            this.indices.Clear();
            this.entityManager.GetAllUniqueSharedComponents(out NativeList<T> uniqueComponents, 
                out NativeList<int> uniqueIndices, Allocator.Temp);
            
            // We copy to lists since the temporary containers are only valid for the current frame
            for (int i = 0; i < uniqueComponents.Length; i++) {
                this.sharedComponents.Add(uniqueComponents[i]);
                this.indices.Add(uniqueIndices[i]);
            }
        }
    
        /// <summary>
        /// Returns the shared component for the specified ArchetypeChunk
        /// There should only be one
        /// </summary>
        /// <param name="chunk"></param>
        /// <returns></returns>
        public T GetSharedComponent(ref ArchetypeChunk chunk) {
            return chunk.GetSharedComponent(this.sharedComponentType);
        }
        
        public IReadOnlyList<T> SharedComponents => this.sharedComponents;

        public IReadOnlyList<int> Indices => this.indices;
    }
}
