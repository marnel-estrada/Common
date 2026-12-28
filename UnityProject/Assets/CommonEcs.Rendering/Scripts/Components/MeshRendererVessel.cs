using System;

using Common;

using Unity.Entities;

using UnityEngine;

namespace CommonEcs {
    /// <summary>
    /// A shared component that holds a GameObject that has a MeshRenderer
    /// </summary>
    public struct MeshRendererVessel : ISharedComponentData, IEquatable<MeshRendererVessel> {
        private readonly Entity spriteLayerEntity; // the layer that owns this vessel
        private readonly UnityObjectRef<GameObject> gameObject;
        private readonly UnityObjectRef<MeshFilter> meshFilter;
        private readonly UnityObjectRef<MeshRenderer> meshRenderer;
        
        private readonly int id;
        private static readonly IdGenerator GENERATOR = new IdGenerator(1);

        public MeshRendererVessel(Entity spriteLayerEntity, string name, Material material, int layer, int sortingLayerId, int sortingOrder) {
            this.id = GENERATOR.Generate();
            this.spriteLayerEntity = spriteLayerEntity;
            
            GameObject vesselObject = new($"MeshRendererVessel.{name}.{this.id}");
            vesselObject.layer = layer;
            this.gameObject = vesselObject;
            
            this.meshFilter = vesselObject.AddComponent<MeshFilter>();
            
            MeshRenderer renderer = vesselObject.AddComponent<MeshRenderer>();
            renderer.material = material;
            renderer.sortingLayerID = sortingLayerId;
            renderer.sortingOrder = sortingOrder;
            this.meshRenderer = renderer;
        }
        
        public Mesh Mesh {
            get => this.meshFilter.Value.mesh;

            set => this.meshFilter.Value.mesh = value;
        }

        public Entity SpriteLayerEntity => this.spriteLayerEntity;

        public Material Material {
            get => this.meshRenderer.Value.material;

            set => this.meshRenderer.Value.material = value;
        }
        
        public bool Enabled {
            get => this.gameObject.Value.activeSelf;

            set => this.gameObject.Value.SetActive(value);
        }

        public bool Equals(MeshRendererVessel other) {
            return other.id == this.id;
        }

        public override bool Equals(object obj) {
            if (ReferenceEquals(null, obj)) {
                return false;
            }

            return obj is MeshRendererVessel other && Equals(other);
        }

        public override int GetHashCode() {
            return this.id;
        }

        public static bool operator ==(MeshRendererVessel left, MeshRendererVessel right) {
            return left.Equals(right);
        }

        public static bool operator !=(MeshRendererVessel left, MeshRendererVessel right) {
            return !left.Equals(right);
        }
    }
}