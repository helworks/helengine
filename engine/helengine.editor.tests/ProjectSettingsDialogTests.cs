using System.Reflection;
using helengine.editor;
using helengine.editor.tests.testing;
using Xunit;

namespace helengine.editor.tests {
    /// <summary>
    /// Verifies the Project Settings dialog shows the stored identity, validates the name and reports edits.
    /// </summary>
    public class ProjectSettingsDialogTests {
        /// <summary>
        /// Ensures Show copies the name and description into the fields.
        /// </summary>
        [Fact]
        public void Show_PopulatesNameAndDescriptionFields() {
            ProjectSettingsDialog dialog = CreateDialog();

            dialog.Show(new EditorProjectSettings { Name = "city", Description = "twelve consoles" });

            Assert.Equal("city", GetNonPublicField<TextBoxComponent>(dialog, "NameField").Text);
            Assert.Equal("twelve consoles", GetNonPublicField<TextBoxComponent>(dialog, "DescriptionField").Text);
        }

        /// <summary>
        /// Ensures Save with a blank name shows a message and raises nothing.
        /// </summary>
        [Fact]
        public void Save_WhenNameIsBlank_ShowsStatusAndDoesNotConfirm() {
            ProjectSettingsDialog dialog = CreateDialog();
            int confirmCount = 0;
            dialog.ConfirmRequested += settings => confirmCount++;
            dialog.Show(new EditorProjectSettings { Name = "city", Description = string.Empty });
            GetNonPublicField<TextBoxComponent>(dialog, "NameField").Text = "   ";

            InvokeNonPublicMethod(dialog, "HandleSaveClicked");

            Assert.Equal(0, confirmCount);
            Assert.Equal("Project name must be provided.", GetNonPublicField<TextComponent>(dialog, "StatusText").Text);
        }

        /// <summary>
        /// Ensures Save raises the confirm event with trimmed values and clears the status line.
        /// </summary>
        [Fact]
        public void Save_WhenNameIsPresent_ConfirmsTrimmedSettings() {
            ProjectSettingsDialog dialog = CreateDialog();
            EditorProjectSettings confirmed = null;
            dialog.ConfirmRequested += settings => confirmed = settings;
            dialog.Show(new EditorProjectSettings { Name = "city", Description = string.Empty });
            GetNonPublicField<TextBoxComponent>(dialog, "NameField").Text = "  Demo Disc ";
            GetNonPublicField<TextBoxComponent>(dialog, "DescriptionField").Text = " one disc ";

            InvokeNonPublicMethod(dialog, "HandleSaveClicked");

            Assert.NotNull(confirmed);
            Assert.Equal("Demo Disc", confirmed.Name);
            Assert.Equal("one disc", confirmed.Description);
            Assert.Equal(string.Empty, GetNonPublicField<TextComponent>(dialog, "StatusText").Text);
        }

        /// <summary>
        /// Ensures the header close request behaves as Cancel.
        /// </summary>
        [Fact]
        public void CloseRequested_RaisesCancel() {
            ProjectSettingsDialog dialog = CreateDialog();
            int cancelCount = 0;
            dialog.CancelRequested += () => cancelCount++;

            InvokeNonPublicMethod(dialog, "OnCloseRequested");

            Assert.Equal(1, cancelCount);
        }

        /// <summary>Edits an action, saves a separate HELE map and keeps unsaved project identity intact.</summary>
        [Fact]
        public void InputActionsPageEditsAndCancelsIndependently() {
            string root = Directory.CreateTempSubdirectory("dialog-input-").FullName;
            try {
                using ProjectSettingsDialog dialog = CreateDialog();
                dialog.Show(new EditorProjectSettings { Name = "first" }, root);
                GetNonPublicField<TextBoxComponent>(dialog, "NameField").Text = "pending";
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                Assert.True(panel.Visible);
                GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text = "Play.Use";
                GetNonPublicField<TextBoxComponent>(panel, "Context").Text = "7";
                InvokeNonPublicMethod(panel, "SelectOrAdd");
                GetNonPublicField<TextBoxComponent>(panel, "Control").Text = "E";
                InvokeNonPublicMethod(panel, "Assign");
                InvokeNonPublicMethod(panel, "Save");
                Assert.False(panel.Visible);
                Assert.Equal("pending", GetNonPublicField<TextBoxComponent>(dialog, "NameField").Text);
                Assert.Equal((int)Keys.E, EditorInputActionMap.Open(root).Map.Require("Play.Use").GetBinding(0).Control.ControlIndex);

                InvokeNonPublicMethod(dialog, "OpenInputActions");
                GetNonPublicField<TextBoxComponent>(panel, "Control").Text = "Space";
                InvokeNonPublicMethod(panel, "Assign");
                InvokeNonPublicMethod(dialog, "OnCloseRequested");
                Assert.False(panel.Visible);
                Assert.True(dialog.IsVisible);
                Assert.Equal((int)Keys.E, EditorInputActionMap.Open(root).Map.Require("Play.Use").GetBinding(0).Control.ControlIndex);
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>Invalid controls do not overwrite the previous successful binding.</summary>
        [Fact]
        public void InputActionsPageRejectsBadEdits() {
            string root = Directory.CreateTempSubdirectory("dialog-validation-").FullName;
            try {
                using ProjectSettingsDialog dialog = CreateDialog();
                dialog.Show(new EditorProjectSettings { Name = "demo" }, root);
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text = "Menu.Continue";
                InvokeNonPublicMethod(panel, "SelectOrAdd");
                GetNonPublicField<TextBoxComponent>(panel, "Control").Text = "E";
                InvokeNonPublicMethod(panel, "Assign");
                GetNonPublicField<TextBoxComponent>(panel, "Scale").Text = "0";
                InvokeNonPublicMethod(panel, "Assign");
                Assert.NotEmpty(GetNonPublicField<TextComponent>(panel, "Status").Text);
                InvokeNonPublicMethod(panel, "Save");
                Assert.True(panel.Visible);
                Assert.Equal(0, EditorInputActionMap.Open(root).Map.Count);
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>Navigating and removing bindings retains their action IDs and supports signed analog controls.</summary>
        [Fact]
        public void InputActionsPageNavigatesAndRemovesBindings() {
            string root = Directory.CreateTempSubdirectory("dialog-navigation-").FullName;
            try {
                EditorInputActionMap initial = EditorInputActionMap.Open(root);
                InputActionDefinition move = initial.Add("Play.Move", 7);
                move.Bind(new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.W));
                move.Bind(new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Axis, 2, 1), -1f);
                initial.Add("Play.Use", 7);
                initial.Save();
                using ProjectSettingsDialog dialog = CreateDialog();
                dialog.Show(new EditorProjectSettings { Name = "demo" }, root);
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                Assert.False(GetNonPublicField<EditorEntity>(dialog, "NameFieldHost").Enabled);
                Assert.False(GetNonPublicField<EditorEntity>(dialog, "SaveButtonHost").Enabled);
                InvokeNonPublicMethod(panel, "MoveBinding", 1);
                Assert.Equal("LeftStickY", GetNonPublicField<TextBoxComponent>(panel, "Control").Text);
                Assert.Equal("2", GetNonPublicField<TextBoxComponent>(panel, "Slot").Text);
                Assert.Equal("-1", GetNonPublicField<TextBoxComponent>(panel, "Scale").Text);
                InvokeNonPublicMethod(panel, "Remove");
                InvokeNonPublicMethod(panel, "MoveAction", 1);
                Assert.Equal("Play.Use", GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text);
                InvokeNonPublicMethod(panel, "MoveAction", -1);
                InvokeNonPublicMethod(panel, "Save");
                InputActionDefinition saved = EditorInputActionMap.Open(root).Map.Require("Play.Move");
                Assert.Equal(move.Id, saved.Id);
                Assert.Equal(1, saved.BindingCount);
                Assert.Equal((int)Keys.W, saved.GetBinding(0).Control.ControlIndex);
                Assert.True(GetNonPublicField<EditorEntity>(dialog, "NameFieldHost").Enabled);
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>Invalid physical controls and numbers cannot mutate a previously assigned binding or publish a draft.</summary>
        [Theory]
        [InlineData("Control", "NotAKey")]
        [InlineData("Slot", "1")]
        [InlineData("Slot", "x")]
        [InlineData("Scale", "NaN")]
        [InlineData("Scale", "Infinity")]
        [InlineData("Context", "-1")]
        [InlineData("ActionName", "Changed")]
        public void InputActionsPageRejectsInvalidFields(string field, string value) {
            string root = Directory.CreateTempSubdirectory("dialog-invalid-").FullName;
            try {
                EditorInputActionMap initial = EditorInputActionMap.Open(root);
                initial.Add("Play.Use", 7).Bind(new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.E));
                initial.Save();
                using ProjectSettingsDialog dialog = CreateDialog();
                dialog.Show(new EditorProjectSettings { Name = "demo" }, root);
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                GetNonPublicField<TextBoxComponent>(panel, field).Text = value;
                InvokeNonPublicMethod(panel, "Assign");
                Assert.NotEmpty(GetNonPublicField<TextComponent>(panel, "Status").Text);
                InvokeNonPublicMethod(panel, "Save");
                Assert.True(panel.Visible);
                Assert.Equal((int)Keys.E, EditorInputActionMap.Open(root).Map.Require("Play.Use").GetBinding(0).Control.ControlIndex);
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>Cancel discards the page and never emits project identity updates or closes the parent.</summary>
        [Fact]
        public void InputActionsPageCancelPreservesIdentityAndRejectsStaleSave() {
            string root = Directory.CreateTempSubdirectory("dialog-conflict-").FullName;
            try {
                using ProjectSettingsDialog dialog = CreateDialog();
                int confirmed = 0;
                int cancelled = 0;
                dialog.ConfirmRequested += _ => confirmed++;
                dialog.CancelRequested += () => cancelled++;
                dialog.Show(new EditorProjectSettings { Name = "demo", Description = "original" }, root);
                GetNonPublicField<TextBoxComponent>(dialog, "DescriptionField").Text = "pending";
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text = "Play.Use";
                InvokeNonPublicMethod(panel, "SelectOrAdd");
                EditorInputActionMap other = EditorInputActionMap.Open(root);
                other.Add("Other.Action", 8);
                other.Save();
                InvokeNonPublicMethod(panel, "Save");
                Assert.True(panel.Visible);
                Assert.Contains("changed on disk", GetNonPublicField<TextComponent>(panel, "Status").Text);
                InvokeNonPublicMethod(dialog, "OnCloseRequested");
                Assert.False(panel.Visible);
                Assert.Equal("pending", GetNonPublicField<TextBoxComponent>(dialog, "DescriptionField").Text);
                Assert.Equal(0, confirmed);
                Assert.Equal(0, cancelled);
                Assert.Equal("Other.Action", EditorInputActionMap.Open(root).Map.GetAction(0).Name);
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                Assert.Equal("Other.Action", GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text);
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>The optional page remains unavailable without a project root.</summary>
        [Fact]
        public void InputActionsPageRequiresProjectRoot() {
            using ProjectSettingsDialog dialog = CreateDialog();
            dialog.Show(new EditorProjectSettings { Name = "demo" });
            InvokeNonPublicMethod(dialog, "OpenInputActions");
            Assert.False(GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel").Visible);
            Assert.False(GetNonPublicField<EditorEntity>(dialog, "InputButtonHost").Enabled);
        }

        /// <summary>An incomplete new binding cannot be silently discarded by Save map.</summary>
        [Theory]
        [InlineData("Slot", "2")]
        [InlineData("Scale", "0")]
        public void InputActionsPageRequiresControlForEditedNewBinding(string field, string value) {
            string root = Directory.CreateTempSubdirectory("dialog-incomplete-").FullName;
            try {
                using ProjectSettingsDialog dialog = CreateDialog();
                dialog.Show(new EditorProjectSettings { Name = "demo" }, root);
                InvokeNonPublicMethod(dialog, "OpenInputActions");
                ProjectInputActionsPanel panel = GetNonPublicField<ProjectInputActionsPanel>(dialog, "InputPanel");
                GetNonPublicField<TextBoxComponent>(panel, "ActionName").Text = "Play.Use";
                InvokeNonPublicMethod(panel, "SelectOrAdd");
                GetNonPublicField<TextBoxComponent>(panel, field).Text = value;
                InvokeNonPublicMethod(panel, "Save");
                Assert.True(panel.Visible);
                Assert.Contains("Provide a control", GetNonPublicField<TextComponent>(panel, "Status").Text);
                Assert.Equal(0, EditorInputActionMap.Open(root).Map.Count);
            } finally {
                Directory.Delete(root, true);
            }
        }
        /// <summary>Creates an initialized CPU-only editor dialog without opening a window.</summary>
        ProjectSettingsDialog CreateDialog() {
            Core core = new Core(new CoreInitializationOptions { ContentStreamSource = new FakeContentStreamSource() });
            core.Initialize(new TestRenderManager3D(), new TestRenderManager2D(), null, new PlatformInfo("test", "test-version"));
            return new ProjectSettingsDialog(Core.Instance, new EditorSessionInteractionServices(), CreateFont(), EditorUiMetrics.Default);
        }

        /// <summary>Reads one widget to verify its observable text or visibility.</summary>
        static T GetNonPublicField<T>(object target, string fieldName) {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            return Assert.IsType<T>(field.GetValue(target));
        }

        /// <summary>Invokes the same command callback that the dialog wires to its button.</summary>
        static void InvokeNonPublicMethod(object target, string methodName, params object[] arguments) {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method);
            method.Invoke(target, arguments);
        }

        /// <summary>Provides a deterministic ASCII font for layout without platform font services.</summary>
        static FontAsset CreateFont() {
            Dictionary<char, FontChar> characters = new Dictionary<char, FontChar>();
            foreach (char character in Enumerable.Range(32, 95).Select(code => (char)code)) {
                characters[character] = new FontChar(new float4(0f, 0f, 8f, 12f), 0f, 8f, 0f, 0f);
            }

            return new FontAsset(
                new FontInfo("Dialog", 14, 4f),
                new TestRuntimeTexture {
                    Width = 64,
                    Height = 64
                },
                characters,
                14f,
                64,
                64);
        }
    }
}
