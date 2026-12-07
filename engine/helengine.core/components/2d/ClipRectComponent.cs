namespace helengine {
    /// <summary>
    /// Declares one rectangular clip region on an entity so descendant 2D drawables can be constrained during command building.
    /// </summary>
    [RunInEditor]
    public sealed class ClipRectComponent : Component, IClipRegion2D, IAnchorSizeProvider {
        /// <summary>Stores the clip extent independently of the descendants it constrains.</summary>
        int2 SizeValue;

        /// <summary>Adding an ancestor clip changes every affected descendant's visible geometry.</summary>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);
            OwnerCore.ObjectManager.InvalidateRender2D(ushort.MaxValue);
        }

        /// <summary>Removing a clip exposes previously clipped descendant pixels.</summary>
        public override void ComponentRemoved(Entity entity) {
            OwnerCore.ObjectManager.InvalidateRender2D(ushort.MaxValue);
            base.ComponentRemoved(entity);
        }

        /// <summary>
        /// Gets or sets the clip rectangle size in pixels.
        /// </summary>
        public int2 Size {
            get { return SizeValue; }
            set {
                if (value.X < 0 || value.Y < 0) {
                    throw new ArgumentOutOfRangeException(nameof(value), "Clip rectangle size must not be negative.");
                }

                if (SizeValue.X == value.X && SizeValue.Y == value.Y) { return; }
                SizeValue = value;
                if (Parent != null && Parent.IsHierarchyEnabled) { OwnerCore.ObjectManager.InvalidateRender2D(ushort.MaxValue); }
            }
        }

        /// <summary>
        /// Gets the clip rectangle size so child layout components can fill the clipped region.
        /// </summary>
        public int2 AnchorSize => SizeValue;

        /// <summary>
        /// Gets the resolved clip rectangle from the parent position and configured size.
        /// </summary>
        /// <returns>Resolved clip rectangle.</returns>
        public float4 GetClipRect() {
            if (Parent == null) {
                throw new InvalidOperationException("Clip rectangles require an attached parent entity.");
            }

            return new float4(Parent.Position.X, Parent.Position.Y, SizeValue.X, SizeValue.Y);
        }
    }
}
