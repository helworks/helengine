using helengine;

namespace helengine.files {
    /// <summary>Stores named actions as an editor HELE asset with the normal identity, precision and byte-order handling.</summary>
    public sealed class InputActionMapAssetPayloadSerializer : IEditorAssetPayloadSerializer {
        /// <summary>Version of the binding table following the asset identity.</summary>
        const byte PayloadVersion = 1;

        /// <summary>Identifies the registered input action map payload.</summary>
        public EditorAssetBinaryValueKind ValueKind => EditorAssetBinaryValueKind.InputActionMapAsset;

        /// <summary>Accepts only input action maps.</summary>
        public bool Handles(Asset asset) {
            return asset is InputActionMapAsset;
        }

        /// <summary>Ensures the caller supplied a typed asset. All edits are validated by the action map itself.</summary>
        public void Validate(Asset asset) {
            if (!Handles(asset)) { throw new ArgumentException("Expected an input action map.", nameof(asset)); }
        }

        /// <summary>Preserves control order, stable IDs, device slots, unassigned actions and exact binary32 scales.</summary>
        public void Write(EngineBinaryWriter writer, Asset asset) {
            InputActionMapAsset map = (InputActionMapAsset)asset;
            EditorAssetPayloadPrimitives.EnsureRuntimeAssetIdentity(map);
            EditorAssetPayloadPrimitives.WriteAssetIdentity(writer, map);
            writer.WriteByte(PayloadVersion);
            writer.WriteInt32(map.Count);
            for (int i = 0; i < map.Count; i++) {
                InputActionDefinition action = map.GetAction(i);
                writer.WriteString(action.Name);
                writer.WriteInt32(action.Context.Value);
                writer.WriteInt32(action.Id.Value);
                writer.WriteInt32(action.BindingCount);
                for (int j = 0; j < action.BindingCount; j++) {
                    InputBinding binding = action.GetBinding(j);
                    writer.WriteByte((byte)binding.Control.DeviceKind);
                    writer.WriteByte((byte)binding.Control.ControlKind);
                    writer.WriteInt32(binding.Control.DeviceIndex);
                    writer.WriteInt32(binding.Control.ControlIndex);
                    writer.WriteSingle(binding.Scale);
                }
            }
        }

        /// <summary>Uses the same validation as the editor, exposing a map only after all bindings were accepted.</summary>
        public Asset Read(EngineBinaryReader reader) {
            InputActionMapAsset map = new InputActionMapAsset();
            EditorAssetPayloadPrimitives.ReadAssetIdentity(reader, map);
            byte version = reader.ReadByte();
            if (version != PayloadVersion) { throw new InvalidDataException($"Unsupported input action map version {version}."); }
            int count = reader.ReadInt32();
            if (count < 0) { throw new InvalidDataException("Negative action count."); }
            for (int i = 0; i < count; i++) {
                InputActionDefinition action = map.Define(reader.ReadString(), new InputContextId(reader.ReadInt32()),
                    new InputActionId(reader.ReadInt32()));
                int bindings = reader.ReadInt32();
                if (bindings < 0) { throw new InvalidDataException($"Negative binding count for {action.Name}."); }
                for (int j = 0; j < bindings; j++) {
                    InputControlId control = new InputControlId((InputDeviceKind)reader.ReadByte(),
                        (InputControlKind)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32());
                    action.Bind(control, reader.ReadSingle());
                }
            }
            return map;
        }
    }
}
