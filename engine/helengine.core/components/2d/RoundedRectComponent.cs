namespace helengine {
    /// <summary>
    /// Renders a rounded rectangle shape using the 2D render manager.
    /// </summary>
    [RunInEditor]
    public class RoundedRectComponent : Component, IRoundedRectDrawable2D, IAnchorSizeProvider {
        /// <summary>Stores the last assigned Corners used to detect visual changes.</summary>
        RoundedRectCorners CornersValue;

        /// <summary>Stores the last assigned Rotation used to detect visual changes.</summary>
        Real RotationValue;

        /// <summary>Stores the last assigned Color used to detect visual changes.</summary>
        byte4 ColorValue;

        /// <summary>Stores the last assigned SourceRect used to detect visual changes.</summary>
        float4 SourceRectValue;

        /// <summary>Stores the last assigned Size used to detect visual changes.</summary>
        int2 SizeValue;

        /// <summary>Stores the last assigned Radius used to detect visual changes.</summary>
        Real RadiusValue;

        /// <summary>Stores the last assigned BorderThickness used to detect visual changes.</summary>
        Real BorderThicknessValue;

        /// <summary>Stores the last assigned FillColor used to detect visual changes.</summary>
        byte4 FillColorValue;

        /// <summary>Stores the last assigned BorderColor used to detect visual changes.</summary>
        byte4 BorderColorValue;

        /// <summary>
        /// Gets or sets the corners that remain rounded on this shape.
        /// </summary>
        public RoundedRectCorners Corners {
            get { return CornersValue; }
            set {
                if (CornersValue == value) { return; }
                CornersValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the rotation applied to the shape.
        /// </summary>
        public Real Rotation {
            get { return RotationValue; }
            set {
                if (RotationValue == value) { return; }
                RotationValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the fill color.
        /// </summary>
        public byte4 Color {
            get { return ColorValue; }
            set {
                if (ColorValue.X == value.X && ColorValue.Y == value.Y && ColorValue.Z == value.Z && ColorValue.W == value.W) { return; }
                ColorValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the texture source rectangle.
        /// </summary>
        public float4 SourceRect {
            get { return SourceRectValue; }
            set {
                if (SourceRectValue.X == value.X && SourceRectValue.Y == value.Y && SourceRectValue.Z == value.Z && SourceRectValue.W == value.W) { return; }
                SourceRectValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the destination size.
        /// </summary>
        public int2 Size {
            get { return SizeValue; }
            set {
                if (SizeValue.X == value.X && SizeValue.Y == value.Y) { return; }
                SizeValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets the local size used by anchored layout calculations.
        /// </summary>
        public int2 AnchorSize => Size;

        /// <summary>
        /// Gets or sets the corner radius.
        /// </summary>
        public Real Radius {
            get { return RadiusValue; }
            set {
                if (RadiusValue == value) { return; }
                RadiusValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the border thickness.
        /// </summary>
        public Real BorderThickness {
            get { return BorderThicknessValue; }
            set {
                if (BorderThicknessValue == value) { return; }
                BorderThicknessValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the fill color applied to the shape interior.
        /// </summary>
        public byte4 FillColor {
            get { return FillColorValue; }
            set {
                if (FillColorValue.X == value.X && FillColorValue.Y == value.Y && FillColorValue.Z == value.Z && FillColorValue.W == value.W) { return; }
                FillColorValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the border color applied to the outline.
        /// </summary>
        public byte4 BorderColor {
            get { return BorderColorValue; }
            set {
                if (BorderColorValue.X == value.X && BorderColorValue.Y == value.Y && BorderColorValue.Z == value.Z && BorderColorValue.W == value.W) { return; }
                BorderColorValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Initializes a new rounded rectangle with default styling.
        /// </summary>
        public RoundedRectComponent() {
            Size = new int2(64, 32);
            SourceRect = new float4(0, 0, 1, 1);
            Color = new byte4(255, 255, 255, 255);
            Radius = 8f;
            BorderThickness = 0f;
            FillColor = new byte4(255, 255, 255, 255);
            BorderColor = new byte4(0, 0, 0, 255);
            Corners = RoundedRectCorners.All;
        }

        /// <summary>
        /// Registers the shape with the render manager when added to an enabled entity.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);

            if (entity.IsHierarchyEnabled) {
                OwnerCore.ObjectManager.RegisterForRender2D(this);
            }
        }

        /// <summary>
        /// Unregisters the shape from render queues when the component is removed from its entity.
        /// </summary>
        /// <param name="entity">Entity losing this shape component.</param>
        public override void ComponentRemoved(Entity entity) {
            base.ComponentRemoved(entity);
            OwnerCore.ObjectManager.RemoveFromRender2D(this);
        }

        /// <summary>
        /// Registers or unregisters the shape based on enabled state changes.
        /// </summary>
        /// <param name="newEnabled">New enabled state.</param>
        public override void ParentEnabledChange(bool newEnabled) {
            base.ParentEnabledChange(newEnabled);

            if (newEnabled) {
                OwnerCore.ObjectManager.RegisterForRender2D(this);
            } else {
                OwnerCore.ObjectManager.RemoveFromRender2D(this);
            }
        }

        /// <summary>
        /// Issues a draw call for this shape through the 2D render manager.
        /// </summary>
        public virtual void Draw() {
            OwnerCore.RenderManager2D.DrawRoundedRect(this);
        }
    }
}
