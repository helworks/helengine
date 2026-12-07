namespace helengine.painting {
    /// <summary>Version record binding an immutable surface map to its explicit storage dependency.</summary>
    public static class PaintImageVersion {
        /// <summary>Stages a version in the admitted transaction. Publication follows the writer's durable confirmation.</summary>
        public static void Stage([NativeNoEscape] PaintStoreWriter writer, long sequence, string versionId, string mapRecordId, [NativeNoEscape] PaintResourceBlock map) {
            if (writer == null || map == null || map.Kind != PaintResourceKind.SurfaceMapPage || map.Schema != 1)
                throw new ArgumentException("Version requires a surface map.");
            byte[] payload = new byte[36];
            string[] dependencies = null;
            try {
                PaintStoreBinary.Write32(payload, 0, 1);
                PaintStoreHashBytes.Write(payload, 4, map.Id);
                dependencies = new string[] { mapRecordId };
                writer.AddRecord(sequence, PaintStoreRecordKind.Version, versionId, dependencies, payload);
            } finally { NativeOwnership.Release(ref dependencies); NativeOwnership.Release(ref payload); }
        }
        /// <summary>Checks the resolved resource against both the explicit record UUID and typed content identity.</summary>
        public static void ValidateMap([NativeNoEscape] PaintStoreRecord version, [NativeNoEscape] PaintStoreRecord mapRecord, int maxResourceBytes) {
            if (version == null || mapRecord == null || version.Kind != PaintStoreRecordKind.Version ||
                version.DependencyCount != 1 || version.PayloadLength != 36 || version.GetDependency(0) != mapRecord.RecordId ||
                mapRecord.Kind != PaintStoreRecordKind.ResourceChunk || mapRecord.PayloadLength > maxResourceBytes)
                throw new FormatException("Invalid version dependency.");
            byte[] payload = version.CopyPayload();
            byte[] encodedMap = null;
            PaintResourceBlock map = null;
            try {
                if (PaintStoreBinary.Read32(payload, 0) != 1) throw new FormatException("Unsupported version schema.");
                encodedMap = mapRecord.CopyPayload();
                map = PaintResourceBlock.Decode(encodedMap, maxResourceBytes);
                if (map.Kind != PaintResourceKind.SurfaceMapPage || map.Schema != 1 || map.Id != PaintStoreHashBytes.Read(payload, 4))
                    throw new FormatException("Version surface map identity mismatch.");
            } finally {
                NativeOwnership.DisposeAndRelease(ref map);
                NativeOwnership.Release(ref encodedMap);
                NativeOwnership.Release(ref payload);
            }
        }
    }
}
