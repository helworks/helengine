namespace helengine.core.tests.numeric {
    /// <summary>Guards expression order in the opt-in binary32 vector path and the original evaluation policy otherwise.</summary>
    public sealed class StrictFloat3Tests {
        /// <summary>Checks all storage widths keep the same component layout, including native-sized runtime builds.</summary>
        [Fact]
        public void VectorLayoutUsesThreeStoredComponents() {
            Assert.Equal(3 * RealRepresentation.StorageBits / 8, System.Runtime.InteropServices.Marshal.SizeOf<float3>());
#if HELENGINE_FLOAT3_STRICT32
            Assert.Equal(32, RealRepresentation.StorageBits);
            Assert.Equal(32, RealRepresentation.ArithmeticBits);
#endif
        }

#if HELENGINE_FLOAT3_STRICT32
        /// <summary>Dividing 5 by sqrt(70) differs by one bit from multiplying by its rounded reciprocal.</summary>
        [Fact]
        public void NormalizationDividesEveryComponent() {
            float3 normalized = float3.Normalize(new float3(6f, 5f, 3f));
            Assert.Equal(0x3f37964du, BitConverter.SingleToUInt32Bits((float)normalized.X));
            Assert.Equal(0x3f18fd41u, BitConverter.SingleToUInt32Bits((float)normalized.Y));
            Assert.Equal(0x3eb7964du, BitConverter.SingleToUInt32Bits((float)normalized.Z));
            Assert.True(float.IsNaN((float)float3.Normalize(float3.Zero).X));
        }

        /// <summary>The fourth, zero lane of the recorded dot product clears a negative zero in a collision normal.</summary>
        [Fact]
        public void DotPreservesTheReferenceZeroSignInBothOverloads() {
            float3 left = new float3(-0f);
            float3 right = float3.One;
            float3.Dot(ref left, ref right, out RealEvaluation dot);
            Assert.Equal(0u, BitConverter.SingleToUInt32Bits((float)dot));
            Assert.Equal(0u, BitConverter.SingleToUInt32Bits((float)float3.Dot(left, right)));
            Assert.Equal(-3f, (float)float3.Dot(new float3(-1f), right));
        }

        /// <summary>Checks the fused subtraction after rounding the first product and permits aliasing either operand.</summary>
        [Fact]
        public void CrossRetainsSmallRemaindersWithAliasedOutput() {
            float3 a = new float3(0f, 1.0000002f, 1.0000001f);
            float3 b = new float3(1f, 1.0000001f, 1f);
            float3 expected = float3.Cross(a, b);
            Assert.Equal(0xa8800000u, BitConverter.SingleToUInt32Bits((float)expected.X));
            Assert.Equal(1.0000001f, (float)expected.Y);
            Assert.Equal(-1.0000002f, (float)expected.Z);
            float3 copy = a;
            float3.Cross(ref copy, ref b, out copy);
            Assert.Equal(expected, copy);
            float3.Cross(ref a, ref b, out b);
            Assert.Equal(expected, b);
        }

        /// <summary>Verifies cancellation at the endpoint, fused interpolation and extrapolation without clamping.</summary>
        [Fact]
        public void LerpUsesWeightedEndpointsAndOneFusedAdd() {
            float3 start = new float3(33554432f, 1.0000001f, 10f);
            float3 end = new float3(1f, 8388610f, 12f);
            Assert.Equal(start, float3.Lerp(start, end, 0f));
            Assert.Equal(end, float3.Lerp(start, end, 1f));
            Assert.Equal(0x28800000u, BitConverter.SingleToUInt32Bits((float)float3.Lerp(start, end, -1f / 8388608f).Y));
            Assert.Equal(11f, (float)float3.Lerp(start, end, 0.5f).Z);
            Assert.Equal(14f, (float)float3.Lerp(start, end, 2f).Z);
        }
#else
        /// <summary>Default builds still implement the original reciprocal and delta formulas at the selected widths.</summary>
        [Fact]
        public void UnselectedPolicyRetainsOriginalArithmetic() {
            float3 a = new float3(6f, 5f, 3f);
            float3 b = new float3(-6f, 0f, -15f);
            Assert.Equal(a * (1f / a.Length()), float3.Normalize(a));
            Assert.Equal(a + (b - a) * 0.5f, float3.Lerp(a, b, 0.5f));
            Assert.Equal(new float3(-75f, 72f, 30f), float3.Cross(a, b));
            Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits((float)float3.Dot(new float3(-0f), float3.One)));
        }
#endif
    }
}
