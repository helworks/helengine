namespace helengine {
    /// <summary>
    /// Simple interactable button that renders rounded rect styling and invokes a click action.
    /// </summary>
    [RunInEditor]
    public class ButtonComponent : Component, IFocusTarget, IAnchorSizeProvider {
        /// <summary>Optional immutable style propagated to the existing label component.</summary>
        [NativeOwnedMember] SystemTextStyle SystemTextStyleValue;
        /// <summary>Stores explicit glyph density independently of reference-canvas scaling.</summary>
        float FontScaleValue = 1f;
        /// <summary>Gets or sets a finite positive glyph scale; one preserves existing bitmap and system typography defaults.</summary>
        public float FontScale {
            get { return FontScaleValue; }
            set {
                if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f || value > 64f) { throw new ArgumentOutOfRangeException(nameof(value)); }
                FontScaleValue = value;
                if (TextComponent != null) { TextComponent.FontScale = value; }
                ApplyTextLayout();
            }
        }
        /// <summary>Gets or sets system typography for the existing label; set before attachment to create a button without a bitmap font.</summary>
        [ScenePersistenceIgnore]
        public SystemTextStyle SystemTextStyle {
            get { return SystemTextStyleValue; }
            set {
                if (ReferenceEquals(value, SystemTextStyleValue)) { return; }
                SystemTextStyle replacement = value == null ? null : new SystemTextStyle(value.Role, value.Weight, value.Rounded, value.PointSize);
                NativeOwnership.Release(ref SystemTextStyleValue);
                SystemTextStyleValue = replacement;
                if (TextComponent != null) { TextComponent.SystemTextStyle = value; }
                ApplyTextLayout();
            }
        }
        /// <summary>Releases the button-owned style snapshot independently of its existing child-label lifetime.</summary>
        public override void Dispose() {
            NativeOwnership.Release(ref SystemTextStyleValue);
            base.Dispose();
        }
        string Text;
        FontAsset FontValue;
        int2 SizeValue;
        Action OnClickAction;
        readonly float BorderThickness;
        /// <summary>
        /// Transparent fill used by buttons that should only show their background during interaction.
        /// </summary>
        static readonly byte4 TransparentBackgroundColor = new byte4(255, 255, 255, 0);
        /// <summary>
        /// Tracks whether the idle button background should be transparent until hovered or pressed.
        /// </summary>
        bool UsesHoverOnlyBackground;
        /// <summary>
        /// Tracks the rounded corners that should remain active on the backing shape.
        /// </summary>
        public RoundedRectCorners Corners { get; private set; }
        /// <summary>
        /// Color used when creating or updating the button label text component.
        /// </summary>
        byte4 ButtonTextColor;
        /// <summary>
        /// Corner radius applied to the rounded rectangle background.
        /// </summary>
        float CornerRadius;
        /// <summary>
        /// Cursor requested while the pointer hovers the button.
        /// </summary>
        PointerCursorKind HoverCursorKind;
        /// <summary>
        /// Fill color used while the button is idle and not focused.
        /// </summary>
        byte4 IdleFillColor;
        /// <summary>
        /// Fill color used while the button is hovered.
        /// </summary>
        byte4 HoverFillColor;
        /// <summary>
        /// Fill color used while the button is pressed.
        /// </summary>
        byte4 PressedFillColor;
        /// <summary>
        /// Fill color used while the button is focused but not hovered or pressed.
        /// </summary>
        byte4 FocusedFillColor;
        /// <summary>
        /// Border color used while the button is idle and not focused.
        /// </summary>
        byte4 IdleBorderColor;
        /// <summary>
        /// Border color used while the button is focused.
        /// </summary>
        byte4 FocusedBorderColor;

        // Child entities and components
        Entity TextEntity;
        RoundedRectComponent RoundedRect;
        TextComponent TextComponent;
        InteractableComponent InteractableComponent;

        // Current state
        bool IsHovering;
        bool IsPressed;

        /// <summary>
        /// Gets or sets the focus group that owns this button during keyboard traversal.
        /// </summary>
        public IFocusGroup FocusGroup { get; set; }

        /// <summary>
        /// Gets or sets the traversal order of this button within its focus group.
        /// </summary>
        public int TabIndex { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this button is the preferred entry target for its root group.
        /// </summary>
        public bool IsDefaultTarget { get; set; }

        /// <summary>
        /// Gets whether this button can currently receive keyboard focus.
        /// </summary>
        public bool CanReceiveFocus => Parent != null && Parent.IsHierarchyEnabled && InteractableComponent != null;

        /// <summary>
        /// Gets a value indicating whether this button is currently keyboard-focused.
        /// </summary>
        public bool IsKeyboardFocused { get; private set; }

        /// <summary>
        /// Gets the current button size.
        /// </summary>
        public int2 Size => SizeValue;

        /// <summary>
        /// Gets or sets the font used to render the button label.
        /// </summary>
        public FontAsset Font {
            get { return FontValue; }
            set {
                if (value == null) {
                    throw new ArgumentNullException(nameof(value));
                }

                FontValue = value;
                if (TextComponent != null) {
                    TextComponent.Font = FontValue;
                }

                ApplyTextLayout();
            }
        }

        /// <summary>
        /// Gets the size used by anchor components when the button host is pinned to a layout edge.
        /// </summary>
        public int2 AnchorSize => SizeValue;

        /// <summary>
        /// Raised when the pointer first enters the button during a hover interaction.
        /// </summary>
        public event Action Hovered;

        /// <summary>
        /// Creates a new button with text, size, font, and optional click action.
        /// </summary>
        /// <param name="text">Label text displayed on the button.</param>
        /// <param name="size">Button dimensions.</param>
        /// <param name="font">Font used to render the label.</param>
        /// <param name="onClickAction">Optional callback invoked on click.</param>
        /// <param name="borderThickness">Border thickness in pixels.</param>
        public ButtonComponent(
            string text,
            int2 size,
            FontAsset font,
            Action onClickAction = null,
            float borderThickness = 2f) {

            this.Text = text;
            this.SizeValue = size;
            this.FontValue = font;
            this.OnClickAction = onClickAction;
            this.BorderThickness = borderThickness;
            ButtonTextColor = ThemeManager.Colors.TextOnAccent;
            IdleFillColor = ThemeManager.Colors.AccentSecondary;
            HoverFillColor = ThemeManager.Colors.AccentPrimary;
            PressedFillColor = ThemeManager.Colors.AccentTertiary;
            FocusedFillColor = IdleFillColor;
            IdleBorderColor = ThemeManager.Colors.AccentTertiary;
            FocusedBorderColor = ThemeManager.Colors.AccentPrimary;
            Corners = RoundedRectCorners.All;
            UpdateCornerRadius();
        }

        /// <summary>
        /// Configures the button to render no idle background while preserving hover, pressed, and focus styling.
        /// </summary>
        public void UseHoverOnlyBackground() {
            UsesHoverOnlyBackground = true;
            UpdateButtonColor();
        }

        /// <summary>
        /// Sets the cursor displayed while the pointer hovers the button.
        /// </summary>
        /// <param name="cursor">Cursor shown on hover.</param>
        public void SetHoverCursor(PointerCursorKind cursor) {
            HoverCursorKind = cursor;

            if (InteractableComponent != null) {
                InteractableComponent.HoverCursor = cursor;
            }
        }

        /// <summary>
        /// Sets the color used by the button label text.
        /// </summary>
        /// <param name="color">Label color to render.</param>
        public void SetTextColor(byte4 color) {
            ButtonTextColor = color;

            if (TextComponent != null) {
                TextComponent.Color = color;
            }
        }

        /// <summary>
        /// Sets the label text displayed by the button.
        /// </summary>
        /// <param name="newText">New label text to render.</param>
        public void SetText(string newText) {
            Text = newText ?? string.Empty;

            if (TextComponent != null) {
                TextComponent.Text = Text;
            }
        }

        /// <summary>
        /// Sets the visual palette used for the button's idle, hover, pressed, and focused states.
        /// </summary>
        /// <param name="idleFillColor">Fill color used while idle and unfocused.</param>
        /// <param name="hoverFillColor">Fill color used while hovered.</param>
        /// <param name="pressedFillColor">Fill color used while pressed.</param>
        /// <param name="focusedFillColor">Fill color used while focused but not hovered or pressed.</param>
        /// <param name="idleBorderColor">Border color used while idle and unfocused.</param>
        /// <param name="focusedBorderColor">Border color used while focused.</param>
        public void SetVisualPalette(
            byte4 idleFillColor,
            byte4 hoverFillColor,
            byte4 pressedFillColor,
            byte4 focusedFillColor,
            byte4 idleBorderColor,
            byte4 focusedBorderColor) {
            IdleFillColor = idleFillColor;
            HoverFillColor = hoverFillColor;
            PressedFillColor = pressedFillColor;
            FocusedFillColor = focusedFillColor;
            IdleBorderColor = idleBorderColor;
            FocusedBorderColor = focusedBorderColor;
            UpdateButtonColor();
        }

        /// <summary>
        /// Configures the button background to render with square corners.
        /// </summary>
        public void UseSquareCorners() {
            Corners = RoundedRectCorners.None;
            CornerRadius = 0f;

            if (RoundedRect != null) {
                RoundedRect.Corners = Corners;
                RoundedRect.Radius = CornerRadius;
            }
        }

        /// <summary>
        /// Configures the button background to round only the top corners.
        /// </summary>
        public void UseTopCorners() {
            Corners = (RoundedRectCorners)((int)RoundedRectCorners.TopLeft + (int)RoundedRectCorners.TopRight);
            UpdateCornerRadius();

            if (RoundedRect != null) {
                RoundedRect.Corners = Corners;
                RoundedRect.Radius = CornerRadius;
            }
        }

        /// <summary>
        /// Overrides the rounded corner radius used by the button background.
        /// </summary>
        /// <param name="cornerRadius">Corner radius in pixels.</param>
        public void SetCornerRadius(float cornerRadius) {
            if (cornerRadius < 0f) {
                throw new ArgumentOutOfRangeException(nameof(cornerRadius), "Corner radius must not be negative.");
            }

            CornerRadius = cornerRadius;

            if (RoundedRect != null) {
                RoundedRect.Radius = CornerRadius;
            }
        }

        /// <summary>
        /// Updates the button bounds and reapplies the existing visual layout.
        /// </summary>
        /// <param name="newSize">New button dimensions.</param>
        public void SetSize(int2 newSize) {
            if (newSize.X < 1 || newSize.Y < 1) {
                throw new ArgumentOutOfRangeException(nameof(newSize), "Button size must be positive.");
            }

            if (SizeValue.X == newSize.X && SizeValue.Y == newSize.Y) { return; }
            SizeValue = newSize;
            if (Corners != RoundedRectCorners.None) {
                UpdateCornerRadius();
            }

            if (RoundedRect != null) {
                RoundedRect.Size = SizeValue;
                RoundedRect.Corners = Corners;
                RoundedRect.Radius = CornerRadius;
            }

            if (InteractableComponent != null) {
                InteractableComponent.Size = SizeValue;
                InteractableComponent.HoverCursor = HoverCursorKind;
            }

            if (TextEntity == null || TextComponent == null) {
                return;
            }

            ApplyTextLayout();
        }

        /// <summary>
        /// Creates child components and sets up interactivity when added to an entity. Visuals are created
        /// even while the owning entity is disabled, because nothing revisits this once the entity is enabled
        /// later; hierarchy enablement already keeps the disabled visuals from rendering or interacting.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);

            if (RoundedRect != null) return;

            // Create rounded rectangle background
            RoundedRect = new RoundedRectComponent();
            RoundedRect.Size = SizeValue;
            RoundedRect.Corners = Corners;
            RoundedRect.Radius = CornerRadius;
            RoundedRect.BorderThickness = BorderThickness;
            RoundedRect.FillColor = ThemeManager.Colors.AccentSecondary;
            RoundedRect.BorderColor = ThemeManager.Colors.AccentTertiary;
            entity.AddComponent(RoundedRect);
            UpdateButtonColor();

            // Create interactable component for mouse events
            InteractableComponent = new InteractableComponent();
            InteractableComponent.Size = SizeValue;
            InteractableComponent.HoverCursor = HoverCursorKind;
            InteractableComponent.CursorEvent += OnCursorEvent;
            entity.AddComponent(InteractableComponent);

            // Create text entity as child
            TextEntity = new Entity(OwnerCore ?? throw new InvalidOperationException("Button text requires an owning core."));
            TextEntity.LayerMask = entity.LayerMask;
            TextEntity.Enabled = true;
            TextEntity.InitComponents();

            if (entity.Children == null) {
                entity.InitChildren();
            }
            entity.AddChild(TextEntity);

            // Create text component
            TextComponent = new TextComponent();
            TextComponent.SystemTextStyle = SystemTextStyleValue;
            TextComponent.FontScale = FontScaleValue;
            TextComponent.Text = Text;
            TextComponent.Font = FontValue;
            TextComponent.Color = ButtonTextColor;
            TextComponent.Size = new int2(1, 1);
            TextEntity.AddComponent(TextComponent);

            ApplyTextLayout();
        }

        /// <summary>
        /// Clears transient hover, press, and focus state when hierarchy enablement changes.
        /// </summary>
        /// <param name="newEnabled">New enabled state.</param>
        public override void ParentEnabledChange(bool newEnabled) {
            base.ParentEnabledChange(newEnabled);

            if (!newEnabled) {
                IsHovering = false;
                IsPressed = false;
                SetTargetFocused(false);
            }
        }

        /// <summary>
        /// Clears transient interaction and keyboard-focus state when the button is removed.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentRemoved(Entity entity) {
            base.ComponentRemoved(entity);

            IsHovering = false;
            IsPressed = false;
            SetTargetFocused(false);
        }

        /// <summary>
        /// Returns true when the provided screen point lies inside the button bounds.
        /// </summary>
        /// <param name="x">Screen-space X coordinate to evaluate.</param>
        /// <param name="y">Screen-space Y coordinate to evaluate.</param>
        /// <returns>True when the point is inside the button.</returns>
        public bool ContainsScreenPoint(int x, int y) {
            if (Parent == null) {
                return false;
            }

            float3 position = Parent.Position;
            return x >= position.X &&
                   x < position.X + SizeValue.X &&
                   y >= position.Y &&
                   y < position.Y + SizeValue.Y;
        }

        /// <summary>
        /// Applies or clears the keyboard-focused visual state for the button.
        /// </summary>
        /// <param name="isFocused">True when the button should render as focused.</param>
        public void SetTargetFocused(bool isFocused) {
            if (IsKeyboardFocused == isFocused) {
                UpdateButtonColor();
                return;
            }

            IsKeyboardFocused = isFocused;
            UpdateButtonColor();
        }

        /// <summary>
        /// Returns true when the button should activate for the provided key.
        /// </summary>
        /// <param name="key">Activation key to evaluate.</param>
        /// <returns>True when Enter or Space should activate the button.</returns>
#if DESKTOP_PLATFORM
        public bool CanActivateWithKey(Keys key) {
            return key == Keys.Enter || key == Keys.Space;
        }

        /// <summary>
        /// Invokes the button action for supported keyboard activation keys.
        /// </summary>
        /// <param name="key">Activation key routed to the button.</param>
        public void ActivateFromKey(Keys key) {
            if (!CanActivateWithKey(key)) {
                return;
            }

            OnClickAction?.Invoke();
        }
#endif

        /// <summary>
        /// Handles cursor events to manage hover/press states and clicks.
        /// </summary>
        /// <param name="relPos">Relative pointer position.</param>
        /// <param name="delta">Pointer delta.</param>
        /// <param name="state">Pointer interaction state.</param>
        void OnCursorEvent(int2 relPos, int2 delta, PointerInteraction state) {
            switch (state) {
                case PointerInteraction.Hover:
                    if (!IsHovering) {
                        IsHovering = true;
                        UpdateButtonColor();
                        RaiseHovered();
                    }
                    break;

                case PointerInteraction.Press:
                    IsPressed = true;
                    UpdateButtonColor();
                    break;

                case PointerInteraction.Release:
                    if (IsPressed && IsHovering) {
                        // Trigger click action
                        OnClickAction?.Invoke();
                    }
                    IsPressed = false;
                    UpdateButtonColor();
                    break;

                case PointerInteraction.Leave:
                    // Pointer left the button's bounds
                    if (IsHovering || IsPressed) {
                        IsHovering = false;
                        IsPressed = false;
                        UpdateButtonColor();
                    }
                    break;

                case PointerInteraction.None:
                    // No-op under new semantics; retain state.
                    break;
            }
        }

        /// <summary>
        /// Updates the button fill color based on hover/pressed state.
        /// </summary>
        void UpdateButtonColor() {
            if (RoundedRect == null) return;

            RoundedRect.BorderColor = IsKeyboardFocused
                ? FocusedBorderColor
                : GetIdleBorderColor();

            if (IsPressed) {
                RoundedRect.FillColor = PressedFillColor;
            } else if (IsHovering) {
                RoundedRect.FillColor = HoverFillColor;
            } else if (IsKeyboardFocused) {
                RoundedRect.FillColor = FocusedFillColor;
            } else {
                RoundedRect.FillColor = GetIdleFillColor();
            }
        }

        /// <summary>
        /// Gets the fill color used when the button is neither hovered nor pressed.
        /// </summary>
        /// <returns>Transparent fill for hover-only buttons; normal accent fill otherwise.</returns>
        byte4 GetIdleFillColor() {
            if (UsesHoverOnlyBackground) {
                return TransparentBackgroundColor;
            }

            return IdleFillColor;
        }

        /// <summary>
        /// Gets the border color used when the button is not keyboard-focused.
        /// </summary>
        /// <returns>Transparent border for hover-only buttons; normal accent border otherwise.</returns>
        byte4 GetIdleBorderColor() {
            if (UsesHoverOnlyBackground) {
                return TransparentBackgroundColor;
            }

            return IdleBorderColor;
        }

        /// <summary>
        /// Recomputes the shared corner radius from the current button size.
        /// </summary>
        void UpdateCornerRadius() {
            CornerRadius = (float)(Math.Min((double)SizeValue.X, (double)SizeValue.Y) * 0.15d);
        }

        /// <summary>
        /// Raises the hover event when a listener is interested in pointer entry.
        /// </summary>
        void RaiseHovered() {
            if (Hovered != null) {
                Hovered();
            }
        }

        /// <summary>
        /// Recomputes the label size and position for the current button bounds.
        /// </summary>
        void ApplyTextLayout() {
            if (TextEntity == null || TextComponent == null) {
                return;
            }

            if (SystemTextStyleValue != null) {
                TextEntity.Position = new float3(0f, 0f, 0.1f);
                TextComponent.Size = SizeValue;
                TextComponent.Alignment = TextAlignment.Center;
                TextComponent.CenterSystemTextVertically = true;
                return;
            }
            TextComponent.CenterSystemTextVertically = false;
            TextComponent.Alignment = TextAlignment.Left;
            if (FontValue == null) { throw new InvalidOperationException("Button labels require a bitmap font or a system text style."); }
            var tight = FontValue.MeasureTight(Text);
            double lineHeight = Math.Max((double)FontValue.LineHeight * FontScaleValue, 1d);

            double px = ((double)SizeValue.X - tight.Width * FontScaleValue) / 2d;
            double py = ((double)SizeValue.Y - lineHeight) / 2d;
            px = Math.Round(px);
            py = Math.Round(py);

            TextEntity.Position = new float3((float)px, (float)py, 0.1f);
            TextComponent.Size = new int2((int)Math.Ceiling(tight.Width * FontScaleValue), (int)Math.Ceiling(lineHeight));
        }
    }
}
