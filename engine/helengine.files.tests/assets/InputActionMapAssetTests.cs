namespace helengine.files.tests.assets {
    /// <summary>Exercises project input through the same HELE asset dispatch used by editor files.</summary>
    public sealed class InputActionMapAssetTests {
        /// <summary>Builds defaults with a stable logical action, two devices and signed analog input.</summary>
        static InputActionMapAsset Defaults() {
            InputActionMapAsset map = new InputActionMapAsset { Id = "tests/actions", AuthoringAssetId = "independent" };
            InputActionDefinition use = map.Define("Play.Use", new InputContextId(11), new InputActionId(22));
            use.Bind(new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.E));
            use.Bind(new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Button, 0, (int)InputGamepadButton.West));
            map.Define("Play.Look", new InputContextId(11), new InputActionId(23))
                .Bind(new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Axis, 1, 3), -0.25f);
            map.Define("Menu.Continue", new InputContextId(12), new InputActionId(24));
            return map;
        }

        /// <summary>Serializes through the registry rather than calling a private test codec.</summary>
        static byte[] Save(InputActionMapAsset map) {
            using MemoryStream data = new MemoryStream();
            EditorAssetBinarySerializer.Serialize(data, map);
            return data.ToArray();
        }

        /// <summary>Both the generic editor reader and the installed action system retain the authored controls.</summary>
        [Fact]
        public void ActionsRoundTripAndDriveGameplay() {
            byte[] bytes = Save(Defaults());
            using MemoryStream input = new MemoryStream(bytes);
            EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(input);
            Assert.Equal(EditorAssetBinarySerializer.FormatId, header.FormatId);
            Assert.Equal((ushort)EditorAssetBinaryValueKind.InputActionMapAsset, header.ValueKind);
            input.Position = 0;
            InputActionMapAsset map = Assert.IsType<InputActionMapAsset>(EditorAssetBinarySerializer.Deserialize(input));
            Assert.Equal(input.Length, input.Position);
            Assert.Equal("tests/actions", map.Id);
            Assert.Equal("independent", map.AuthoringAssetId);
            Assert.NotEqual(0UL, map.RuntimeAssetId);
            Assert.Equal(3, map.Count);
            Assert.Equal(0, map.Require("Menu.Continue").BindingCount);
            InputBinding analog = map.Require("Play.Look").GetBinding(0);
            Assert.Equal(-0.25f, analog.Scale);
            Assert.Equal(new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Axis, 1, 3), analog.Control);
            Assert.Equal(bytes, Save(map));
            InputSystem system = new InputSystem();
            InputActionDefinition use = map.Require("Play.Use");
            Assert.Equal(2, use.BindingCount);
            Assert.Equal(new InputActionId(22), use.Id);
            map.Apply(system, use.Context);
            system.PushContext(use.Context);
            system.SetKeyboardState(new KeyboardState(Keys.E));
            system.EarlyUpdate();
            Assert.True(system.WasActionPressed(use.Id));
        }

        /// <summary>Checks that the editor and the player agree on their project path and their HELE framing.</summary>
        [Fact]
        public void ProjectMapRequiresOneCompleteAsset() {
            Assert.Equal("settings/input.hinput", InputActionMapFile.RelativePath);
            InputActionMapAsset map = InputActionMapFile.Create();
            byte[] bytes = InputActionMapFile.Serialize(map);
            Assert.Equal("HELE"u8.ToArray(), bytes[..4]);
            Assert.Equal(bytes, InputActionMapFile.Serialize(InputActionMapFile.Read(bytes)));
            Assert.Throws<InvalidDataException>(() => InputActionMapFile.Read([.. bytes, 0]));
            Assert.Throws<InvalidDataException>(() => InputActionMapFile.Read([.. bytes, .. bytes]));
            Assert.Equal(2, (int)InputDeviceKind.Keyboard);
            Assert.Equal(3, (int)InputDeviceKind.Mouse);
        }

        /// <summary>An empty map ends with its one-byte payload version and its zero action count.</summary>
        [Fact]
        public void RefusesUnknownPayloadVersionAndNegativeCount() {
            byte[] bytes = InputActionMapFile.Serialize(InputActionMapFile.Create());
            Assert.Equal(1, bytes[^5]);
            bytes[^5] = 2;
            Assert.Throws<InvalidDataException>(() => InputActionMapFile.Read(bytes));
            bytes[^5] = 1;
            bytes.AsSpan(bytes.Length - 4).Fill(255);
            Assert.Throws<InvalidDataException>(() => InputActionMapFile.Read(bytes));
        }

        /// <summary>Rejects an incomplete binding or action even after earlier actions passed validation.</summary>
        [Fact]
        public void TruncatedMapFails() {
            byte[] bytes = Save(Defaults());
            using MemoryStream shortAsset = new MemoryStream(bytes, 0, bytes.Length - 1);
            Assert.Throws<EndOfStreamException>(() => EditorAssetBinarySerializer.Deserialize(shortAsset));
        }
    }
}
