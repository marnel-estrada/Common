using System;

using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

using UnityEngine;

using Common;

namespace CommonEcs {
    public readonly struct SpriteManager : ISharedComponentData, IEquatable<SpriteManager> {
        private readonly UnityObjectRef<SpriteManagerData> data;
        
        private readonly int id;
        private static readonly IdGenerator ID_GENERATOR = new(1);

        /// <summary>
        /// Initializes the sprite manager
        /// </summary>
        /// <param name="allocationCount"></param>
        public SpriteManager(int allocationCount) {
            SpriteManagerData instance = ScriptableObject.CreateInstance<SpriteManagerData>();
            instance.Init(allocationCount);
            this.data = instance;
            this.id = ID_GENERATOR.Generate();
        }

        /// <summary>
        /// Updates the mesh
        /// </summary>
        public void UpdateMesh() {
            this.data.Value.UpdateMesh();
        }

        public bool MeshChanged => this.data.Value.MeshChanged;

        /// <summary>
        /// Adds the specified sprite into the manager (into the big mesh)
        /// </summary>
        /// <param name="sprite"></param>
        /// <param name="matrix"></param>
        public void Add(ref Sprite sprite, float4x4 matrix) {
            this.data.Value.Add(ref sprite, matrix);
        }

        /// <summary>
        /// Removes the specified sprite from the manager
        /// </summary>
        /// <param name="sprite"></param>
        public void Remove(Sprite sprite) {
            this.data.Value.Remove(sprite);
        }

        /// <summary>
        /// Removes the sprite with the specified manager index
        /// </summary>
        /// <param name="managerIndex"></param>
        public void Remove(int managerIndex) {
            this.data.Value.Remove(managerIndex);
        }

        /// <summary>
        /// Sets the material for the whole mesh
        /// </summary>
        /// <param name="material"></param>
        public void SetMaterial(Material material) {
            SpriteManagerData instance = this.data.Value;
            instance.material = material;
            
            // We set these flags to true so it will be rendered in SpriteManagerRenderer
            instance.verticesChanged = true;
            instance.renderOrderChanged = true;
            instance.uvChanged = true;
            instance.colorsChanged = true;
        }

        public Mesh Mesh => this.data.Value.mesh;

        public Material Material => this.data.Value.material;

        public NativeArray<Vector3> NativeVertices => this.data.Value.nativeVertices;

        public NativeArray<int> NativeTriangles => this.data.Value.nativeTriangles;

        public NativeArray<Vector2> NativeUv => this.data.Value.nativeUv;

        public NativeArray<Vector2> NativeUv2 => this.data.Value.nativeUv2;

        public NativeArray<Color> NativeColors => this.data.Value.nativeColors;

        public int Layer {
            get => this.data.Value.layer;
            set => this.data.Value.layer = value;
        }

        public int SortingLayer {
            get => this.data.Value.sortingLayer;
            set => this.data.Value.sortingLayer = value;
        }
        
        public int SortingLayerId {
            get => this.data.Value.sortingLayerId;
            set => this.data.Value.sortingLayerId = value;
        }

        public bool VerticesChanged {
            get => this.data.Value.verticesChanged;
            set => this.data.Value.verticesChanged = value;
        }

        public bool RenderOrderChanged {
            get => this.data.Value.renderOrderChanged;
            set => this.data.Value.renderOrderChanged = value;
        }

        public bool UvChanged {
            get => this.data.Value.uvChanged;
            set => this.data.Value.uvChanged = value;
        }

        public bool ColorsChanged {
            get => this.data.Value.colorsChanged;
            set => this.data.Value.colorsChanged = value;
        }

        /// <summary>
        /// Returns the number of sprites added in this manager
        /// </summary>
        public int Count => this.data.Value.spriteCount;

        /// <summary>
        /// The unique id of this manager. Used to build a boxing-free <see cref="SpriteManagerId"/>
        /// filter (see SortRenderOrderSystem).
        /// </summary>
        public int Id => this.id;

        /// <summary>
        /// Sets whether or not to always update mesh
        /// This is used in cases where the sprite manager is used for non static sprites
        /// In this case, there's no use trying to determine when to update mesh
        /// Note that identifying a changed SpriteManager is accomplished by creating a
        /// new entity with a Changed tag component.
        /// </summary>
        public bool AlwaysUpdateMesh {
            get => this.data.Value.alwaysUpdateMesh;
            set => this.data.Value.alwaysUpdateMesh = value;
        }

        public bool UseMeshRenderer {
            get => this.data.Value.useMeshRenderer;
            set => this.data.Value.useMeshRenderer = value;
        }
        
        public bool HasAvailableSpace => this.data.Value.HasAvailableSpace;

        public Entity Owner {
            get => this.data.Value.owner;
            set {
                SpriteManagerData instance = this.data.Value;
                
                // Prevent overwriting of owner entity
                Assertion.IsTrue(instance.owner == Entity.Null);
                instance.owner = value;
                Assertion.IsTrue(instance.owner != Entity.Null);
            }
        }

        public Entity SpriteLayerEntity {
            get => this.data.Value.spriteLayerEntity;
            set => this.data.Value.spriteLayerEntity = value;
        }

        public string Name {
            get => this.data.Value.name;
            set => this.data.Value.name = value;
        }

        public bool Enabled {
            get => this.data.Value.enabled;
            set => this.data.Value.enabled = value;
        }

        public void ResetFlags() {
            this.data.Value.ResetFlags();
        }

        // Note that this is also used on the default value, which has no data
        public bool Prepared {
            get {
                SpriteManagerData instance = this.data.Value;
                return instance && instance.owner != Entity.Null;
            }
        }

        public bool HasInternalInstance => this.data.Value;

        /// <summary>
        /// Disposes the SpriteManager
        /// </summary>
        public void Dispose() {
            SpriteManagerData instance = this.data.Value;
            
            // Already destroyed if this is null
            if (instance) {
                instance.Dispose();
            }
        }

        public bool Equals(SpriteManager other) {
            return this.id == other.id;
        }

        public override bool Equals(object obj) {
            if (ReferenceEquals(null, obj)) {
                return false;
            }

            return obj is SpriteManager other && Equals(other);
        }

        public override int GetHashCode() {
            return this.id;
        }

        public static bool operator ==(SpriteManager left, SpriteManager right) {
            return left.Equals(right);
        }

        public static bool operator !=(SpriteManager left, SpriteManager right) {
            return !left.Equals(right);
        }
    }
}