namespace helengine.painting.tests {
    /// <summary>Operation revisions share authored inputs and preserve prior parameter choices.</summary>
    public sealed class PaintOperationRevisionTests {
        /// <summary>Conceptual identity stays stable across parameter edits.</summary>
        const string Stroke="11111111111111111111111111111111";
        /// <summary>Fixed valid sample/definition reference for codec tests.</summary>
        const string A="1111111111111111111111111111111111111111111111111111111111111111";
        /// <summary>Distinct replacement parameter identity.</summary>
        const string B="2222222222222222222222222222222222222222222222222222222222222222";
        /// <summary>Changing an old diameter creates new content without duplicating its sample stream.</summary>
        [Fact] public void ParameterEditSharesSamplesAndPreservesPriorRevision() {
            using var original=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,ulong.MaxValue);
            using var edited=original.WithParameters(B);
            Assert.Equal(A,original.Parameters);Assert.Equal(B,edited.Parameters);Assert.Equal(original.Samples,edited.Samples);Assert.Equal(original.StrokeId,edited.StrokeId);
            using var first=original.ToResource(1024);using var second=edited.ToResource(1024);Assert.NotEqual(first.Id,second.Id);
            using var restored=PaintOperationRevision.FromResource(second);
            Assert.Equal(ulong.MaxValue,restored.Seed);Assert.Equal(B,restored.Parameters);Assert.Equal(A,restored.ReplayContract);
        }
        /// <summary>Eraser and fill semantics cannot collapse into the same content identity as a brush.</summary>
        [Fact] public void OperationKindAndSeedParticipateInIdentity() {
            using var brush=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);
            using var erase=new PaintOperationRevision(Stroke,PaintOperationKind.Eraser,A,A,A,A,A,0);
            using var fill=new PaintOperationRevision(Stroke,PaintOperationKind.Fill,A,A,A,A,A,0);
            using var seeded=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,1);
            using var a=brush.ToResource(1024);using var b=erase.ToResource(1024);using var c=fill.ToResource(1024);using var d=seeded.ToResource(1024);
            Assert.Equal(4,new[]{a.Id,b.Id,c.Id,d.Id}.Distinct().Count());
        }
        /// <summary>Unsupported or missing algorithm/resource contracts must not replay as defaults.</summary>
        [Fact] public void MissingResourcesAndUnsupportedSchemasAreRejected() {
            Assert.Throws<ArgumentException>(()=>new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,PaintStoreHashBytes.ZeroHash,0));
            Assert.Throws<ArgumentException>(()=>new PaintOperationRevision(Stroke,(PaintOperationKind)4,A,A,A,A,A,0));
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);using var resource=operation.ToResource(1024);
            using var unsupported=new PaintResourceBlock(PaintResourceKind.OperationRevision,2,resource.CopyPayload(),1024);
            Assert.Throws<FormatException>(()=>PaintOperationRevision.FromResource(unsupported));
            byte[] bytes=resource.CopyPayload();bytes[20]=1;using var corrupt=new PaintResourceBlock(PaintResourceKind.OperationRevision,1,bytes,1024);
            Assert.Throws<FormatException>(()=>PaintOperationRevision.FromResource(corrupt));
        }
    }
}
