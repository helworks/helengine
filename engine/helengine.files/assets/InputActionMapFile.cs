namespace helengine.files {
    /// <summary>Shared project location and single-asset framing for editable input defaults.</summary>
    public static class InputActionMapFile {
        /// <summary>Relative to the project root, separate from the platform's accept and return profile.</summary>
        public const string RelativePath = "settings/input.hinput";

        /// <summary>Creates an empty project map with a stable logical identity.</summary>
        public static InputActionMapAsset Create() {
            return new InputActionMapAsset { Id = RelativePath };
        }

        /// <summary>Encodes the project defaults with the normal HELE asset writer.</summary>
        public static byte[] Serialize(InputActionMapAsset map) {
            ArgumentNullException.ThrowIfNull(map);
            using MemoryStream data = new MemoryStream();
            EditorAssetBinarySerializer.Serialize(data, map);
            return data.ToArray();
        }

        /// <summary>Requires one complete input asset. A wrong type or trailing data is never a default map.</summary>
        public static InputActionMapAsset Read(byte[] bytes) {
            ArgumentNullException.ThrowIfNull(bytes);
            using MemoryStream data = new MemoryStream(bytes, false);
            EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(data);
            if (header.ValueKind != (ushort)EditorAssetBinaryValueKind.InputActionMapAsset ||
                header.Version != EditorAssetBinarySerializer.CurrentVersion) {
                throw new InvalidDataException("Expected a HELE input action map for this editor version.");
            }
            InputActionMapAsset map = (InputActionMapAsset)EditorAssetBinarySerializer.Deserialize(data, header);
            if (data.Position != data.Length) {
                throw new InvalidDataException("Unexpected data after the HELE input action map.");
            }
            return map;
        }
    }
}
