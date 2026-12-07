namespace helengine.editor {
    /// <summary>Checks optional custom variant mirroring without changing standard and ordinary platform mesh variant rules.</summary>
    public sealed class MaterialAssetCustomShaderVariantTests {
        /// <summary>Effective material fields keep the documented variant contract after serialization and deserialization.</summary>
        /// <param name="schema">Material schema controlling standard or ordinary mesh behavior.</param>
        /// <param name="custom">Enables explicit custom shader program and variant selection.</param>
        /// <param name="expectedVariant">Resolved variant that must survive the cooked asset round trip.</param>
        [Theory]
        [InlineData("platform-mesh", false, "Mesh")]
        [InlineData("standard-shader", false, "default")]
        [InlineData("standard-shader", true, "custom-surface")]
        public void PopulateShaderMaterialAsset_PreservesVariantContract(string schema, bool custom, string expectedVariant) {
            string root = OperatingSystem.IsMacOS() ? "/tmp/helengine/gevo/macos/tests/custom-material-variant"
                : Path.Combine(AppContext.BaseDirectory, "tests", "custom-material-variant");
            MaterialAssetSettingsService service = new(root);
            MaterialAssetProcessorSettings settings = new() { SchemaId = schema };
            settings.FieldValues["use-custom-shader"] = custom ? "true" : "false";
            settings.FieldValues["shader-asset-id"] = "CustomGeometryShader";
            settings.FieldValues["vertex-program"] = "GeometryVS";
            settings.FieldValues["pixel-program"] = "PearlGeometryPS";
            settings.FieldValues["variant"] = "custom-surface";
            ShaderMaterialAsset material = new() { Id = "material", Variant = "authored-property" };
            service.PopulateShaderMaterialAsset(material, settings);
            byte[] cooked = helengine.files.AssetSerializer.SerializeToBytes(material, new NumericPrecisionPolicy(32, 32));
            ShaderMaterialAsset decoded = Assert.IsType<ShaderMaterialAsset>(helengine.files.AssetSerializer.DeserializeFromBytes(cooked));
            Assert.Equal(expectedVariant, decoded.Variant);
            if (custom) {
                Assert.Equal("CustomGeometryShader", decoded.ShaderAssetId);
                Assert.Equal("GeometryVS", decoded.VertexProgram);
                Assert.Equal("PearlGeometryPS", decoded.PixelProgram);
            }
        }
    }
}
