namespace helengine {
    /// <summary>
    /// Ordered list of 2D drawables used for rendering.
    /// </summary>
    public sealed class RenderList2D : IRenderQueue2D, IDisposable {
        /// <summary>
        /// Backing list of drawables.
        /// </summary>
        readonly List<IDrawable2D> Items;

        /// <summary>
        /// Monotonically increasing revision used by render backends to invalidate cached queue output.
        /// </summary>
        int VersionValue;

        /// <summary>
        /// Initializes a new render list with the specified capacity.
        /// </summary>
        /// <param name="initialCapacity">Initial list capacity.</param>
        public RenderList2D(int initialCapacity) {
            if (initialCapacity < 0) {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity));
            }

            Items = new List<IDrawable2D>(initialCapacity);
            VersionValue = 1;
        }

        /// <summary>
        /// Gets the number of drawables in the list.
        /// </summary>
        public int Count { get { return Items.Count; } }

        /// <summary>
        /// Gets the current backing-list capacity reserved by the queue.
        /// </summary>
        public int Capacity { get { return Items.Capacity; } }

        /// <summary>
        /// Gets the current membership and ordering revision of this render queue.
        /// </summary>
        public int Version { get { SortByCurrentDepth(); return VersionValue; } }

        /// <summary>
        /// Gets the drawable at the specified index.
        /// </summary>
        /// <param name="index">Zero-based index.</param>
        public IDrawable2D this[int index] { get { SortByCurrentDepth(); return Items[index]; } }

        /// <summary>Reads an item after the caller has refreshed ordering through Version, avoiding repeated sorts in a batch.</summary>
        /// <param name="index">Index in the already-prepared queue.</param>
        /// <returns>Drawable at that ordered index.</returns>
        internal IDrawable2D GetPreparedDrawable(int index) {
            return Items[index];
        }

        /// <summary>
        /// Adds a drawable and defers depth ordering until the queue is consumed.
        /// </summary>
        /// <param name="drawable">Drawable to add.</param>
        public void Add(IDrawable2D drawable) {
            if (ContainsReference(drawable)) {
                return;
            }

            Items.Add(drawable);
            AdvanceVersion();
        }

        /// <summary>
        /// Removes every occurrence of a drawable by reference so duplicate queue entries cannot survive one unregister request.
        /// </summary>
        /// <param name="drawable">Drawable to remove.</param>
        /// <returns>True if the drawable was removed.</returns>
        public bool Remove(IDrawable2D drawable) {
            bool removed = false;
            for (int index = Items.Count - 1; index >= 0; index--) {
                if (!ReferenceEquals(Items[index], drawable)) {
                    continue;
                }

                Items.RemoveAt(index);
                removed = true;
            }

            if (removed) {
                AdvanceVersion();
            }

            return removed;
        }

        /// <summary>
        /// Removes all drawables from the list.
        /// </summary>
        public void Clear() {
            if (Items.Count <= 0) {
                return;
            }

            Items.Clear();
            AdvanceVersion();
        }

        /// <summary>
        /// Releases the native backing list used by this per-camera render queue.
        /// </summary>
        public void Dispose() {
            Items.Clear();
            NativeOwnership.Delete(Items);
        }

        /// <summary>
        /// Ensures the list can hold the desired number of entries.
        /// </summary>
        /// <param name="desiredCount">Desired total count.</param>
        public void EnsureCapacity(int desiredCount) {
            EnsureCapacity(desiredCount, false);
        }

        /// <summary>
        /// Ensures the list can hold the desired number of entries.
        /// </summary>
        /// <param name="desiredCount">Desired total count.</param>
        /// <param name="warnOnExpand">True to log when capacity grows.</param>
        public void EnsureCapacity(int desiredCount, bool warnOnExpand) {
            if (desiredCount <= Items.Capacity) {
                return;
            }

            int oldCap = Items.Capacity;
            Items.Capacity = desiredCount;
            if (warnOnExpand) {
                Logger.WriteWarning($"RenderList2D expanded from {oldCap} to {Items.Capacity}.");
            }
        }

        /// <summary>
        /// Visits drawables in render order.
        /// </summary>
        /// <param name="visitor">Visitor that processes each drawable.</param>
        public void VisitOrdered(IRenderVisitor2D visitor) {
            if (visitor == null) {
                throw new ArgumentNullException(nameof(visitor));
            }

            SortByCurrentDepth();
            for (int i = 0; i < Items.Count; i++) {
                visitor.Visit(Items[i]);
            }
        }

        /// <summary>
        /// Visits the order just prepared by Version without sorting it again. Only use this
        /// inside a read-only draw phase. Depth and hierarchy changes require a fresh Version.
        /// </summary>
        /// <param name="visitor">Consumer of each drawable in the prepared order.</param>
        /// <param name="version">Revision returned by Version before starting the draw phase.</param>
        /// <returns>False if the queue changed before or during traversal.</returns>
        public bool VisitPrepared(IRenderVisitor2D visitor, int version) {
            if (visitor == null) {
                throw new ArgumentNullException(nameof(visitor));
            }
            if (version != VersionValue) {
                return false;
            }

            for (int i = 0; i < Items.Count; i++) {
                visitor.Visit(Items[i]);
                if (version != VersionValue) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Checks the already ordered prefix across depth changes and hierarchy branches. At equal depth,
        /// advancing in the current child list proves the order without looking up both
        /// sibling indices for each pair. Nothing is retained across calls.
        /// </summary>
        /// <returns>The first index that still needs the full depth and hierarchy comparison.</returns>
        int OrderedSiblingPrefix() {
            if (Items.Count < 3 || Items[0] == null) {
                return 1;
            }

            Entity first = Items[0].Parent;
            if (first == null) {
                return 1;
            }

            int sibling = -1;
            Real depth = first.Position.Z;
            for (int index = 1; index < Items.Count; index++) {
                IDrawable2D drawable = Items[index];
                if (drawable == null) {
                    return index;
                }
                Entity current = drawable.Parent;
                if (current == null) {
                    return index;
                }

                Real currentDepth = current.Position.Z;
                int order = currentDepth.CompareTo(depth);
                if (order < 0) {
                    return index;
                } else if (order > 0) {
                    sibling = -1;
                } else {
                    Entity previous = Items[index - 1].Parent;
                    if (previous == null || ReferenceEquals(current, previous)) {
                        return index;
                    }
                    Entity parent = current.Parent;
                    if (parent == null || !ReferenceEquals(parent, previous.Parent)) {
                        if (RenderDepthOrder2D.CompareHierarchy(current, previous) < 0) {
                            return index;
                        }
                        sibling = -1;
                        continue;
                    }
                    List<Entity> siblings = parent.Children;
                    if (sibling < 0) {
                        sibling = siblings.IndexOf(previous);
                        if (sibling < 0) {
                            return index;
                        }
                    }
                    int siblingCount = siblings.Count;
                    sibling++;
                    while (sibling < siblingCount && !ReferenceEquals(siblings[sibling], current)) {
                        sibling++;
                    }
                    if (sibling == siblingCount) {
                        return index;
                    }
                }
                depth = currentDepth;
            }
            return Items.Count;
        }

        /// <summary>
        /// Refreshes stable depth/hierarchy order before consumption, including transform-only changes.
        /// </summary>
        void SortByCurrentDepth() {
            bool changed = false;
            for (int index = OrderedSiblingPrefix(); index < Items.Count; index++) {
                IDrawable2D candidate = Items[index];
                int insertionIndex = index;
                while (insertionIndex > 0 && RenderDepthOrder2D.CompareDrawables(candidate, Items[insertionIndex - 1]) < 0) {
                    Items[insertionIndex] = Items[insertionIndex - 1];
                    insertionIndex--;
                }
                if (insertionIndex != index) {
                    Items[insertionIndex] = candidate;
                    changed = true;
                }
            }
            if (changed) {
                AdvanceVersion();
            }
        }

        /// <summary>
        /// Determines whether the queue already contains the provided drawable reference.
        /// </summary>
        /// <param name="drawable">Drawable to locate.</param>
        /// <returns>True when the exact drawable instance is already queued; otherwise false.</returns>
        bool ContainsReference(IDrawable2D drawable) {
            for (int index = 0; index < Items.Count; index++) {
                if (ReferenceEquals(Items[index], drawable)) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Advances the queue revision while retaining a positive value after integer rollover.
        /// </summary>
        void AdvanceVersion() {
            if (VersionValue == int.MaxValue) {
                VersionValue = 1;
                return;
            }

            VersionValue++;
        }

    }
}
