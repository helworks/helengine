namespace helengine {
    /// <summary>Authored names, stable action IDs and default controls for the project's input contexts.</summary>
    public sealed class InputActionMapAsset : Asset {
        /// <summary>Retains authoring order, including actions that intentionally have no assigned control.</summary>
        readonly List<InputActionDefinition> Actions = new List<InputActionDefinition>();

        /// <summary>Gets the number of named actions in this asset.</summary>
        public int Count => Actions.Count;

        /// <summary>Gets a definition by its position in the authored list.</summary>
        public InputActionDefinition GetAction(int index) {
            return Actions[index];
        }

        /// <summary>Declares one distinct project action without replacing platform-level accept or return bindings.</summary>
        public InputActionDefinition Define(string name, InputContextId context, InputActionId id) {
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim()) {
                throw new ArgumentException("Provide an action name without surrounding whitespace.", nameof(name));
            }
            if (context == StandardPlatformActionIds.ContextId || id == StandardPlatformActionIds.AcceptActionId ||
                id == StandardPlatformActionIds.ReturnActionId) {
                throw new ArgumentException("This context or action is owned by the platform profile.");
            }
            for (int i = 0; i < Actions.Count; i++) {
                if (Actions[i].Name == name || Actions[i].Id == id) {
                    throw new ArgumentException($"Duplicate action name '{name}' or ID {id.Value}.");
                }
            }
            InputActionDefinition action = new InputActionDefinition(name, context, id);
            Actions.Add(action);
            return action;
        }

        /// <summary>Looks up a project name once at load time so a game can cache its numeric action ID for each frame.</summary>
        public InputActionDefinition Require(string name) {
            for (int i = 0; i < Actions.Count; i++) {
                if (Actions[i].Name == name) {
                    return Actions[i];
                }
            }
            throw new KeyNotFoundException($"No action named '{name}' is defined in this map.");
        }

        /// <summary>Replaces the controls of one owned context without activating it or changing the other contexts.</summary>
        public void Apply(InputSystem input, InputContextId context) {
            ArgumentNullException.ThrowIfNull(input);
            bool found = false;
            for (int i = 0; i < Actions.Count; i++) {
                InputActionDefinition action = Actions[i];
                if (action.Context != context) {
                    continue;
                }
                if (!found) {
                    input.ClearBindings(context);
                    found = true;
                }
                for (int j = 0; j < action.BindingCount; j++) {
                    input.RegisterBinding(action.GetBinding(j));
                }
            }
            if (!found) {
                throw new ArgumentException($"The input map does not own context {context.Value}.", nameof(context));
            }
        }
    }
}
