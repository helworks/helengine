using helengine;

namespace helengine.core.tests {
    /// <summary>Records a prepared queue and optionally unregisters the current drawable inside its callback.</summary>
    sealed class PreparedQueueVisitor : IRenderVisitor2D {
        /// <summary>Drawables received in dispatch order.</summary>
        public List<IDrawable2D> Items { get; } = new List<IDrawable2D>();

        /// <summary>Queue to mutate during traversal when testing revision invalidation.</summary>
        public RenderList2D RemoveFrom { get; set; }

        /// <summary>Records the callback before any optional removal invalidates the visit.</summary>
        /// <param name="drawable">Next element in the prepared order.</param>
        public void Visit(IDrawable2D drawable) {
            Items.Add(drawable);
            RemoveFrom?.Remove(drawable);
        }
    }
}
