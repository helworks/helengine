using helengine;

namespace helengine.core.tests {
    /// <summary>Exercises matrix-only reads so legacy decomposed-cache state cannot hide stale affine transforms.</summary>
    public sealed class EntityWorldMatrixCacheTests {
        /// <summary>Checks planar, reflected and tilted local transforms against the full matrix products.</summary>
        [Fact]
        public void LocalMatrix_MatchesScaleRotationTranslationProducts() {
            using Core core = CreateCore();
            Entity entity = new Entity(core);
            for (int step = -64; step <= 64; step++) {
                float angle = step * 0.077f;
                float3 position = new float3(step * -0.5f, 43.125f + step, step % 7);
                float3 scale = new float3(step / 13f, 2f - step / 8f, step % 3);
                float4 orientation = new float4(0f, 0f, MathF.Sin(angle), MathF.Cos(angle));
                if (step % 5 == 0) {
                    orientation = new float4(0.125f, -0.25f, 0.75f, -0.5f);
                }
                entity.LocalPosition = position;
                entity.LocalScale = scale;
                entity.LocalOrientation = orientation;
                float4x4.CreateScale(scale.X, scale.Y, scale.Z, out float4x4 size);
                float4x4.CreateFromQuaternion(ref orientation, out float4x4 rotation);
                float4x4.CreateTranslation(ref position, out float4x4 translation);
                float4x4.Multiply(ref size, ref rotation, out float4x4 scaled);
                float4x4.Multiply(ref scaled, ref translation, out float4x4 expected);
                Assert.Equal(expected, entity.LocalTransformMatrix);
                Assert.Equal(expected, entity.WorldTransformMatrix);
            }
        }

        /// <summary>Checks parent changes across identity, scale, translation, reflection and inherited rotation.</summary>
        [Fact]
        public void PlanarChild_ComposesActualParentAfterEveryChange() {
            using Core core = CreateCore();
            Entity root = new Entity(core);
            Entity parent = new Entity(core);
            Entity child = new Entity(core) {
                LocalPosition = new float3(-13.25f, 8.5f, 4f),
                LocalScale = new float3(-2.5f, 0.25f, 1f),
                LocalOrientation = new float4(0f, 0f, 0.6f, 0.8f)
            };
            root.InitChildren();
            parent.InitChildren();
            root.AddChild(parent);
            parent.AddChild(child);
            for (int step = 0; step < 48; step++) {
                parent.LocalPosition = step % 4 == 1 ? new float3(1f, -3f, 7f) : new float3(0f, 0f, 0f);
                parent.LocalScale = step % 4 == 2 ? new float3(-1.5f, 3f, 1f) : new float3(1f, 1f, 1f);
                root.LocalOrientation = step % 4 == 3 ? new float4(0f, 0f, 0.8f, 0.6f) : new float4(0f, 0f, 0f, 1f);
                child.LocalPosition = new float3(step - 17.5f, 8.5f, 4f);
                float4x4 local = child.LocalTransformMatrix;
                float4x4 world = parent.WorldTransformMatrix;
                float4x4.Multiply(ref local, ref world, out float4x4 expected);
                Assert.Equal(expected, child.WorldTransformMatrix);
                float4 orientation = child.LocalOrientation;
                float4 rotation = parent.Orientation;
                float4.Concatenate(ref orientation, ref rotation, out float4 expectedRotation);
                Assert.Equal(expectedRotation, child.Orientation);
                float3 position = child.LocalPosition;
                float3 scale = parent.Scale;
                float3 scaled = new float3(position.X * scale.X, position.Y * scale.Y, position.Z * scale.Z);
                float3 rotated = float4.RotateVector(scaled, rotation);
                float3 expectedPosition = new float3(rotated.X + parent.Position.X,
                    rotated.Y + parent.Position.Y, rotated.Z + parent.Position.Z);
                Assert.Equal(expectedPosition, child.Position);
            }
        }

        /// <summary>Checks that both public and local transform setters refresh a descendant previously read only as a matrix.</summary>
        /// <param name="setter">Transform setter used after warming the matrix cache.</param>
        [Theory]
        [InlineData(0)] [InlineData(1)] [InlineData(2)]
        [InlineData(3)] [InlineData(4)] [InlineData(5)]
        public void MatrixOnlyRead_AncestorTransformChanges_RefreshesDescendant(int setter) {
            using Core core = CreateCore();
            Entity parent = new Entity(core);
            parent.InitChildren();
            Entity child = new Entity(core) { LocalPosition = new float3(3f, 4f, 0f) };
            parent.AddChild(child);
            float4x4 before = child.WorldTransformMatrix;
            float4 rotation = new float4(0f, 0f, (float)Math.Sqrt(.5d), (float)Math.Sqrt(.5d));
            if (setter == 0) {
                parent.Position = new float3(10f, 20f, 0f);
            } else if (setter == 1) {
                parent.LocalPosition = new float3(10f, 20f, 0f);
            } else if (setter == 2) {
                parent.Scale = new float3(2f, 3f, 1f);
            } else if (setter == 3) {
                parent.LocalScale = new float3(2f, 3f, 1f);
            } else if (setter == 4) {
                parent.Orientation = rotation;
            } else {
                parent.LocalOrientation = rotation;
            }
            float4x4 after = child.WorldTransformMatrix;
            if (setter < 2) {
                Assert.Equal((double)(13f),(double)(after.M41), 4);
                Assert.Equal((double)(24f),(double)(after.M42), 4);
            } else if (setter < 4) {
                Assert.Equal((double)(6f),(double)(after.M41), 4);
                Assert.Equal((double)(12f),(double)(after.M42), 4);
            } else {
                Assert.Equal((double)(-4f),(double)(after.M41), 4);
                Assert.Equal((double)(3f),(double)(after.M42), 4);
            }
            Assert.NotEqual(before.M41, after.M41);
        }

        /// <summary>Checks subtree invalidation when a matrix-warmed child is detached and reattached under another parent.</summary>
        [Fact]
        public void MatrixOnlyRead_Reparenting_RefreshesEntireSubtree() {
            using Core core = CreateCore();
            Entity first = new Entity(core) { LocalPosition = new float3(10f, 0f, 0f) };
            Entity second = new Entity(core) { LocalPosition = new float3(100f, 0f, 0f) };
            Entity child = new Entity(core) { LocalPosition = new float3(5f, 0f, 0f) };
            Entity leaf = new Entity(core) { LocalPosition = new float3(2f, 0f, 0f) };
            first.InitChildren(); second.InitChildren(); child.InitChildren();
            first.AddChild(child); child.AddChild(leaf);
            Assert.Equal(17f, leaf.WorldTransformMatrix.M41);
            first.RemoveChild(child);
            Assert.Equal(7f, leaf.WorldTransformMatrix.M41);
            second.AddChild(child);
            Assert.Equal(107f, leaf.WorldTransformMatrix.M41);
            second.LocalPosition = new float3(200f, 0f, 0f);
            Assert.Equal(207f, leaf.WorldTransformMatrix.M41);
        }

        /// <summary>Initializes the headless runtime required by entity hierarchy lifecycle.</summary>
        /// <returns>Core owning the test entities.</returns>
        static Core CreateCore() {
            Core core = new Core(new CoreInitializationOptions {
                ContentStreamSource = new HostFileSystemContentStreamSource(AppContext.BaseDirectory)
            });
            core.Initialize(null, null, null, new PlatformInfo("test", "test-version"));
            return core;
        }
    }
}
