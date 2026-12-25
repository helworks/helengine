using System.Globalization;

namespace helengine.editor {
    /// <summary>Project Settings page for editing named controls. The page owns an unpublished HELE draft.</summary>
    internal sealed class ProjectInputActionsPanel {
        /// <summary>Unscaled size of the input page, including the shared dialog header.</summary>
        internal static readonly int2 Size = new int2(600, 418);

        /// <summary>All page entities inherit visibility and disposal from this host.</summary>
        readonly EditorEntity Root;
        /// <summary>Creates an internal modal entity with the parent dialog's layer and input services.</summary>
        readonly Func<EditorEntity> CreateHost;
        /// <summary>Scaled dialog font.</summary>
        readonly FontAsset Font;
        /// <summary>Scale used to build all page controls.</summary>
        readonly EditorUiMetrics Metrics;
        /// <summary>Returns to the project identity page.</summary>
        readonly Action ClosePage;
        /// <summary>Current action number and stable ID.</summary>
        readonly TextComponent ActionLabel;
        /// <summary>Exact action name for search and creation.</summary>
        readonly TextBoxComponent ActionName;
        /// <summary>Context ID used when creating an action.</summary>
        readonly TextBoxComponent Context;
        /// <summary>Binding number and total.</summary>
        readonly TextComponent BindingLabel;
        /// <summary>Physical input group.</summary>
        readonly ComboBoxComponent Group;
        /// <summary>Human-readable physical button or axis.</summary>
        readonly TextBoxComponent Control;
        /// <summary>Zero-based gamepad slot.</summary>
        readonly TextBoxComponent Slot;
        /// <summary>Signed multiplier for analog or digital values.</summary>
        readonly TextBoxComponent Scale;
        /// <summary>Examples for the chosen device family.</summary>
        readonly TextComponent Hint;
        /// <summary>Shows validation and persistence errors.</summary>
        readonly TextComponent Status;
        /// <summary>Active project revision, discarded on cancel.</summary>
        EditorInputActionMap Draft;
        /// <summary>Current action or minus one in an empty map.</summary>
        int ActionIndex;
        /// <summary>Current binding or the append position.</summary>
        int BindingIndex;

        /// <summary>Creates one reusable page owned by the project settings dialog.</summary>
        internal ProjectInputActionsPanel(EditorEntity root, Func<EditorEntity> createHost, FontAsset font,
            EditorUiMetrics metrics, Action closePage) {
            Root = root;
            CreateHost = createHost;
            Font = font;
            Metrics = metrics;
            ClosePage = closePage;
            Root.Enabled = false;

            ActionLabel = Label("Input actions", 20, 51, 336);
            Button("Previous", 366, 46, 102, () => MoveAction(-1));
            Button("Next", 478, 46, 102, () => MoveAction(1));
            Label("Action name", 20, 88, 290);
            Label("Context", 322, 88, 94);
            ActionName = Field(20, 111, 290);
            Context = Field(322, 111, 94);
            Button("Find or add", 428, 111, 152, SelectOrAdd);

            BindingLabel = Label("Bindings", 20, 168, 216);
            Button("Previous", 240, 163, 100, () => MoveBinding(-1));
            Button("Next", 350, 163, 88, () => MoveBinding(1));
            Button("New binding", 448, 163, 132, () => SetBinding(Current?.BindingCount ?? 0));
            Label("Input type", 20, 208, 160);
            Label("Control", 200, 208, 170);
            Label("Slot", 390, 208, 65);
            Label("Scale", 465, 208, 110);
            Control = Field(200, 231, 178);
            Slot = Field(390, 231, 63);
            Scale = Field(465, 231, 115);
            Hint = Label(string.Empty, 20, 268, 560);
            Button("Assign", 20, 300, 120, Assign);
            Button("Remove", 152, 300, 120, Remove);
            Status = Label(string.Empty, 20, 339, 560);
            Status.Color = ThemeManager.Colors.StateWarning;
            Button("Cancel", 316, 374, 116, ClosePage);
            Button("Save map", 444, 374, 136, Save);
            Group = new ComboBoxComponent(Extent(168, 26), Font, EditorInputControls.Groups, 0);
            Group.SelectionChanged += (_, choice) => Hint.Text = EditorInputControls.Hint(choice);
            Place(Group, 20, 231);
        }

        /// <summary>True while the input page owns the dialog's controls.</summary>
        internal bool Visible => Root.Enabled;

        /// <summary>Currently selected action or null for a new project.</summary>
        InputActionDefinition Current => ActionIndex < 0 ? null : Draft.Map.GetAction(ActionIndex);

        /// <summary>Loads a fresh draft and selects its first action.</summary>
        internal void Show(EditorInputActionMap draft) {
            Draft = draft;
            Root.Enabled = true;
            SetAction(draft.Map.Count == 0 ? -1 : 0);
        }

        /// <summary>Closes any popup and discards the draft.</summary>
        internal void Hide() {
            Group.IsOpen = false;
            Root.Enabled = false;
            Draft = null;
            ActionIndex = -1;
        }

        /// <summary>Scales one control to the dialog's active UI size.</summary>
        int2 Extent(int width, int height) {
            return new int2(Metrics.ScalePixels(width), Metrics.ScalePixels(height));
        }

        /// <summary>Parents an internal entity before attaching its component, matching the dialog lifecycle.</summary>
        void Place(Component component, int x, int y) {
            EditorEntity host = CreateHost();
            Root.AddChild(host);
            host.Position = new float3(Metrics.ScalePixels(x), Metrics.ScalePixels(y), 0f);
            host.AddComponent(component);
        }

        /// <summary>Adds one labeled line.</summary>
        TextComponent Label(string text, int x, int y, int width) {
            TextComponent label = new TextComponent {
                Text = text, Font = Font, Size = Extent(width, 20), Color = ThemeManager.Colors.InputForegroundPrimary
            };
            Place(label, x, y);
            return label;
        }

        /// <summary>Adds one editable field.</summary>
        TextBoxComponent Field(int x, int y, int width) {
            TextBoxComponent field = new TextBoxComponent(Extent(width, 26), Font);
            Place(field, x, y);
            return field;
        }

        /// <summary>Adds one command with the standard dialog button style.</summary>
        void Button(string label, int x, int y, int width, Action execute) {
            Place(new ButtonComponent(label, Extent(width, 26), Font, execute, 0f), x, y);
        }

        /// <summary>Selects an existing exact name or creates a new action in the supplied context.</summary>
        void SelectOrAdd() {
            try {
                string name = ActionName.Text ?? string.Empty;
                int context = int.Parse(Context.Text, CultureInfo.InvariantCulture);
                for (int i = 0; i < Draft.Map.Count; i++) {
                    InputActionDefinition action = Draft.Map.GetAction(i);
                    if (action.Name == name) {
                        if (action.Context.Value != context) {
                            throw new ArgumentException("This action already belongs to another context.");
                        }
                        SetAction(i);
                        return;
                    }
                }
                Draft.Add(name, context);
                SetAction(Draft.Map.Count - 1);
            } catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException) {
                Status.Text = ex.Message;
            }
        }

        /// <summary>Moves through the authored actions without changing their stable IDs.</summary>
        void MoveAction(int direction) {
            if (Draft.Map.Count == 0) { return; }
            SetAction(Math.Clamp(ActionIndex + direction, 0, Draft.Map.Count - 1));
        }

        /// <summary>Loads one action and selects its first binding or empty append position.</summary>
        void SetAction(int index) {
            ActionIndex = index;
            ActionLabel.Text = index < 0 ? "No input actions" : $"Action {index + 1}/{Draft.Map.Count} - ID {Current.Id.Value}";
            ActionName.Text = Current?.Name ?? string.Empty;
            Context.Text = (Current?.Context.Value ?? 1).ToString(CultureInfo.InvariantCulture);
            SetBinding(0);
        }

        /// <summary>Navigates existing bindings and the position for appending a control.</summary>
        void MoveBinding(int direction) {
            if (Current == null) { return; }
            SetBinding(Math.Clamp(BindingIndex + direction, 0, Current.BindingCount));
        }

        /// <summary>Shows the exact physical assignment or a clean new-binding form.</summary>
        void SetBinding(int index) {
            BindingIndex = index;
            int count = Current?.BindingCount ?? 0;
            BindingLabel.Text = index < count ? $"Binding {index + 1}/{count}" : $"New binding ({count} assigned)";
            if (index < count) {
                InputBinding binding = Current.GetBinding(index);
                Group.SelectedIndex = Array.IndexOf(EditorInputControls.Groups, EditorInputControls.Group(binding.Control));
                Control.Text = EditorInputControls.Name(binding.Control);
                Slot.Text = binding.Control.DeviceIndex.ToString(CultureInfo.InvariantCulture);
                Scale.Text = binding.Scale.ToString("R", CultureInfo.InvariantCulture);
            } else {
                Group.SelectedIndex = 0;
                Control.Text = string.Empty;
                Slot.Text = "0";
                Scale.Text = "1";
            }
            Hint.Text = EditorInputControls.Hint(EditorInputControls.Groups[Group.SelectedIndex]);
            Status.Text = string.Empty;
        }

        /// <summary>Ensures the selected immutable action matches the fields before editing its bindings.</summary>
        void ValidateSelection() {
            if (Current == null) { throw new ArgumentException("Find or add an action first."); }
            if (ActionName.Text != Current.Name || int.Parse(Context.Text, CultureInfo.InvariantCulture) != Current.Context.Value) {
                throw new ArgumentException("Find or add the action before assigning its controls.");
            }
        }

        /// <summary>Validates every field before the engine changes the selected physical assignment.</summary>
        void ApplyBinding() {
            ValidateSelection();
            int slot = int.Parse(Slot.Text, CultureInfo.InvariantCulture);
            float scale = float.Parse(Scale.Text, CultureInfo.InvariantCulture);
            InputControlId control = EditorInputControls.Parse(EditorInputControls.Groups[Group.SelectedIndex], Control.Text, slot);
            if (BindingIndex < Current.BindingCount) {
                Current.Rebind(BindingIndex, control, scale);
            } else {
                Current.Bind(control, scale);
            }
            SetBinding(BindingIndex);
        }

        /// <summary>Applies a valid assignment, retaining the previous binding when validation fails.</summary>
        void Assign() {
            try {
                ApplyBinding();
            } catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException) {
                Status.Text = ex.Message;
            }
        }

        /// <summary>Removes only the selected physical control while retaining its named action.</summary>
        void Remove() {
            try {
                ValidateSelection();
                if (BindingIndex >= Current.BindingCount) { throw new ArgumentException("Select an assigned binding to remove."); }
                Current.Unbind(BindingIndex);
                SetBinding(Math.Min(BindingIndex, Current.BindingCount));
            } catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException) {
                Status.Text = ex.Message;
            }
        }

        /// <summary>Validates visible edits, then publishes the HELE draft and returns to project identity.</summary>
        void Save() {
            try {
                if (Current != null) {
                    ValidateSelection();
                    if (BindingIndex < Current.BindingCount || !string.IsNullOrEmpty(Control.Text)) {
                        ApplyBinding();
                    } else if (Slot.Text != "0" || Scale.Text != "1" || Group.SelectedIndex != 0) {
                        throw new ArgumentException("Provide a control for the edited new binding.");
                    }
                } else if (!string.IsNullOrEmpty(ActionName.Text)) {
                    throw new ArgumentException("Find or add the action before saving.");
                }
                Draft.Save();
                ClosePage();
            } catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is OverflowException ||
                ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) {
                Status.Text = ex.Message;
            }
        }
    }
}
