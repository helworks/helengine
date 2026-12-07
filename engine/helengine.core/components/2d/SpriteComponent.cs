namespace helengine {
    /// <summary>
    /// Renders a textured quad using the 2D render manager.
    /// </summary>
    [RunInEditor]
    public class SpriteComponent : Component, ISpriteDrawable2D, IAnchorSizeProvider {
        /// <summary>Stores the last assigned Texture used to detect visual changes.</summary>
        RuntimeTexture TextureValue;

        /// <summary>Stores the last assigned SourceRect used to detect visual changes.</summary>
        float4 SourceRectValue;

        /// <summary>Stores the last assigned Size used to detect visual changes.</summary>
        int2 SizeValue;

        /// <summary>Stores the last assigned Pivot used to detect visual changes.</summary>
        float2 PivotValue;

        /// <summary>Stores the last assigned RotationRadians used to detect visual changes.</summary>
        float RotationRadiansValue;

        /// <summary>Stores the last assigned Color used to detect visual changes.</summary>
        byte4 ColorValue;

        /// <summary>
        /// Gets or sets the runtime texture to draw.
        /// </summary>
        public RuntimeTexture Texture {
            get { return TextureValue; }
            set {
                if (ReferenceEquals(TextureValue, value)) { return; }
                TextureValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets or sets the source rectangle sampled from the texture.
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
        /// Gets or sets the authored destination size of the sprite before entity-transform scale is applied.
        /// </summary>
        public int2 Size {
            get { return SizeValue; }
            set {
                if (SizeValue.X == value.X && SizeValue.Y == value.Y) { return; }
                SizeValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>Gets or sets the normalized point positioned at the entity origin; zero preserves top-left anchoring.</summary>
        public float2 Pivot {
            get { return PivotValue; }
            set {
                if (PivotValue.X == value.X && PivotValue.Y == value.Y) { return; }
                PivotValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>Gets or sets local rotation about the pivot, in radians, using the entity positive-Z convention.</summary>
        public float RotationRadians {
            get { return RotationRadiansValue; }
            set {
                if (RotationRadiansValue == value) { return; }
                RotationRadiansValue = value;
                InvalidateVisual2D();
            }
        }

        /// <summary>
        /// Gets the size used by anchor components when the sprite host participates in layout.
        /// </summary>
        public int2 AnchorSize => Size;

        /// <summary>
        /// Gets or sets the color tint applied to the sprite.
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
        /// Initializes a new sprite component with default source rect and color.
        /// </summary>
        public SpriteComponent() {
            SourceRect = new float4(0, 0, 1, 1);
            Color = new byte4(255, 255, 255, 255);
        }

        /// <summary>
        /// Registers the sprite with the render manager when added to an enabled entity.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);

            if (entity.IsHierarchyEnabled) {
                OwnerCore.ObjectManager.RegisterForRender2D(this);
            }
        }

        /// <summary>
        /// Unregisters the sprite from render queues when the component is removed from its entity.
        /// </summary>
        /// <param name="entity">Entity losing this sprite component.</param>
        public override void ComponentRemoved(Entity entity) {
            base.ComponentRemoved(entity);
            OwnerCore.ObjectManager.RemoveFromRender2D(this);
        }

        /// <summary>
        /// Registers or unregisters the sprite based on enabled state changes.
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
        /// Issues a draw call for this sprite through the 2D render manager.
        /// </summary>
        public virtual void Draw() {
            OwnerCore.RenderManager2D.DrawSprite(this);
        }
    }
}
