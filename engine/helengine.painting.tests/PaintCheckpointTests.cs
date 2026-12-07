namespace helengine.painting.tests {
    /// <summary>Verifies irreversible-prefix replacement without moving the undo timeline.</summary>
    public sealed class PaintCheckpointTests {
        /// <summary>A checkpoint keeps the last hundred tokens and exact premultiplied bytes.</summary>
        [Fact] public void CompactionPreservesUndoRedoAndRaster() {
            using var h=new PaintHistory(100);long[] tokens=new long[125];
            for(int i=0;i<125;i++) {using var s=new PaintStrokeRecord("s"+i,new PaintBrushDefinition{Version=1,Id="cozy.round",Diameter=1,Opacity=1},new[]{new PaintSample{Pressure=1}});tokens[i]=h.Append(s);}
            byte[] pixels={10,20,30,64};using var raster=new PaintRasterBase(1,1,pixels);
            pixels[0]=99;long revision=h.Revision;
            Assert.Throws<InvalidOperationException>(()=>h.CompactPrefix(26,tokens[25],raster));
            Assert.Throws<InvalidOperationException>(()=>h.CompactPrefix(25,tokens[24]+1,raster));
            h.CompactPrefix(25,tokens[24],raster);
            Assert.Equal(revision,h.Revision);Assert.Equal(100,h.SampleCount);Assert.Equal(100,h.StrokeCount);
            using var snapshot=new PaintSnapshot(h);using var copy=snapshot.GetRaster();Assert.Equal((byte)10,copy.GetByte(0));
            for(int i=124;i>=25;i--) h.Undo(tokens[i]);
            Assert.False(h.CanUndo);Assert.Equal(0,h.StrokeCount);
            for(int i=25;i<125;i++)h.Redo(tokens[i]);Assert.Equal(revision,h.Revision);
        }
    }
}
