using Common;

using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

using UnityEngine;

namespace CommonEcs {
    // SpriteManager only references this object through UnityObjectRef. This is so that SpriteManager can be
    // an unmanaged shared component and its values can be modified without setting the shared component again.
    internal sealed class SpriteManagerData : ScriptableObject {
        // The entity that where the SpriteManager component is attached
        public Entity owner;

        public Entity spriteLayerEntity;

        public Mesh mesh;
        public Material material;
        public int buffer;

        // We maintain an array and a native one so we don't need to use ToArray() which throws garbage
        // We copy into the normal array instead
        public NativeArray<Vector3> nativeVertices;
        public NativeArray<int> nativeTriangles;
        public NativeArray<Vector2> nativeUv;
        public NativeArray<Vector2> nativeUv2;
        public NativeArray<Color> nativeColors;

        // This is the amount of sprites to expand whenever the current capacity is reached
        public int allocationCount;

        private int capacity;
        public int spriteCount;

        public int layer;

        // We're only managing the removed manager indices here instead of the whole Sprite values
        private readonly SimpleList<int> inactiveList = new(100);

        // Note that this is the layer value and not the ID
        public int sortingLayer;

        // This is the ID
        public int sortingLayerId;

        // Default to true so the values are copied on the first time
        public bool verticesChanged = true;
        public bool renderOrderChanged = true;
        public bool uvChanged = true;
        public bool colorsChanged = true;

        public bool vertexCountChanged = true;

        public bool alwaysUpdateMesh;
        public bool useMeshRenderer;

        public bool enabled = true; // Enabled by default

        private bool isDisposed;

        /// <summary>
        /// Initializes the sprite manager
        /// </summary>
        /// <param name="allocationCount"></param>
        public void Init(int allocationCount) {
            // Prevents the instance from being destroyed on scene change or by Resources.UnloadUnusedAssets().
            // This means that it only gets destroyed in Dispose().
            this.hideFlags = HideFlags.HideAndDontSave;
            
            InitVariables(allocationCount);

            // We add a dummy sprite that has zero width and height so we just prevent the artifacting
            AddInvisibleSprite();
        }

        private void InitVariables(int allocationCount) {
            this.allocationCount = allocationCount;
            this.capacity = allocationCount;

            // We multiply by 4 because each sprite has 4 vertices
            int vertexCount = this.capacity * 4;
            this.nativeVertices = new NativeArray<Vector3>(vertexCount, Allocator.Persistent);

            this.nativeUv = new NativeArray<Vector2>(vertexCount, Allocator.Persistent);

            this.nativeUv2 = new NativeArray<Vector2>(vertexCount, Allocator.Persistent);

            this.nativeColors = new NativeArray<Color>(vertexCount, Allocator.Persistent);

            // Multiply by 6 because there are 6 indeces per quad (2 triangles)
            int trianglesLength = this.capacity * 6;
            this.nativeTriangles = new NativeArray<int>(trianglesLength, Allocator.Persistent);

            this.mesh = new Mesh();
            this.mesh.hideFlags = HideFlags.HideAndDontSave;

            this.spriteCount = 0;
        }

        /// <summary>
        /// Releases all data then destroys this instance. It can't be used after this.
        /// </summary>
        public void Dispose() {
            if (this.isDisposed) {
                return;
            }
            this.isDisposed = true;
            
            this.nativeVertices.Dispose();
            this.nativeTriangles.Dispose();
            this.nativeUv.Dispose();
            this.nativeUv2.Dispose();
            this.nativeColors.Dispose();
            
            // We use DestroyImmediate() since worlds can be disposed outside of play mode, where Destroy()
            // is not allowed. This is safe as these are never assets.
            DestroyImmediate(this.mesh);
            DestroyImmediate(this);
        }

        private void AddInvisibleSprite() {
            EntityManager entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity spriteEntity = entityManager.CreateEntity();
            
            Sprite sprite = new Sprite();
            sprite.Init(this.owner, 0, 0, new float2(0.5f, 0.5f));
            sprite.SetUv(new float2(0, 0), new float2(0, 0));
            sprite.SetColor(new Color(0, 0, 0, 0)); // Black transparent
            entityManager.AddComponentData(spriteEntity, sprite);

            // Set as static so it will not be transformed
            entityManager.AddComponentData(spriteEntity, new Static());

            // Note here that we don't need to call Add()
            // We just let AddSpriteToManagerSystem do the adding.
        }

        /// <summary>
        /// Updates the mesh
        /// </summary>
        public void UpdateMesh() {
            // We clear only when vertex count changed
            if (this.vertexCountChanged) {
                this.mesh.Clear();
            }

            bool forceUpdate = this.vertexCountChanged || this.alwaysUpdateMesh;

            // Set array values only if any of the values changed
            // We don't use NativeArray.ToArray() since it throws garbage. We just copy instead.
            if (forceUpdate || this.verticesChanged) {
                this.mesh.SetVertices(this.nativeVertices);
                this.mesh.RecalculateBounds();
            }

            if (forceUpdate || this.renderOrderChanged) {
                this.mesh.SetIndices(this.nativeTriangles, MeshTopology.Triangles, 0);
            }

            if (forceUpdate || this.uvChanged) {
                this.mesh.SetUVs(0, this.nativeUv);
                this.mesh.SetUVs(1, this.nativeUv2);
            }

            if (forceUpdate || this.colorsChanged) {
                this.mesh.SetColors(this.nativeColors);
            }

            // Resetting of flags is done in ResetSpriteManagerFlagsSystem
            // We did it this way because another system might need to use the flags
            // like for example, the system that would set the mesh to MeshRenderers
        }

        public bool MeshChanged =>
            this.vertexCountChanged || this.alwaysUpdateMesh || this.verticesChanged ||
            this.renderOrderChanged || this.uvChanged || this.colorsChanged;

        public void ResetFlags() {
            this.verticesChanged = false;
            this.renderOrderChanged = false;
            this.uvChanged = false;
            this.colorsChanged = false;
            this.vertexCountChanged = false;
        }

        // Mesh has a limit of 65535 vertices
        // Divided by 4, we get 16,383
        // Note that we're adding an invisible sprite to fix the artifact when adding new ones
        // Thus we minus one.
        private const int MAX_SPRITE_COUNT = 16382;

        /// <summary>
        /// Adds the specified sprite into the manager (into the big mesh)
        /// </summary>
        /// <param name="sprite"></param>
        /// <param name="matrix"></param>
        public void Add(ref Sprite sprite, float4x4 matrix) {
            Assertion.IsTrue(this.owner == sprite.spriteManagerEntity);
            
            // Check if there are inactive Sprites and use those instances first
            if (this.inactiveList.Count > 0) {
                AddByReusingInactive(ref sprite, matrix);
                return;
            }

            // Should not exceed the max sprite count
            Assertion.IsTrue(this.HasAvailableSpace);

            while (this.spriteCount >= this.capacity) {
                // We're out of space
                // We expand the arrays
                Expand();
            }

            sprite.managerIndex = this.spriteCount;
            InternalAdd(ref sprite, ref matrix);
        }

        public bool HasAvailableSpace => this.spriteCount + 1 <= MAX_SPRITE_COUNT;

        // Adds a new sprite by reusing an existing sprite
        private void AddByReusingInactive(ref Sprite newSprite, float4x4 matrix) {
            Assertion.IsTrue(this.inactiveList.Count > 0);

            // We really only need the manager index from the removed sprites
            int lastIndex = this.inactiveList.Count - 1;
            int reusedIndex = this.inactiveList[lastIndex];
            this.inactiveList.RemoveAt(lastIndex);
            newSprite.managerIndex = reusedIndex;
            InternalAdd(ref newSprite, ref matrix);
        }

        private void InternalAdd(ref Sprite sprite, ref float4x4 matrix) {
            int index1 = sprite.managerIndex * 4;
            int index2 = index1 + 1;
            int index3 = index2 + 1;
            int index4 = index3 + 1;

            // Set the indeces
            sprite.index1 = index1;
            sprite.index2 = index2;
            sprite.index3 = index3;
            sprite.index4 = index4;

            // Transform vertices
            sprite.Transform(ref matrix);
            this.nativeVertices[sprite.index1] = sprite.transformedV1;
            this.nativeVertices[sprite.index2] = sprite.transformedV2;
            this.nativeVertices[sprite.index3] = sprite.transformedV3;
            this.nativeVertices[sprite.index4] = sprite.transformedV4;

            // Set the colors
            this.nativeColors[index1] = sprite.color;
            this.nativeColors[index2] = sprite.color;
            this.nativeColors[index3] = sprite.color;
            this.nativeColors[index4] = sprite.color;

            // Set the UVs
            this.nativeUv[index1] = sprite.uv_1;
            this.nativeUv[index2] = sprite.uv_2;
            this.nativeUv[index3] = sprite.uv_3;
            this.nativeUv[index4] = sprite.uv_4;

            // Set UV2
            this.nativeUv2[index1] = sprite.uv2_1;
            this.nativeUv2[index2] = sprite.uv2_2;
            this.nativeUv2[index3] = sprite.uv2_3;
            this.nativeUv2[index4] = sprite.uv2_4;

            // Set the triangle indices
            int triangle1 = sprite.managerIndex * 6;
            int triangle2 = triangle1 + 1;
            int triangle3 = triangle2 + 1;
            int triangle4 = triangle3 + 1;
            int triangle5 = triangle4 + 1;
            int triangle6 = triangle5 + 1;

            // Lower left triangle
            this.nativeTriangles[triangle1] = index1;
            this.nativeTriangles[triangle2] = index3;
            this.nativeTriangles[triangle3] = index2;

            // Upper right triangle
            this.nativeTriangles[triangle4] = index3;
            this.nativeTriangles[triangle5] = index4;
            this.nativeTriangles[triangle6] = index2;

            sprite.Active = true;

            sprite.VerticesChanged = true;
            sprite.RenderOrderChanged = true;
            sprite.UvChanged = true;
            sprite.ColorChanged = true;

            ++this.spriteCount;

            // Set these to true so that the new array values will be copied
            this.vertexCountChanged = true;
            this.verticesChanged = true;
            this.renderOrderChanged = true;
            this.uvChanged = true;
            this.colorsChanged = true;
        }

        /// <summary>
        /// Removes the specified sprite
        /// </summary>
        /// <param name="sprite"></param>
        public void Remove(Sprite sprite) {
            Assertion.IsTrue(this.owner == sprite.spriteManagerEntity);

            // We don't really remove. We just keep it in a temporary list of inactive sprite
            // When a sprite is added, we check if there are sprites in inactive list and we use that instead
            sprite.Active = false;
            Remove(sprite.managerIndex);
        }

        /// <summary>
        /// Removes the sprite with the specified managerIndex
        /// </summary>
        /// <param name="managerIndex"></param>
        public void Remove(int managerIndex) {
            // The inactive list should not have this index yet
            Assertion.IsTrue(!this.inactiveList.Contains(managerIndex), managerIndex.ToString());

            int index1 = managerIndex * 4;
            int index2 = index1 + 1;
            int index3 = index2 + 1;
            int index4 = index3 + 1;

            // Set vertices to zero so no quad is transformed
            this.nativeVertices[index1] = VectorUtils.ZERO;
            this.nativeVertices[index2] = VectorUtils.ZERO;
            this.nativeVertices[index3] = VectorUtils.ZERO;
            this.nativeVertices[index4] = VectorUtils.ZERO;

            this.verticesChanged = true;
            this.vertexCountChanged = true;

            this.inactiveList.Add(managerIndex);

            --this.spriteCount;
        }

        private void Expand() {
            this.capacity += this.allocationCount;

            // We multiply by 4 because each sprite has 4 vertices
            int vertexCount = this.capacity * 4;

            // Copy existing to the new one
            NativeArray<Vector3> newVertices = this.nativeVertices.CopyAndExpand(vertexCount);
            this.nativeVertices.Dispose();
            this.nativeVertices = newVertices;

            // We wrap in a block so we don't do a mistake of assigning the wrong NativeArray
            // for a certain UV
            {
                NativeArray<Vector2> newUv = this.nativeUv.CopyAndExpand(vertexCount);
                this.nativeUv.Dispose();
                this.nativeUv = newUv;
            }

            {
                NativeArray<Vector2> newUv2 = this.nativeUv2.CopyAndExpand(vertexCount);
                this.nativeUv2.Dispose();
                this.nativeUv2 = newUv2;
            }

            NativeArray<Color> newColors = this.nativeColors.CopyAndExpand(vertexCount);
            this.nativeColors.Dispose();
            this.nativeColors = newColors;

            // Multiply by 6 because there are 6 indices per quad (2 triangles)
            NativeArray<int> newTriangles = this.nativeTriangles.CopyAndExpand(this.capacity * 6);
            this.nativeTriangles.Dispose();
            this.nativeTriangles = newTriangles;
        }
    }
}
