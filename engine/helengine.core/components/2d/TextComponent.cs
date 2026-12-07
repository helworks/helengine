namespace helengine {
    /// <summary>
    /// Renders text using a provided font asset via the 2D render manager.
    /// </summary>
    [RunInEditor]
    public class TextComponent : Component, ITextDrawable2D, IAnchorSizeProvider, ISystemTextDrawable2D {
        /// <summary>Stores the optional immutable system style; null preserves authored bitmap fonts.</summary>
        [NativeOwnedMember] SystemTextStyle SystemTextStyleValue;
        /// <summary>Stores the opt-in system raster clipping policy; bitmap fonts and unclipped authored defaults remain unchanged.</summary>
        bool ClipSystemTextToSizeValue;
        /// <summary>Runtime-only local raster-window origin used by scrolling controls; complete shaping and caret coordinates remain unchanged.</summary>
        internal float2 SystemTextRasterOrigin {
            get { return SystemTextRasterOriginValue; }
            set { if (SystemTextRasterOriginValue.X == value.X && SystemTextRasterOriginValue.Y == value.Y) { return; } SystemTextRasterOriginValue = value; MarkTextRenderStateDirty(); }
        }
        /// <summary>Stores SystemTextRasterOrigin for equality-based render invalidation.</summary>
        float2 SystemTextRasterOriginValue;
        /// <summary>Gets or sets whether system raster pixels are restricted to the local Size box while complete shaping and caret metrics remain available.</summary>
        [ScenePersistenceAppend(2)]
        public bool ClipSystemTextToSize {
            get { return ClipSystemTextToSizeValue; }
            set {
                if (ClipSystemTextToSizeValue == value) { return; }
                ClipSystemTextToSizeValue = value;
                MarkTextRenderStateDirty();
            }
        }
        /// <summary>Lets existing controls center current shaped line metrics on every draw, including system text-size changes.</summary>
        internal bool CenterSystemTextVertically {
            get { return CenterSystemTextVerticallyValue; }
            set { if (CenterSystemTextVerticallyValue == value) { return; } CenterSystemTextVerticallyValue = value; MarkTextRenderStateDirty(); }
        }
        /// <summary>Stores CenterSystemTextVertically for equality-based render invalidation.</summary>
        bool CenterSystemTextVerticallyValue;
        /// <summary>Gets or sets optional platform typography through the existing text renderer and viewport layout.</summary>
        [ScenePersistenceIgnore]
        [NativeBorrowedReturn]
        public SystemTextStyle SystemTextStyle {
            get { return SystemTextStyleValue; }
            set {
                if (ReferenceEquals(SystemTextStyleValue, value)) { return; }
                if (value != null && SystemTextStyleValue != null && value.Role == SystemTextStyleValue.Role
                    && value.Weight == SystemTextStyleValue.Weight && value.Rounded == SystemTextStyleValue.Rounded && value.PointSize == SystemTextStyleValue.PointSize) { return; }
                SystemTextStyle replacement = value == null ? null : new SystemTextStyle(value.Role, value.Weight, value.Rounded, value.PointSize);
                NativeOwnership.Release(ref SystemTextStyleValue);
                SystemTextStyleValue = replacement;
                MarkTextRenderStateDirty();
            }
        }
        /// <summary>Gets or restores a scene-persistence snapshot; the append-only slot preserves older bitmap-font scene payloads.</summary>
        [ScenePersistenceAppend(1)]
        [NativeOwnedReturn]
        public SystemTextSettings PersistedSystemTextStyle {
            get {
                if (SystemTextStyleValue == null) { return null; }
                return new SystemTextSettings {
                    Role = SystemTextStyleValue.Role,
                    Weight = SystemTextStyleValue.Weight,
                    Rounded = SystemTextStyleValue.Rounded,
                    PointSize = SystemTextStyleValue.PointSize
                };
            }
            set {
                SystemTextStyle replacement = value == null ? null : new SystemTextStyle(value.Role, value.Weight, value.Rounded, value.PointSize);
                NativeOwnership.Release(ref SystemTextStyleValue);
                SystemTextStyleValue = replacement;
                MarkTextRenderStateDirty();
            }
        }
        /// <summary>Gets borrowed shaped metrics valid only until the backend's next layout request or invalidation; callers must copy needed values immediately.</summary>
        [NativeBorrowedReturn]
        public ISystemTextLayout MeasureSystemText() {
            if (SystemTextStyleValue == null || OwnerCore == null || OwnerCore.RenderManager2D == null || OwnerCore.RenderManager2D.SystemTextBackend == null) {
                throw new NotSupportedException("System typography requires an attached component and a host system-text backend.");
            }
            if (ClipSystemTextToSizeValue) {
                return OwnerCore.RenderManager2D.SystemTextBackend.LayoutClipped(Text, SystemTextStyleValue, (float)FontScale, Size.X, WrapText, Alignment, new float4(SystemTextRasterOrigin.X, SystemTextRasterOrigin.Y, Size.X, Size.Y));
            }
            return OwnerCore.RenderManager2D.SystemTextBackend.Layout(Text, SystemTextStyleValue, (float)FontScale, Size.X, WrapText, Alignment);
        }
        /// <summary>Releases the component-owned immutable style before ordinary component teardown.</summary>
        public override void Dispose() {
            NativeOwnership.Release(ref SystemTextStyleValue);
            base.Dispose();
        }
        /// <summary>
        /// Stores the current text content so selection state can clamp itself when the text changes.
        /// </summary>
        string TextValue;
        /// <summary>
        /// Tracks whether the text can be selected by mouse or keyboard input.
        /// </summary>
        bool SelectionEnabledValue;
        /// <summary>
        /// Tracks whether the component currently owns keyboard focus for selection input.
        /// </summary>
        bool IsFocusedValue;
        /// <summary>
        /// Tracks whether a drag is currently extending the active text selection.
        /// </summary>
        bool IsSelectingTextValue;
        /// <summary>
        /// Fixed end of the current selection range.
        /// </summary>
        int SelectionAnchorPositionValue;
        /// <summary>
        /// Moving end of the current selection range.
        /// </summary>
        int CursorPositionValue;
        /// <summary>
        /// Child entity that renders the active selection highlight.
        /// </summary>
        Entity SelectionEntityValue;
        /// <summary>
        /// Rounded rectangle used to visualize the active selection range.
        /// </summary>
        RoundedRectComponent SelectionSpriteValue;
        /// <summary>
        /// Update component that polls input when selection is enabled.
        /// </summary>
        TextComponentSelectionUpdateComponent SelectionUpdateComponentValue;
        /// <summary>
        /// Uniform glyph scale applied during text layout, hit testing, and rendering.
        /// </summary>
        Real FontScaleValue;
        /// <summary>
        /// Selects native-pixel glyph rendering and the whole-pixel snapping applied to scaled outline and shadow offsets.
        /// </summary>
        TextNativePixelMode NativeFontPixelsValue;
        /// <summary>
        /// Stores the rotation applied during rendering.
        /// </summary>
        Real RotationValue;
        /// <summary>
        /// Stores the source rectangle within the font atlas or pre-rendered text texture.
        /// </summary>
        float4 SourceRectValue;
        /// <summary>
        /// Stores the authored layout size used for rendering and wrapping.
        /// </summary>
        int2 SizeValue;
        /// <summary>
        /// Stores the current glyph tint color.
        /// </summary>
        byte4 ColorValue;
        /// <summary>
        /// Stores the cardinal outline width applied around each rendered glyph.
        /// </summary>
        Real OutlineScaleValue;
        /// <summary>
        /// Stores the color used for the crisp cardinal outline glyph copies.
        /// </summary>
        byte4 OutlineColorValue;
        /// <summary>
        /// Stores the pixel-space offset applied to the shadow glyph copy.
        /// </summary>
        float2 ShadowOffsetValue;
        /// <summary>
        /// Stores the color used for the shadow glyph copy.
        /// </summary>
        byte4 ShadowColorValue;
        /// <summary>
        /// Stores whether the text renderer should wrap glyphs within the authored width.
        /// </summary>
        bool WrapTextValue;
        /// <summary>
        /// Stores the font asset used for text rendering.
        /// </summary>
        FontAsset FontValue;
        /// <summary>
        /// Stores the authored horizontal alignment used during rendering.
        /// </summary>
        TextAlignment AlignmentValue;
        /// <summary>
        /// Stores the monotonically increasing version that changes whenever render-relevant text state changes.
        /// </summary>
        int TextRenderStateVersionValue;
        /// <summary>
        /// Gets or sets an optional pre-rendered texture backing this text.
        /// </summary>
        [ScenePersistenceIgnore]
        public RuntimeTexture Texture {
            get { return TextureValue; }
            set { if (ReferenceEquals(TextureValue, value)) { return; } TextureValue = value; MarkTextRenderStateDirty(); }
        }
        /// <summary>Stores Texture for equality-based render invalidation.</summary>
        RuntimeTexture TextureValue;

        /// <summary>
        /// Gets or sets the rotation applied during rendering.
        /// </summary>
        public Real Rotation {
            get { return RotationValue; }
            set {
                if (RotationValue == value) {
                    return;
                }

                RotationValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the source rectangle within the backing texture.
        /// </summary>
        public float4 SourceRect {
            get { return SourceRectValue; }
            set {
                if (SourceRectValue.X == value.X
                    && SourceRectValue.Y == value.Y
                    && SourceRectValue.Z == value.Z
                    && SourceRectValue.W == value.W) {
                    return;
                }

                SourceRectValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the layout size of the rendered text.
        /// </summary>
        public int2 Size {
            get { return SizeValue; }
            set {
                if (SizeValue.X == value.X && SizeValue.Y == value.Y) {
                    return;
                }

                SizeValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets the local size used by anchored layout calculations.
        /// </summary>
        public int2 AnchorSize => Size;

        /// <summary>
        /// Gets or sets the color tint applied to the glyphs.
        /// </summary>
        public byte4 Color {
            get { return ColorValue; }
            set {
                if (ColorValue.X == value.X
                    && ColorValue.Y == value.Y
                    && ColorValue.Z == value.Z
                    && ColorValue.W == value.W) {
                    return;
                }

                ColorValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the non-negative pixel-space width of the four crisp cardinal outline copies.
        /// </summary>
        public Real OutlineScale {
            get { return OutlineScaleValue; }
            set {
                if (value < 0f) {
                    throw new ArgumentOutOfRangeException(nameof(value), "Outline scale cannot be negative.");
                }

                if (OutlineScaleValue == value) {
                    return;
                }

                OutlineScaleValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the color used by the crisp cardinal outline copies.
        /// </summary>
        public byte4 OutlineColor {
            get { return OutlineColorValue; }
            set {
                if (OutlineColorValue.X == value.X
                    && OutlineColorValue.Y == value.Y
                    && OutlineColorValue.Z == value.Z
                    && OutlineColorValue.W == value.W) {
                    return;
                }

                OutlineColorValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the pixel-space offset applied to the single crisp shadow copy.
        /// </summary>
        public float2 ShadowOffset {
            get { return ShadowOffsetValue; }
            set {
                if (ShadowOffsetValue.X == value.X && ShadowOffsetValue.Y == value.Y) {
                    return;
                }

                ShadowOffsetValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the color used by the crisp shadow copy.
        /// </summary>
        public byte4 ShadowColor {
            get { return ShadowColorValue; }
            set {
                if (ShadowColorValue.X == value.X
                    && ShadowColorValue.Y == value.Y
                    && ShadowColorValue.Z == value.Z
                    && ShadowColorValue.W == value.W) {
                    return;
                }

                ShadowColorValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the text content to render.
        /// </summary>
        public string Text {
            get { return TextValue; }
            set {
                string normalizedValue = value ?? "";
                if (string.Equals(TextValue, normalizedValue, StringComparison.Ordinal)) {
                    return;
                }

                TextValue = normalizedValue;
                ClampSelectionToTextLength();
                UpdateSelectionVisual();
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets whether the renderer should wrap text against the component width.
        /// </summary>
        public bool WrapText {
            get { return WrapTextValue; }
            set {
                if (WrapTextValue == value) {
                    return;
                }

                WrapTextValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the font asset used for rendering.
        /// </summary>
        public FontAsset Font {
            get { return FontValue; }
            set {
                if (ReferenceEquals(FontValue, value)) {
                    return;
                }

                FontValue = value;
                UpdateSelectionVisual();
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets the uniform glyph scale applied during rendering and interaction.
        /// </summary>
        public Real FontScale {
            get { return FontScaleValue; }
            set {
                if (NativeFontPixelsValue != TextNativePixelMode.Disabled && value != 1f) {
                    throw new ArgumentOutOfRangeException(nameof(value), "Native font pixels require a font scale of one.");
                }
                if (value <= 0f) {
                    throw new ArgumentOutOfRangeException(nameof(value), "Font scale must be greater than zero.");
                }

                if (FontScaleValue != value) {
                    FontScaleValue = value;
                    UpdateSelectionVisual();
                    MarkTextRenderStateDirty();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether the cooked font's pixels render at one-to-one size while its surrounding UI layout still follows the viewport,
        /// and how outline and shadow offsets snap to whole pixels in that case.
        /// Any mode other than <see cref="TextNativePixelMode.Disabled"/> resets font scale to one and rejects subsequent attempts to resize the glyphs.
        /// </summary>
        [ScenePersistenceAppend(0)]
        public TextNativePixelMode NativeFontPixels {
            get { return NativeFontPixelsValue; }
            set {
                if (NativeFontPixelsValue == value) {
                    return;
                }
                NativeFontPixelsValue = value;
                if (value != TextNativePixelMode.Disabled) {
                    FontScaleValue = 1f;
                }
                UpdateSelectionVisual();
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets or sets how glyphs are positioned horizontally inside the authored layout box.
        /// </summary>
        public TextAlignment Alignment {
            get { return AlignmentValue; }
            set {
                if (AlignmentValue == value) {
                    return;
                }

                AlignmentValue = value;
                MarkTextRenderStateDirty();
            }
        }

        /// <summary>
        /// Gets the monotonically increasing version that changes whenever render-relevant text state changes.
        /// </summary>
        public int TextRenderStateVersion {
            get { return TextRenderStateVersionValue; }
        }

        /// <summary>
        /// Gets or sets a value indicating whether scene packaging should bake this authored text into a sprite-backed runtime component.
        /// </summary>
        public bool ConvertTextToSprite {
            get { return ConvertTextToSpriteValue; }
            set { if (ConvertTextToSpriteValue == value) { return; } ConvertTextToSpriteValue = value; MarkTextRenderStateDirty(); }
        }
        /// <summary>Stores ConvertTextToSprite for equality-based render invalidation.</summary>
        bool ConvertTextToSpriteValue;

        /// <summary>
        /// Gets or sets a value indicating whether mouse and keyboard selection is enabled for this text component.
        /// </summary>
        public bool SelectionEnabled {
            get { return SelectionEnabledValue; }
            set {
                if (SelectionEnabledValue == value) {
                    return;
                }

                SelectionEnabledValue = value;
                if (!SelectionEnabledValue) {
                    IsFocusedValue = false;
                    IsSelectingTextValue = false;
                    ClearSelection();
                    if (SelectionEntityValue != null) {
                        SelectionEntityValue.Enabled = false;
                    }
                    UpdateSelectionVisual();
                    return;
                }

                if (Parent != null) {
                    EnsureSelectionInfrastructure(Parent);
                    if (SelectionEntityValue != null) {
                        SelectionEntityValue.Enabled = Parent.IsHierarchyEnabled;
                    }
                    UpdateSelectionVisual();
                }
            }
        }

        /// <summary>
        /// Gets whether the component currently has an active selection range.
        /// </summary>
        public bool HasSelection {
            get { return SelectionAnchorPositionValue != CursorPositionValue; }
        }

        /// <summary>
        /// Gets the first character index included in the active selection.
        /// </summary>
        public int SelectionStart {
            get { return RealMath.Min(SelectionAnchorPositionValue, CursorPositionValue); }
        }

        /// <summary>
        /// Gets the character index immediately after the active selection.
        /// </summary>
        public int SelectionEnd {
            get { return RealMath.Max(SelectionAnchorPositionValue, CursorPositionValue); }
        }

        /// <summary>
        /// Initializes a new text component with default values.
        /// </summary>
        public TextComponent() {
            TextValue = "";
            SelectionAnchorPositionValue = 0;
            CursorPositionValue = 0;
            TextRenderStateVersionValue = 1;
            Color = new byte4(255, 255, 255, 255);
            OutlineScaleValue = 0f;
            OutlineColorValue = new byte4(0, 0, 0, 0);
            ShadowOffsetValue = new float2(0f, 0f);
            ShadowColorValue = new byte4(0, 0, 0, 0);
            SourceRect = new float4(0, 0, 1, 1);
            WrapText = false;
            FontScaleValue = 1f;
            NativeFontPixelsValue = TextNativePixelMode.Disabled;
            Alignment = TextAlignment.Left;
            ConvertTextToSprite = false;
        }

        /// <summary>
        /// Registers the text drawable when added to an enabled entity.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentAdded(Entity entity) {
            if (SelectionEnabled) {
                EnsureSelectionInfrastructure(entity);
            }

            base.ComponentAdded(entity);

            if (entity.IsHierarchyEnabled) {
                OwnerCore.ObjectManager.RegisterForRender2D(this);
            }

            if (SelectionEnabled) {
                if (SelectionEntityValue != null) {
                    SelectionEntityValue.Enabled = entity.IsHierarchyEnabled;
                }
                UpdateSelectionVisual();
            }
        }

        /// <summary>
        /// Registers or unregisters the text based on enabled state changes.
        /// </summary>
        /// <param name="newEnabled">New enabled state.</param>
        public override void ParentEnabledChange(bool newEnabled) {
            base.ParentEnabledChange(newEnabled);

            if (newEnabled) {
                OwnerCore.ObjectManager.RegisterForRender2D(this);
            } else {
                OwnerCore.ObjectManager.RemoveFromRender2D(this);
                IsFocusedValue = false;
                IsSelectingTextValue = false;
            }

            if (SelectionEntityValue != null) {
                SelectionEntityValue.Enabled = newEnabled && SelectionEnabled;
            }

            UpdateSelectionVisual();
        }

        /// <summary>
        /// Removes any attached selection helper components when the text component is detached from an entity.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentRemoved(Entity entity) {
            base.ComponentRemoved(entity);
            OwnerCore.ObjectManager.RemoveFromRender2D(this);

            IsFocusedValue = false;
            IsSelectingTextValue = false;

            if (SelectionUpdateComponentValue != null && entity != null) {
                // Entity disposal removes components in reverse attachment
                // order. The selection helper can therefore already have
                // been detached before the text component receives its
                // removal callback; only ask the owner to remove it while
                // it is still attached, then always clear our reference.
                if (SelectionUpdateComponentValue.ParentUnsafe == entity) {
                    entity.RemoveComponent(SelectionUpdateComponentValue);
                }
                SelectionUpdateComponentValue = null;
            }

            if (SelectionEntityValue != null) {
                SelectionEntityValue.Enabled = false;
            }
        }

        /// <summary>
        /// Clears the current selection without moving the caret.
        /// </summary>
        public void ClearSelection() {
            SelectionAnchorPositionValue = CursorPositionValue;
            UpdateSelectionVisual();
        }

        /// <summary>
        /// Selects the entire text range.
        /// </summary>
        public void SelectAll() {
            SelectionAnchorPositionValue = 0;
            CursorPositionValue = TextValue.Length;
            UpdateSelectionVisual();
        }

        /// <summary>
        /// Ensures the selection overlay and update component exist when selection is enabled.
        /// </summary>
        /// <param name="entity">Entity that owns the text component.</param>
        void EnsureSelectionInfrastructure(Entity entity) {
            if (SelectionEntityValue == null) {
                if (entity.Children == null) {
                    entity.InitChildren();
                }

                SelectionEntityValue = new Entity(OwnerCore ?? throw new InvalidOperationException("Text selection requires an owning core."));
                SelectionEntityValue.LayerMask = entity.LayerMask;
                SelectionEntityValue.Enabled = false;
                SelectionEntityValue.InitComponents();
                SelectionEntityValue.InitChildren();
                entity.AddChild(SelectionEntityValue);

                SelectionSpriteValue = new RoundedRectComponent();
                SelectionSpriteValue.Radius = 2f;
                SelectionSpriteValue.BorderThickness = 0f;
                SelectionSpriteValue.FillColor = new byte4(
                    ThemeManager.Colors.AccentPrimary.X,
                    ThemeManager.Colors.AccentPrimary.Y,
                    ThemeManager.Colors.AccentPrimary.Z,
                    96);
                SelectionSpriteValue.BorderColor = SelectionSpriteValue.FillColor;
                SelectionEntityValue.AddComponent(SelectionSpriteValue);
            }

            if (SelectionUpdateComponentValue == null) {
                SelectionUpdateComponentValue = new TextComponentSelectionUpdateComponent(this);
                SelectionUpdateComponentValue.UpdateOrder = OwnerCore.ObjectManager.GetUpdateOrderForLayer(1);
                entity.AddComponent(SelectionUpdateComponentValue);
            }
        }

        /// <summary>
        /// Advances the render-state version so platform backends can skip re-submitting unchanged text data.
        /// </summary>
        void MarkTextRenderStateDirty() {
            InvalidateVisual2D();
            if (TextRenderStateVersionValue == int.MaxValue) {
                TextRenderStateVersionValue = 1;
                return;
            }

            TextRenderStateVersionValue++;
        }

        /// <summary>
        /// Updates the selection state so both ends stay within the current text bounds.
        /// </summary>
        void ClampSelectionToTextLength() {
            int textLength = TextValue.Length;
            if (CursorPositionValue < 0) {
                CursorPositionValue = 0;
            } else if (CursorPositionValue > textLength) {
                CursorPositionValue = textLength;
            }

            if (SelectionAnchorPositionValue < 0) {
                SelectionAnchorPositionValue = 0;
            } else if (SelectionAnchorPositionValue > textLength) {
                SelectionAnchorPositionValue = textLength;
            }
        }

        /// <summary>
        /// Resolves the current selection highlight geometry from the active text range.
        /// </summary>
        void UpdateSelectionVisual() {
            if (SelectionEntityValue == null || SelectionSpriteValue == null) {
                return;
            }

            if (!SelectionEnabled || Font == null || !HasSelection || string.IsNullOrEmpty(TextValue)) {
                SelectionEntityValue.LocalPosition = new float3(0f, 0f, -0.01f);
                SelectionSpriteValue.Size = new int2(0, 0);
                SelectionSpriteValue.FillColor = new byte4(
                    ThemeManager.Colors.AccentPrimary.X,
                    ThemeManager.Colors.AccentPrimary.Y,
                    ThemeManager.Colors.AccentPrimary.Z,
                    0);
                SelectionSpriteValue.BorderColor = SelectionSpriteValue.FillColor;
                return;
            }

            int selectionLineIndex = ResolveLineIndexFromTextIndex(SelectionStart);
            int selectionLineEndIndex = ResolveLineEndIndex(selectionLineIndex);
            RealEvaluation selectionStartX = ResolveTextWidthInLine(selectionLineIndex, ResolveLineStartIndex(selectionLineIndex), SelectionStart);
            RealEvaluation selectionWidth = ResolveTextWidthInLine(
                selectionLineIndex,
                SelectionStart,
                RealMath.Min(SelectionEnd, selectionLineEndIndex));
            RealEvaluation lineHeight = RealMath.Max((RealEvaluation)Font.LineHeight * GetResolvedFontScale(), 1.0);

            SelectionEntityValue.LocalPosition = new float3(
                (RealEvaluation)selectionStartX,
                (RealEvaluation)(selectionLineIndex * lineHeight),
                -0.01f);
            SelectionSpriteValue.Size = new int2(
                (int)RealMath.Ceiling(selectionWidth),
                (int)RealMath.Ceiling(lineHeight));
            SelectionSpriteValue.FillColor = new byte4(
                ThemeManager.Colors.AccentPrimary.X,
                ThemeManager.Colors.AccentPrimary.Y,
                ThemeManager.Colors.AccentPrimary.Z,
                96);
            SelectionSpriteValue.BorderColor = SelectionSpriteValue.FillColor;
        }

        /// <summary>
        /// Resolves the width of a substring using the configured font metrics.
        /// </summary>
        /// <param name="startIndex">First character index to include.</param>
        /// <param name="endIndex">Character index immediately after the last character to include.</param>
        /// <returns>Substring width in pixels.</returns>
        RealEvaluation ResolveTextWidth(int startIndex, int endIndex) {
            if (Font == null) {
                return 0.0;
            }

            int clampedStart = RealMath.Max(0, RealMath.Min(startIndex, TextValue.Length));
            int clampedEnd = RealMath.Max(0, RealMath.Min(endIndex, TextValue.Length));
            RealEvaluation width = 0.0;
            for (int index = clampedStart; index < clampedEnd; index++) {
                width += ResolveCharacterAdvance(TextValue[index]);
            }

            return width;
        }

        /// <summary>
        /// Resolves the width of one substring after clamping it to a specific text line.
        /// </summary>
        /// <param name="lineIndex">Zero-based line index that contains the measured range.</param>
        /// <param name="startIndex">First character index to include.</param>
        /// <param name="endIndex">Character index immediately after the last character to include.</param>
        /// <returns>Measured width in pixels for the requested range on the supplied line.</returns>
        RealEvaluation ResolveTextWidthInLine(int lineIndex, int startIndex, int endIndex) {
            int lineStartIndex = ResolveLineStartIndex(lineIndex);
            int lineEndIndex = ResolveLineEndIndex(lineIndex);
            int clampedStartIndex = RealMath.Max(lineStartIndex, RealMath.Min(startIndex, lineEndIndex));
            int clampedEndIndex = RealMath.Max(clampedStartIndex, RealMath.Min(endIndex, lineEndIndex));
            return ResolveTextWidth(clampedStartIndex, clampedEndIndex);
        }

        /// <summary>
        /// Resolves the advance width of one character using the configured font metrics.
        /// </summary>
        /// <param name="character">Character to measure.</param>
        /// <returns>Advance width in pixels.</returns>
        RealEvaluation ResolveCharacterAdvance(char character) {
            RealEvaluation fontScale = GetResolvedFontScale();
            if (character == '\r' || character == '\n') {
                return 0.0;
            }

            if (character == ' ') {
                return RealMath.Max((RealEvaluation)Font.FontInfo.SpaceWidth, 1.0) * fontScale;
            }

            FontChar glyph;
            if (Font.Characters != null && Font.Characters.TryGetValue(character, out glyph)) {
                if (glyph.AdvanceWidth > 0f) {
                    return glyph.AdvanceWidth * fontScale;
                }

                RealEvaluation sourceWidth = (RealEvaluation)glyph.SourceRect.Z;
                if (sourceWidth > 0.0) {
                    return sourceWidth * fontScale;
                }
            }

            return 1.0 * fontScale;
        }

        /// <summary>
        /// Returns whether the provided screen point lies within the rendered text bounds.
        /// </summary>
        /// <param name="x">Screen X coordinate to evaluate.</param>
        /// <param name="y">Screen Y coordinate to evaluate.</param>
        /// <returns>True when the point lies inside the text bounds.</returns>
        bool ContainsScreenPoint(int x, int y) {
            if (Parent == null || Font == null) {
                return false;
            }

            float3 position = Parent.Position;
            float2 textSize = Font.MeasureString(TextValue);
            RealEvaluation fontScale = GetResolvedFontScale();
            RealEvaluation textWidth = textSize.X * fontScale;
            RealEvaluation textHeight = textSize.Y * fontScale;

            return x >= position.X &&
                   x < position.X + textWidth &&
                   y >= position.Y &&
                   y < position.Y + textHeight;
        }

        /// <summary>
        /// Applies or clears keyboard focus for selection input.
        /// </summary>
        /// <param name="newFocused">True when the text component should accept selection input.</param>
        void SetFocusedState(bool newFocused) {
            if (IsFocusedValue == newFocused) {
                return;
            }

            IsFocusedValue = newFocused;
            IsSelectingTextValue = false;

            if (IsFocusedValue) {
                CursorPositionValue = TextValue.Length;
                SelectionAnchorPositionValue = CursorPositionValue;
            }
        }

        /// <summary>
        /// Handles a pointer press that may start a selection drag.
        /// </summary>
        /// <param name="pointerX">Pointer X coordinate in screen coordinates.</param>
        /// <param name="pointerY">Pointer Y coordinate in screen coordinates.</param>
        void HandleSelectionPress(int pointerX, int pointerY) {
            if (!SelectionEnabled || !ContainsScreenPoint(pointerX, pointerY)) {
                SetFocusedState(false);
                return;
            }

            SetFocusedState(true);
            int cursor = ResolveCursorPositionFromClick(pointerX, pointerY);
            CursorPositionValue = cursor;
            SelectionAnchorPositionValue = cursor;
            IsSelectingTextValue = true;
            UpdateSelectionVisual();
        }

        /// <summary>
        /// Continues an active drag selection while the pointer is held.
        /// </summary>
        /// <param name="pointerX">Pointer X coordinate in screen coordinates.</param>
        /// <param name="pointerY">Pointer Y coordinate in screen coordinates.</param>
        void HandleSelectionDrag(int pointerX, int pointerY) {
            if (!SelectionEnabled || !IsSelectingTextValue || Font == null) {
                return;
            }

            CursorPositionValue = ResolveCursorPositionFromClick(pointerX, pointerY);
            ClampSelectionToTextLength();
            UpdateSelectionVisual();
        }

        /// <summary>
        /// Ends an active drag selection.
        /// </summary>
        void HandleSelectionRelease() {
            IsSelectingTextValue = false;
        }

        /// <summary>
        /// Processes keyboard input for caret movement and selection shortcuts.
        /// </summary>
        void HandleSelectionKeyboardInput() {
#if DESKTOP_PLATFORM
            if (!SelectionEnabled || !IsFocusedValue) {
                return;
            }

            InputSystem input = OwnerCore.Input;
            bool isShiftPressed = input.IsKeyDown(Keys.LeftShift) || input.IsKeyDown(Keys.RightShift);
            bool isControlPressed = input.IsKeyDown(Keys.LeftControl) || input.IsKeyDown(Keys.RightControl);

            for (int i = 0; i < 255; i++) {
                Keys key = (Keys)i;
                if (!input.WasKeyPressed(key)) {
                    continue;
                }

                if (isControlPressed && key == Keys.A) {
                    SelectAll();
                } else if (key == Keys.Left) {
                    MoveCursorLeft(isShiftPressed);
                } else if (key == Keys.Right) {
                    MoveCursorRight(isShiftPressed);
                } else if (key == Keys.Home) {
                    MoveCursorToStart(isShiftPressed);
                } else if (key == Keys.End) {
                    MoveCursorToEnd(isShiftPressed);
                }
            }
#endif
        }

        /// <summary>
        /// Moves the caret one character to the left and optionally extends the selection.
        /// </summary>
        /// <param name="extendSelection">True to extend the current selection.</param>
        void MoveCursorLeft(bool extendSelection) {
            if (extendSelection) {
                if (!HasSelection) {
                    SelectionAnchorPositionValue = CursorPositionValue;
                }

                CursorPositionValue = RealMath.Max(0, CursorPositionValue - 1);
            } else if (HasSelection) {
                CursorPositionValue = SelectionStart;
                SelectionAnchorPositionValue = CursorPositionValue;
            } else {
                CursorPositionValue = RealMath.Max(0, CursorPositionValue - 1);
                SelectionAnchorPositionValue = CursorPositionValue;
            }

            UpdateSelectionVisual();
        }

        /// <summary>
        /// Moves the caret one character to the right and optionally extends the selection.
        /// </summary>
        /// <param name="extendSelection">True to extend the current selection.</param>
        void MoveCursorRight(bool extendSelection) {
            if (extendSelection) {
                if (!HasSelection) {
                    SelectionAnchorPositionValue = CursorPositionValue;
                }

                CursorPositionValue = RealMath.Min(TextValue.Length, CursorPositionValue + 1);
            } else if (HasSelection) {
                CursorPositionValue = SelectionEnd;
                SelectionAnchorPositionValue = CursorPositionValue;
            } else {
                CursorPositionValue = RealMath.Min(TextValue.Length, CursorPositionValue + 1);
                SelectionAnchorPositionValue = CursorPositionValue;
            }

            UpdateSelectionVisual();
        }

        /// <summary>
        /// Moves the caret to the beginning of the text and optionally extends the selection.
        /// </summary>
        /// <param name="extendSelection">True to extend the current selection.</param>
        void MoveCursorToStart(bool extendSelection) {
            if (extendSelection) {
                if (!HasSelection) {
                    SelectionAnchorPositionValue = CursorPositionValue;
                }

                CursorPositionValue = 0;
            } else {
                CursorPositionValue = 0;
                SelectionAnchorPositionValue = CursorPositionValue;
            }

            UpdateSelectionVisual();
        }

        /// <summary>
        /// Moves the caret to the end of the text and optionally extends the selection.
        /// </summary>
        /// <param name="extendSelection">True to extend the current selection.</param>
        void MoveCursorToEnd(bool extendSelection) {
            if (extendSelection) {
                if (!HasSelection) {
                    SelectionAnchorPositionValue = CursorPositionValue;
                }

                CursorPositionValue = TextValue.Length;
            } else {
                CursorPositionValue = TextValue.Length;
                SelectionAnchorPositionValue = CursorPositionValue;
            }

            UpdateSelectionVisual();
        }

        /// <summary>
        /// Resolves the caret position nearest to a mouse click.
        /// </summary>
        /// <param name="pointerX">Mouse X position in screen coordinates.</param>
        /// <param name="pointerY">Mouse Y position in screen coordinates.</param>
        /// <returns>Caret index that best matches the clicked position.</returns>
        int ResolveCursorPositionFromClick(int pointerX, int pointerY) {
            if (Font == null || Parent == null) {
                return 0;
            }

            if (string.IsNullOrEmpty(TextValue)) {
                return 0;
            }

            float3 textPosition = Parent.Position;
            RealEvaluation textX = RealMath.Max(0.0, (RealEvaluation)pointerX - textPosition.X);
            RealEvaluation textY = RealMath.Max(0.0, (RealEvaluation)pointerY - textPosition.Y);
            int lineIndex = ResolveLineIndexFromLocalY(textY);
            int lineStartIndex = ResolveLineStartIndex(lineIndex);
            int lineEndIndex = ResolveLineEndIndex(lineIndex);
            RealEvaluation cursorX = 0.0;
            for (int index = lineStartIndex; index < lineEndIndex; index++) {
                RealEvaluation advance = ResolveCharacterAdvance(TextValue[index]);
                if (textX < cursorX + (advance * 0.5)) {
                    return index;
                }

                cursorX += advance;
            }

            return lineEndIndex;
        }

        /// <summary>
        /// Resolves the zero-based line index addressed by one local pointer Y coordinate.
        /// </summary>
        /// <param name="localY">Pointer Y position relative to the text origin.</param>
        /// <returns>Line index that contains the pointer.</returns>
        int ResolveLineIndexFromLocalY(RealEvaluation localY) {
            RealEvaluation lineHeight = RealMath.Max((RealEvaluation)Font.LineHeight * GetResolvedFontScale(), 1.0);
            int lineIndex = (int)(localY / lineHeight);
            int maxLineIndex = RealMath.Max(0, ResolveLineCount() - 1);
            return RealMath.Max(0, RealMath.Min(lineIndex, maxLineIndex));
        }

        /// <summary>
        /// Resolves the uniform glyph scale used by layout, hit testing, and rendering.
        /// </summary>
        /// <returns>Positive glyph scale.</returns>
        RealEvaluation GetResolvedFontScale() {
            return RealMath.Max((RealEvaluation)FontScaleValue, 0.0001d);
        }

        /// <summary>
        /// Resolves the zero-based line index that contains the supplied text index.
        /// </summary>
        /// <param name="textIndex">Text index to resolve.</param>
        /// <returns>Zero-based line index that contains the requested text position.</returns>
        int ResolveLineIndexFromTextIndex(int textIndex) {
            int clampedIndex = RealMath.Max(0, RealMath.Min(textIndex, TextValue.Length));
            int lineIndex = 0;
            for (int index = 0; index < clampedIndex && index < TextValue.Length; index++) {
                if (TextValue[index] == '\n') {
                    lineIndex++;
                }
            }

            return lineIndex;
        }

        /// <summary>
        /// Resolves the first text index that belongs to the supplied line.
        /// </summary>
        /// <param name="lineIndex">Zero-based line index to inspect.</param>
        /// <returns>First text index on the requested line.</returns>
        int ResolveLineStartIndex(int lineIndex) {
            if (lineIndex <= 0) {
                return 0;
            }

            int currentLineIndex = 0;
            for (int index = 0; index < TextValue.Length; index++) {
                if (TextValue[index] != '\n') {
                    continue;
                }

                currentLineIndex++;
                if (currentLineIndex == lineIndex) {
                    return index + 1;
                }
            }

            return TextValue.Length;
        }

        /// <summary>
        /// Resolves the character index immediately after the last character on the supplied line.
        /// </summary>
        /// <param name="lineIndex">Zero-based line index to inspect.</param>
        /// <returns>Exclusive line-end index.</returns>
        int ResolveLineEndIndex(int lineIndex) {
            int lineStartIndex = ResolveLineStartIndex(lineIndex);
            for (int index = lineStartIndex; index < TextValue.Length; index++) {
                if (TextValue[index] == '\n') {
                    return index;
                }
            }

            return TextValue.Length;
        }

        /// <summary>
        /// Counts the number of visible lines in the current text content.
        /// </summary>
        /// <returns>Number of lines represented by the current text.</returns>
        int ResolveLineCount() {
            if (string.IsNullOrEmpty(TextValue)) {
                return 1;
            }

            int lineCount = 1;
            for (int index = 0; index < TextValue.Length; index++) {
                if (TextValue[index] == '\n') {
                    lineCount++;
                }
            }

            return lineCount;
        }

        /// <summary>
        /// Polls the active input state and forwards any selection interaction to this text component.
        /// </summary>
        internal void UpdateSelectionInput() {
#if DESKTOP_PLATFORM
            if (!SelectionEnabled || Parent == null || Font == null || !Parent.IsHierarchyEnabled) {
                return;
            }

            InputSystem input = OwnerCore.Input;
            if (input == null) {
                return;
            }

            int pointerX = input.GetMouseX();
            int pointerY = input.GetMouseY();
            if (input.WasMouseLeftButtonPressed()) {
                HandleSelectionPress(pointerX, pointerY);
            } else if (input.GetMouseLeftButtonState() == ButtonState.Pressed && IsSelectingTextValue) {
                HandleSelectionDrag(pointerX, pointerY);
            } else if (input.WasMouseLeftButtonReleased()) {
                HandleSelectionRelease();
            } else {
                HandleSelectionKeyboardInput();
            }
#endif
        }

        /// <summary>
        /// Issues a draw call for this text through the 2D render manager.
        /// </summary>
        public virtual void Draw() {
            if (Font == null) {
                return;
            }

            OwnerCore.RenderManager2D.DrawText(this);
        }

    }
}


