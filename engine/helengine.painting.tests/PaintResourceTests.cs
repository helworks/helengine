using System.Security.Cryptography;
namespace helengine.painting.tests {
    /// <summary>Content identities must survive relocation while distinguishing authored semantics.</summary>
    public sealed class PaintResourceTests {
        /// <summary>Fixes domain separation, little endian fields and payload bytes independently of the codec.</summary>
        [Fact] public void IdentityHasCanonicalDomainAndPreservesExactBytes() {
            byte[] payload = { 0, 255, 128, 1 };
            byte[] canonical = {72,80,82,83,48,48,48,49,2,0,0,0,1,0,0,0,4,0,0,0,0,0,0,0,0,255,128,1};
            string expected = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
            Assert.Equal(expected, PaintResourceId.Compute(PaintResourceKind.SampleBlock, 1, payload));
            Assert.NotEqual(expected, PaintResourceId.Compute(PaintResourceKind.BrushDefinition, 1, payload));
            Assert.NotEqual(expected, PaintResourceId.Compute(PaintResourceKind.SampleBlock, 2, payload));
            payload[0] = 1;
            Assert.NotEqual(expected, PaintResourceId.Compute(PaintResourceKind.SampleBlock, 1, payload));
        }
        /// <summary>Record ownership and mutation cannot silently change an accepted immutable resource.</summary>
        [Fact] public void ResourceRoundTripOwnsBytesAndDetectsTampering() {
            byte[] source = {1,2,3};
            using var resource = new PaintResourceBlock(PaintResourceKind.SampleBlock, 1, source, 100);
            string id = resource.Id; source[0] = 99;
            byte[] encoded = resource.Encode(100);
            using var restored = PaintResourceBlock.Decode(encoded, 100);
            Assert.Equal(id, restored.Id);
            Assert.Equal(new byte[]{1,2,3}, restored.CopyPayload());
            encoded[^1] ^= 1;
            Assert.Throws<FormatException>(() => PaintResourceBlock.Decode(encoded,100));
        }
        /// <summary>Untrusted lengths are checked before copying, including arithmetic edge cases.</summary>
        [Fact] public void ResourcePolicyRejectsOversizeAndEveryTruncation() {
            using var resource = new PaintResourceBlock(PaintResourceKind.AuthoredRaster,1,new byte[]{0,0,0,0},100);
            byte[] bytes = resource.Encode(100);
            for(int count=0;count<bytes.Length;count++) Assert.Throws<FormatException>(()=>PaintResourceBlock.Decode(bytes.Take(count).ToArray(),100));
            Assert.Throws<ArgumentException>(()=>new PaintResourceBlock(PaintResourceKind.AuthoredRaster,1,new byte[45],100));
            Assert.Throws<ArgumentException>(()=>resource.Encode(59));
            Assert.Throws<FormatException>(()=>PaintResourceBlock.Decode(bytes,59));
            byte[] corrupt=(byte[])bytes.Clone(); Array.Fill(corrupt,(byte)255,16,8);
            Assert.Throws<FormatException>(()=>PaintResourceBlock.Decode(corrupt,100));
            Assert.Throws<ArgumentException>(()=>PaintResourceId.Compute((PaintResourceKind)0,1,new byte[0]));
            Assert.Throws<ArgumentException>(()=>PaintResourceId.Compute(PaintResourceKind.SampleBlock,0,new byte[0]));
        }
        /// <summary>Resource identity excludes transaction placement and canonical frame identities.</summary>
        [Fact] public void SameResourceSharesIdentityAcrossTransactions() {
            using var resource = new PaintResourceBlock(PaintResourceKind.BrushResource,1,new byte[]{1,2},100);
            using var a=resource.CreateRecord("11111111111111111111111111111111","22222222222222222222222222222222",1,Array.Empty<string>(),100);
            using var b=resource.CreateRecord("33333333333333333333333333333333","44444444444444444444444444444444",9,Array.Empty<string>(),100);
            using var ra=PaintResourceBlock.Decode(a.CopyPayload(),100);
            using var rb=PaintResourceBlock.Decode(b.CopyPayload(),100);
            Assert.Equal(ra.Id,rb.Id);
            Assert.NotEqual(PaintStoreSha256.Hash(PaintStoreFormat.EncodeRecord(a,512)),PaintStoreSha256.Hash(PaintStoreFormat.EncodeRecord(b,512)));
        }
    }
}

