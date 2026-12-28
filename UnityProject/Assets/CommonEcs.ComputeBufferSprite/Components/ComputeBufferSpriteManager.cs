using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace CommonEcs {
    public readonly struct ComputeBufferSpriteManager : ISharedComponentData, IEquatable<ComputeBufferSpriteManager> {
        private readonly UnityObjectRef<ComputeBufferSpriteManagerData> data;

        public ComputeBufferSpriteManager(Material material, NativeArray<float4> uvValues, int initialCapacity) {
            ComputeBufferSpriteManagerData instance = ScriptableObject.CreateInstance<ComputeBufferSpriteManagerData>();
            instance.Init(material, uvValues, initialCapacity);
            this.data = instance;
        }

        public void Dispose() {
            ComputeBufferSpriteManagerData instance = this.data.Value;
            
            // Already destroyed if this is null
            if (instance) {
                instance.Dispose();
            }
        }

        public void AddUvIndicesBuffer(string shaderPropertyId) {
            this.data.Value.AddUvIndicesBuffer(shaderPropertyId);
        }

        /// <summary>
        /// Adds a sprite. Returns the manager index of the sprite after adding.
        /// </summary>
        /// <param name="sprite"></param>
        /// <param name="position"></param>
        /// <param name="rotation"></param>
        /// <param name="scale"></param>
        public int Add(ref ComputeBufferSprite sprite, float3 position, quaternion rotation, float scale) {
            return this.data.Value.Add(ref sprite, position, rotation, scale);
        }

        public int OccupiedCount => this.data.Value.occupiedCount;

        /// <summary>
        /// Sets the uvIndex of the sprite.
        /// </summary>
        /// <param name="sprite"></param>
        /// <param name="managerIndex"></param>
        /// <param name="uvBufferIndex">Which UV buffer is it. Is it the first or the second?</param>
        /// <param name="value"></param>
        public void SetUvIndex(int managerIndex, int uvBufferIndex, int value) {
            this.data.Value.SetUvIndex(managerIndex, uvBufferIndex, value);
        }

        public int UvIndicesBufferCount => this.data.Value.UvIndicesBufferCount;

        public NativeArray<int> GetUvBufferIndices(int uvBufferIndex) {
            return this.data.Value.GetUvBufferIndices(uvBufferIndex);
        }

        public void Draw(Bounds bounds) {
            this.data.Value.Draw(bounds);
        }

        /// <summary>
        /// Each sprite has three consecutive values starting at managerIndex * 3:
        /// translation and scale, rotation, then color
        /// </summary>
        public NativeArray<float4> Float4Values => this.data.Value.float4Values;
        
        /// <summary>
        /// The size is at managerIndex * 2 and the pivot is at (managerIndex * 2) + 1
        /// </summary>
        public NativeArray<float2> SizesAndPivots => this.data.Value.sizesAndPivots;
        
        /// <summary>
        /// Each index has three consecutive values starting at index * 3:
        /// sorted index, active (1 or 0), then layer order
        /// </summary>
        public NativeArray<int> IntValues => this.data.Value.intValues;

        public void Remove(int managerIndex) {
            this.data.Value.Remove(managerIndex);
        }

        public bool Equals(ComputeBufferSpriteManager other) {
            return this.data.Equals(other.data);
        }

        public override bool Equals(object obj) {
            return obj is ComputeBufferSpriteManager other && Equals(other);
        }

        public override int GetHashCode() {
            return this.data.GetHashCode();
        }
    }
}