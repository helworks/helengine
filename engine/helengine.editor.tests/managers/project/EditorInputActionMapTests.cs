using helengine.files;
using Xunit;

namespace helengine.editor.tests {
    /// <summary>Exercises the same guarded project edit as the action panel without a window or device.</summary>
    public sealed class EditorInputActionMapTests : IDisposable {
        /// <summary>One project per test, rooted in the test runner's reserved workspace.</summary>
        readonly string Root = Directory.CreateTempSubdirectory("input-map-").FullName;

        /// <summary>Releases only the synthetic project.</summary>
        public void Dispose() {
            Directory.Delete(Root, true);
        }

        /// <summary>Opening and abandoning an edit does not create a settings file.</summary>
        [Fact]
        public void CancelLeavesMissingFileAlone() {
            EditorInputActionMap draft = EditorInputActionMap.Open(Root);
            Assert.Equal(0, draft.Map.Count);
            draft.Add("Menu.Continue", 2);
            Assert.False(File.Exists(Path.Combine(Root, InputActionMapFile.RelativePath)));
            Assert.Equal(0, EditorInputActionMap.Open(Root).Map.Count);
        }

        /// <summary>Save, reopen and change one key without replacing any other binding or ID.</summary>
        [Fact]
        public void ProjectMapPreservesIDsAndUnassignedActions() {
            EditorInputActionMap draft = EditorInputActionMap.Open(Root);
            InputActionDefinition jump = draft.Add("Play.Jump", 4);
            jump.Bind(new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.Space));
            jump.Bind(new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Button, 1, 0));
            InputActionDefinition menu = draft.Add("Menu.Open", 3);
            Assert.NotEqual(menu.Id, jump.Id);
            Assert.Throws<ArgumentException>(() => draft.Add("Play.Jump", 5));
            draft.Save();
            EditorInputActionMap edit = EditorInputActionMap.Open(Root);
            edit.Map.Require("Play.Jump").Rebind(0, new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.J));
            edit.Save();
            InputActionMapAsset actual = InputActionMapFile.Read(File.ReadAllBytes(Path.Combine(Root, InputActionMapFile.RelativePath)));
            Assert.Equal(2, actual.Count);
            Assert.Equal(jump.Id, actual.Require("Play.Jump").Id);
            Assert.Equal((int)Keys.J, actual.Require("Play.Jump").GetBinding(0).Control.ControlIndex);
            Assert.Equal(1, actual.Require("Play.Jump").GetBinding(1).Control.DeviceIndex);
            Assert.Equal(0, actual.Require("Menu.Open").BindingCount);
            Assert.Equal(menu.Context, actual.Require("Menu.Open").Context);
        }

        /// <summary>Another session may have created or changed the file since this page opened.</summary>
        [Fact]
        public void ConcurrentEditsKeepTheOtherAuthor() {
            EditorInputActionMap first = EditorInputActionMap.Open(Root);
            EditorInputActionMap stale = EditorInputActionMap.Open(Root);
            first.Add("Menu.Select", 1);
            first.Save();
            Assert.Throws<IOException>(stale.Save);
            EditorInputActionMap next = EditorInputActionMap.Open(Root);
            next.Add("Menu.Back", 1);
            next.Save();
            Assert.Throws<IOException>(first.Save);
            Assert.Equal(2, EditorInputActionMap.Open(Root).Map.Count);
        }

        /// <summary>A damaged HELE file must never be treated as an empty map.</summary>
        [Fact]
        public void RejectsCorruptFileBeforeEditing() {
            EditorInputActionMap.Open(Root).Save();
            string path = Path.Combine(Root, InputActionMapFile.RelativePath);
            byte[] partial = File.ReadAllBytes(path)[..^1];
            File.WriteAllBytes(path, partial);
            Assert.Throws<EndOfStreamException>(() => EditorInputActionMap.Open(Root));
            Assert.Equal(partial, File.ReadAllBytes(path));
        }
    }
}
