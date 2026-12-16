namespace helengine {
    /// <summary>
    /// Represents an object in the scene graph that can own components and children.
    /// </summary>
    public class Entity : IDisposable {
        bool IsEnabled;
        /// <summary>
        /// Runtime-only suppression state that is never serialized with the entity.
        /// </summary>
        bool IsRuntimeSuppressed;
        /// <summary>Runtime-only visibility state that suppresses drawable camera registrations.</summary>
        bool IsRenderSuppressed;
        bool IsStatic;
        bool IsInitializedValue;
        bool IsDisposing;
        bool IsDisposedValue;
        /// <summary>
        /// Core that owns this entity's object-manager and scene lifecycle.
        /// Captured at construction so a live entity never follows another
        /// core after it has been created.
        /// </summary>
        public Core OwnerCore { get; private set; }
        float3 PositionValue;
        float3 ScaleValue;
        float4 OrientationValue;
        /// <summary>
        /// Caches the composed world position so repeated reads do not walk the parent chain again.
        /// </summary>
        float3 CachedWorldPosition;
        /// <summary>
        /// Caches the composed world scale so repeated reads do not walk the parent chain again.
        /// </summary>
        float3 CachedWorldScale;
        /// <summary>
        /// Caches the composed world orientation so repeated reads do not walk the parent chain again.
        /// </summary>
        float4 CachedWorldOrientation;
        /// <summary>
        /// Tracks whether the cached world transform still matches this entity's local transform and its ancestor chain.
        /// </summary>
        bool WorldTransformCacheIsValid;
        /// <summary>Retains exact affine composition, including shear, until this hierarchy's transforms change.</summary>
        float4x4 CachedWorldTransformMatrix;
        /// <summary>Tracks the independently lazy matrix cache without forcing decomposed-property calculation.</summary>
        bool WorldTransformMatrixCacheIsValid;
        ushort LayerMaskValue;
        /// <summary>
        /// Stores the component container owned and released by this entity. Its entries are aliases;
        /// this entity explicitly detaches, disposes and deletes components in lifecycle order.
        /// </summary>
        [NativeOwnedMember]
        List<Component> ComponentsValue;
        /// <summary>
        /// Stores the child-entity container owned and released by this entity. Its entries are aliases;
        /// child lifetime ends through explicit hierarchy disposal rather than collection removal.
        /// </summary>
        [NativeOwnedMember]
        List<Entity> ChildrenValue;
        /// <summary>
        /// Caches the attached scene-entity id metadata component so per-frame diagnostics resolve the authored id with a field read instead of a component scan.
        /// </summary>
        SceneEntityRuntimeIdComponent CachedSceneEntityRuntimeIdComponent;

        /// <summary>
        /// Initializes an entity against an explicit owning core.
        /// </summary>
        /// <param name="ownerCore">Core whose object manager owns the entity.</param>
        public Entity(Core ownerCore) {
            OwnerCore = ownerCore ?? throw new ArgumentNullException(nameof(ownerCore));
            IsEnabled = true;
            Orientation = float4.Identity;
            Scale = float3.One;
            LayerMask = 0b00000001;

            OwnerCore.ObjectManager.RegisterEntity(this);
        }

        /// <summary>
        /// Gets or sets the local position relative to the parent and resolves world position through parent transforms.
        /// </summary>
        public virtual float3 Position {
            get {
                ThrowIfDisposed();
                EnsureWorldTransformCache();
                return CachedWorldPosition;
            }
            set {
                ThrowIfDisposed();
                if (PositionValue == value) { return; }
                PositionValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets or sets the uncomposed local position stored on the entity.
        /// </summary>
        public float3 LocalPosition {
            get {
                ThrowIfDisposed();
                return PositionValue;
            }
            set {
                ThrowIfDisposed();
                if (PositionValue == value) { return; }
                PositionValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets or sets the scale of the entity. Multiplies with parent scale when present.
        /// </summary>
        public float3 Scale {
            get {
                ThrowIfDisposed();
                EnsureWorldTransformCache();
                return CachedWorldScale;
            }
            set {
                ThrowIfDisposed();
                if (ScaleValue == value) { return; }
                ScaleValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets or sets the uncomposed local scale stored on the entity.
        /// </summary>
        public float3 LocalScale {
            get {
                ThrowIfDisposed();
                return ScaleValue;
            }
            set {
                ThrowIfDisposed();
                if (ScaleValue == value) { return; }
                ScaleValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets or sets the orientation quaternion. Multiplies with parent orientation when present.
        /// </summary>
        public float4 Orientation {
            get {
                ThrowIfDisposed();
                EnsureWorldTransformCache();
                return CachedWorldOrientation;
            }
            set {
                ThrowIfDisposed();
                if (OrientationValue.X == value.X && OrientationValue.Y == value.Y && OrientationValue.Z == value.Z && OrientationValue.W == value.W) { return; }
                OrientationValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets or sets the uncomposed local orientation stored on the entity.
        /// </summary>
        public float4 LocalOrientation {
            get {
                ThrowIfDisposed();
                return OrientationValue;
            }
            set {
                ThrowIfDisposed();
                if (OrientationValue.X == value.X && OrientationValue.Y == value.Y && OrientationValue.Z == value.Z && OrientationValue.W == value.W) { return; }
                OrientationValue = value;
                InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Gets the exact local affine transform matrix composed from the stored local scale, local orientation, and local position.
        /// </summary>
        public float4x4 LocalTransformMatrix {
            get {
                ThrowIfDisposed();
                return CreateTransformMatrix(LocalPosition, LocalScale, LocalOrientation);
            }
        }

        /// <summary>
        /// Gets the cached exact world affine matrix; recomposes changed local transforms through the full parent chain lazily.
        /// </summary>
        public float4x4 WorldTransformMatrix {
            get {
                ThrowIfDisposed();
                if (!WorldTransformMatrixCacheIsValid) {
                    CachedWorldTransformMatrix = LocalTransformMatrix;
                    if (Parent != null) {
                        float4x4 parentWorldTransform = Parent.WorldTransformMatrix;
                        float4x4 localTransform = CachedWorldTransformMatrix;
                        if (!CanKeepPlanarMatrix(ref localTransform, ref parentWorldTransform)) {
                            float4x4.Multiply(ref localTransform, ref parentWorldTransform, out CachedWorldTransformMatrix);
                        }
                    }
                    WorldTransformMatrixCacheIsValid = true;
                }
                return CachedWorldTransformMatrix;
            }
        }

        /// <summary>Checks the actual composed parent matrix, including inherited shear and reflection.</summary>
        /// <param name="local">Local affine matrix being composed.</param>
        /// <param name="parent">World matrix of the parent.</param>
        /// <returns>True when multiplying a finite planar matrix by the parent cannot change it.</returns>
        static bool CanKeepPlanarMatrix(ref float4x4 local, ref float4x4 parent) {
            return local.M13 == 0f && local.M23 == 0f && local.M31 == 0f && local.M32 == 0f &&
                parent.M41 == 0f && parent.M42 == 0f && parent.M43 == 0f && parent.M44 == 1f &&
                parent.M11 == 1f && parent.M12 == 0f && parent.M13 == 0f && parent.M14 == 0f &&
                parent.M21 == 0f && parent.M22 == 1f && parent.M23 == 0f && parent.M24 == 0f &&
                parent.M31 == 0f && parent.M32 == 0f && parent.M33 == 1f && parent.M34 == 0f &&
                RealEvaluation.IsFinite(local.M11) && RealEvaluation.IsFinite(local.M12) &&
                RealEvaluation.IsFinite(local.M21) && RealEvaluation.IsFinite(local.M22) &&
                RealEvaluation.IsFinite(local.M33) && RealEvaluation.IsFinite(local.M41) &&
                RealEvaluation.IsFinite(local.M42) && RealEvaluation.IsFinite(local.M43);
        }

        /// <summary>
        /// Gets the parent entity when part of a hierarchy.
        /// </summary>
        public Entity Parent { get; private set; }

        /// <summary>
        /// Gets the raw parent entity for internal lifecycle flows that must inspect ownership without triggering disposed-object guards.
        /// </summary>
        internal Entity ParentUnsafe => Parent;

        /// <summary>
        /// Gets or sets the layer mask used for filtering rendering and input.
        /// </summary>
        public ushort LayerMask {
            get {
                ThrowIfDisposed();
                return LayerMaskValue;
            }
            set {
                ThrowIfDisposed();
                if (LayerMaskValue == value) { return; }
                LayerMaskValue = value;
                RefreshRenderRegistrations();
            }
        }

        /// <summary>
        /// Gets the authored scene-entity id carried by the attached scene-entity id metadata component, or <c>0</c> when the entity carries no such component.
        /// </summary>
        public uint SceneEntityRuntimeId {
            get {
                if (CachedSceneEntityRuntimeIdComponent == null) {
                    return 0u;
                }

                return CachedSceneEntityRuntimeIdComponent.SceneEntityId;
            }
        }

        /// <summary>
        /// Gets the list of components attached to this entity.
        /// </summary>
        public List<Component> Components {
            get {
                ThrowIfDisposed();
                return ComponentsValue;
            }
        }

        /// <summary>
        /// Gets the list of child entities owned by this entity.
        /// </summary>
        public List<Entity> Children {
            get {
                ThrowIfDisposed();
                return ChildrenValue;
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether the entity is enabled.
        /// </summary>
        public bool Enabled {
            get {
                ThrowIfDisposed();
                return IsEnabled;
            }
            set {
                ThrowIfDisposed();
                bool wasHierarchyEnabled = IsHierarchyEnabled;
                if (IsEnabled != value) {
                    IsEnabled = value;
                    bool isHierarchyEnabled = IsHierarchyEnabled;
                    if (wasHierarchyEnabled != isHierarchyEnabled) {
                        ParentEnabledChange(isHierarchyEnabled);
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets a runtime-only suppression that behaves like disabling the entity without touching the authored
        /// enabled state; it is never serialized, so host tooling such as the editor can hide platform-excluded content.
        /// </summary>
        public bool RuntimeSuppressed {
            get {
                ThrowIfDisposed();
                return IsRuntimeSuppressed;
            }
            set {
                ThrowIfDisposed();
                bool wasHierarchyEnabled = IsHierarchyEnabled;
                if (IsRuntimeSuppressed != value) {
                    IsRuntimeSuppressed = value;
                    bool isHierarchyEnabled = IsHierarchyEnabled;
                    if (wasHierarchyEnabled != isHierarchyEnabled) {
                        ParentEnabledChange(isHierarchyEnabled);
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets runtime-only render suppression without disabling component updates or scene participation.
        /// </summary>
        public bool RenderSuppressed {
            get {
                ThrowIfDisposed();
                return IsRenderSuppressed;
            }
            set {
                ThrowIfDisposed();
                if (IsRenderSuppressed == value) {
                    return;
                }

                IsRenderSuppressed = value;
                RefreshRenderRegistrations();
            }
        }

        /// <summary>
        /// Gets whether this entity or one of its ancestors suppresses drawable rendering.
        /// </summary>
        public bool IsRenderHierarchySuppressed {
            get {
                ThrowIfDisposed();
                Entity current = this;
                while (current != null) {
                    if (current.IsRenderSuppressed) {
                        return true;
                    }

                    current = current.Parent;
                }

                return false;
            }
        }

        /// <summary>
        /// Gets a value indicating whether this entity is effectively enabled after combining its local state, runtime
        /// suppression, and all parents.
        /// </summary>
        public bool IsHierarchyEnabled {
            get {
                ThrowIfDisposed();
                if (!IsEnabled || IsRuntimeSuppressed) {
                    return false;
                }

                if (Parent == null) {
                    return true;
                }

                return Parent.IsHierarchyEnabled;
            }
        }

        /// <summary>
        /// Gets a value indicating whether this entity hierarchy has completed component initialization.
        /// </summary>
        public bool IsInitialized {
            get {
                ThrowIfDisposed();
                return IsInitializedValue;
            }
        }

        /// <summary>
        /// Gets whether disposal completed and the entity should reject further public use.
        /// </summary>
        /// <summary>
        /// Gets whether disposal completed and the entity should reject further public use.
        /// </summary>
        public bool IsDisposed => IsDisposedValue;

        /// <summary>
        /// Gets or sets a value indicating whether the entity is static.
        /// </summary>
        public bool Static {
            get {
                ThrowIfDisposed();
                return IsStatic;
            }
            set {
                ThrowIfDisposed();
                if (IsStatic != value) {
                    ParentStaticChange(value);
                }
                IsStatic = value;
            }
        }

        /// <summary>
        /// Initializes the children collection for this entity.
        /// </summary>
        public void InitChildren() {
            ThrowIfDisposed();
            if (ChildrenValue != null) {
                throw new InvalidOperationException("Children collection has already been initialized.");
            }

            NativeOwnership.Release(ref ChildrenValue);
            ChildrenValue = new List<Entity>();
        }

        /// <summary>
        /// Adds a child entity, enforcing that it does not already have a parent.
        /// </summary>
        /// <param name="entity">Child entity to add.</param>
        public void AddChild([NativeTakesOwnership] Entity entity) {
            ThrowIfDisposed();
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            }

            entity.ThrowIfDisposed();
            if (ChildrenValue == null) {
                throw new InvalidOperationException("Children collection has not been initialized.");
            }
            if (ReferenceEquals(entity, this)) {
                throw new InvalidOperationException("An entity cannot be parented to itself.");
            }
            if (entity.Parent != null) {
                throw new InvalidOperationException("Entity already has a parent.");
            }
            if (WouldCreateHierarchyCycle(entity)) {
                throw new InvalidOperationException("Adding the supplied child would create a hierarchy cycle.");
            }
            if (!ReferenceEquals(entity.OwnerCore, OwnerCore)) {
                throw new InvalidOperationException("Parent and child entities must belong to the same owning core.");
            }

            bool wasHierarchyEnabled = entity.IsHierarchyEnabled;
            entity.Parent = this;
            entity.InvalidateWorldTransformCache();
            RetainChildReference(entity);
            ViewportLayoutInvalidation.AfterAttach(entity);
            if (IsInitializedValue && !entity.IsInitialized) {
                ViewportLayoutInvalidation.InitializeIncomingSubtree(entity);
            }
            if (wasHierarchyEnabled && entity.IsHierarchyEnabled) {
                entity.RefreshRenderRegistrations();
            }
            bool isHierarchyEnabled = entity.IsHierarchyEnabled;
            if (wasHierarchyEnabled != isHierarchyEnabled) {
                entity.ParentEnabledChange(isHierarchyEnabled);
            }
        }

        /// <summary>
        /// Stores a child alias without giving the native container a second destruction responsibility.
        /// The parent owns the child's lifecycle and performs final disposal explicitly.
        /// </summary>
        /// <param name="entity">Child whose lifetime is governed by this parent until it is detached.</param>
        void RetainChildReference([NativeRetainsBorrow] Entity entity) {
            ChildrenValue.Add(entity);
        }

        /// <summary>
        /// Returns whether attaching the supplied entity as a direct child would create a parent-cycle in the current hierarchy.
        /// </summary>
        /// <param name="entity">Prospective child entity to validate.</param>
        /// <returns>True when the supplied child already owns this entity somewhere in its ancestor chain; otherwise false.</returns>
        bool WouldCreateHierarchyCycle(Entity entity) {
            Entity current = this;
            while (current != null) {
                if (ReferenceEquals(current, entity)) {
                    return true;
                }

                current = current.Parent;
            }

            return false;
        }

        /// <summary>
        /// Removes one direct child entity from this hierarchy without disposing it and updates its effective hierarchy-enabled state.
        /// </summary>
        /// <param name="entity">Child entity to remove.</param>
        public void RemoveChild(Entity entity) {
            ThrowIfDisposed();
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            } else if (ChildrenValue == null) {
                throw new InvalidOperationException("Children collection has not been initialized.");
            } else if (entity.Parent != this) {
                throw new InvalidOperationException("Entity is not parented to this parent.");
            }

            bool wasHierarchyEnabled = entity.IsHierarchyEnabled;
            ViewportLayoutInvalidation.BeforeDetach(entity);
            if (!ChildrenValue.Remove(entity)) {
                throw new InvalidOperationException("Entity could not be removed from the child collection.");
            }

            entity.Parent = null;
            ViewportLayoutInvalidation.RefreshBindings(entity);
            entity.InvalidateWorldTransformCache();
            if (!ShouldSuppressRegistrationRefreshForDetachment(entity) && wasHierarchyEnabled && entity.IsHierarchyEnabled) {
                entity.RefreshRenderRegistrations();
            }
            bool isHierarchyEnabled = entity.IsHierarchyEnabled;
            if (wasHierarchyEnabled != isHierarchyEnabled) {
                entity.ParentEnabledChange(isHierarchyEnabled);
            }
        }

        /// <summary>
        /// Initializes the component collection for this entity.
        /// </summary>
        public void InitComponents() {
            ThrowIfDisposed();
            if (ComponentsValue != null) {
                throw new InvalidOperationException("Component collection has already been initialized.");
            }

            NativeOwnership.Release(ref ComponentsValue);
            ComponentsValue = new List<Component>();
        }

        /// <summary>
        /// Adds a component to the entity and triggers its attach callback.
        /// </summary>
        /// <param name="comp">Component to add.</param>
        public void AddComponent([NativeTakesOwnership] Component comp) {
            ThrowIfDisposed();
            if (comp == null) {
                throw new ArgumentNullException(nameof(comp));
            }

            comp.ThrowIfDisposed();
            if (ComponentsValue == null) {
                throw new InvalidOperationException("Components collection has not been initialized.");
            }
            if (comp.ParentUnsafe != null) {
                throw new InvalidOperationException("Component is already attached to an entity.");
            }

            ViewportLayoutInvalidation.BeforeAttach(this, comp);
            RetainComponentReference(comp);
            comp.AttachToEntity(this);
            if (comp is SceneEntityRuntimeIdComponent) {
                RefreshCachedSceneEntityRuntimeIdComponent();
            }

            if (ComponentExecutionPolicy.ShouldRunComponentLifecycle(comp, this)) {
                comp.ComponentAdded(this);
                if (IsInitializedValue) {
                    comp.ComponentInitialized(this);
                }
            }
            ViewportLayoutInvalidation.AfterAttach(comp);
        }

        /// <summary>
        /// Stores a component alias while leaving removal callbacks and final destruction under this entity's control.
        /// The native list must not delete a component when the public detach-only operation removes it.
        /// </summary>
        /// <param name="comp">Component whose lifecycle is owned by this entity until it is detached.</param>
        void RetainComponentReference([NativeRetainsBorrow] Component comp) {
            ComponentsValue.Add(comp);
        }

        /// <summary>
        /// Marks this entity hierarchy as fully materialized and notifies all eligible components once.
        /// </summary>
        public void InitializeHierarchy() {
            ThrowIfDisposed();
            if (IsInitialized) {
                return;
            }

            IsInitializedValue = true;
            if (ComponentsValue != null) {
                for (int i = 0; i < ComponentsValue.Count; i++) {
                    Component component = ComponentsValue[i];
                    if (!ComponentExecutionPolicy.ShouldRunComponentLifecycle(component, this)) {
                        continue;
                    }

                    component.ComponentInitialized(this);
                }
            }

            if (ChildrenValue != null) {
                for (int i = 0; i < ChildrenValue.Count; i++) {
                    ChildrenValue[i].InitializeHierarchy();
                }
            }
        }

        /// <summary>Begins resumable initialization without recursively initializing children; callbacks are advanced by the scene loader.</summary>
        internal void BeginSceneInitialization() {
            ThrowIfDisposed();
            IsInitializedValue = true;
        }

        /// <summary>Runs one eligible initialization callback while the loading root remains runtime-suppressed.</summary>
        /// <param name="componentIndex">Index of the component to initialize.</param>
        internal void InitializeSceneComponent(int componentIndex) {
            Component component = ComponentsValue[componentIndex];
            if (ComponentExecutionPolicy.ShouldRunComponentLifecycle(component, this)) {
                component.ComponentInitialized(this);
            }
        }

        /// <summary>Removes one owned component, completes its detach callbacks, then disposes and releases that detached native object.</summary>
        /// <param name="comp">Component currently owned by this entity; attachment and identity are validated by RemoveComponent.</param>
        public void RemoveAndDisposeComponent(Component comp) {
            RemoveComponent(comp);
            NativeOwnership.DisposeAndDelete(comp);
        }

        /// <summary>
        /// Removes one component from the entity and triggers its detach callback.
        /// </summary>
        /// <param name="comp">Component to remove.</param>
        public void RemoveComponent(Component comp) {
            ThrowIfDisposed();
            if (comp == null) {
                throw new ArgumentNullException(nameof(comp));
            } else if (ComponentsValue == null) {
                throw new InvalidOperationException("Components collection has not been initialized.");
            } else if (comp.ParentUnsafe != this) {
                throw new InvalidOperationException("Component is not attached to this entity.");
            }

            ViewportLayoutInvalidation.BeforeDetach(comp);
            if (!ComponentsValue.Remove(comp)) {
                throw new InvalidOperationException("Component could not be removed from the component collection.");
            }

            if (comp is SceneEntityRuntimeIdComponent) {
                RefreshCachedSceneEntityRuntimeIdComponent();
            }

            bool shouldRunLifecycle = ComponentExecutionPolicy.ShouldRunComponentLifecycle(comp, this);
            if (IsHierarchyEnabled && shouldRunLifecycle) {
                comp.ParentEnabledChange(false);
            }

            if (shouldRunLifecycle) {
                comp.ComponentRemoved(this);
            }

            comp.DetachFromEntity();
            ViewportLayoutInvalidation.AfterDetach(this, comp);
        }

        /// <summary>
        /// Recomposes this entity's cached world transform from its local transform and its parent's world transform when the cache is stale.
        /// The parent transform is read through the public properties so subclasses that override them keep contributing their own values.
        /// </summary>
        void EnsureWorldTransformCache() {
            if (WorldTransformCacheIsValid) {
                return;
            }

            if (Parent == null) {
                CachedWorldPosition = PositionValue;
                CachedWorldScale = ScaleValue;
                CachedWorldOrientation = OrientationValue;
            } else {
                float3 parentScale = Parent.Scale;
                float4 parentOrientation = Parent.Orientation;
                float3 parentPosition = Parent.Position;
                float3 scaledLocal = TransformNumericKernel<RealEvaluation, RuntimeNumericOperations>.Multiply(PositionValue, parentScale, new RuntimeNumericOperations());
                float3 rotatedLocal = scaledLocal;
                float4 worldOrientation = OrientationValue;
                // An unrotated parent still contributes its position and scale.
                bool keepPlanarOrientation = parentOrientation.X == 0f && parentOrientation.Y == 0f &&
                    parentOrientation.Z == 0f && parentOrientation.W == 1f &&
                    worldOrientation.X == 0f && worldOrientation.Y == 0f &&
                    RealEvaluation.IsFinite(worldOrientation.Z) && RealEvaluation.IsFinite(worldOrientation.W) &&
                    RealEvaluation.IsFinite(scaledLocal.X) && RealEvaluation.IsFinite(scaledLocal.Y) &&
                    RealEvaluation.IsFinite(scaledLocal.Z);
                if (!keepPlanarOrientation) {
                    rotatedLocal = float4.RotateVector(scaledLocal, parentOrientation);
                    float4.Concatenate(ref worldOrientation, ref parentOrientation, out worldOrientation);
                }
                CachedWorldPosition = TransformNumericKernel<RealEvaluation, RuntimeNumericOperations>.Add(rotatedLocal, parentPosition, new RuntimeNumericOperations());
                CachedWorldScale = TransformNumericKernel<RealEvaluation, RuntimeNumericOperations>.Multiply(ScaleValue, parentScale, new RuntimeNumericOperations());
                CachedWorldOrientation = worldOrientation;
            }

            WorldTransformCacheIsValid = true;
        }

        /// <summary>Collects visible descendant layers so retained UI tracks ancestor transforms even between cache reads.</summary>
        ushort GetVisibleHierarchyLayers() {
            if (!IsHierarchyEnabled) { return 0; }
            ushort result = LayerMaskValue;
            if (ChildrenValue != null) {
                for (int i = 0; i < ChildrenValue.Count; i++) {
                    result = (ushort)(result | ChildrenValue[i].GetVisibleHierarchyLayers());
                }
            }
            return result;
        }

        /// <summary>Invalidates world matrices and the retained visual image after an actual transform mutation.</summary>
        void InvalidateWorldTransformCache() {
            OwnerCore.ObjectManager.InvalidateRender2D(GetVisibleHierarchyLayers());
            if (!WorldTransformCacheIsValid && !WorldTransformMatrixCacheIsValid) {
                return;
            }

            WorldTransformCacheIsValid = false;
            WorldTransformMatrixCacheIsValid = false;
            if (ChildrenValue == null) {
                return;
            }

            for (int childIndex = 0; childIndex < ChildrenValue.Count; childIndex++) {
                ChildrenValue[childIndex].InvalidateWorldTransformCache();
            }
        }

        /// <summary>
        /// Re-resolves the cached scene-entity id metadata component by taking the first one attached, matching the lookup order diagnostics used before the cache existed.
        /// </summary>
        void RefreshCachedSceneEntityRuntimeIdComponent() {
            CachedSceneEntityRuntimeIdComponent = null;
            if (ComponentsValue == null) {
                return;
            }

            for (int componentIndex = 0; componentIndex < ComponentsValue.Count; componentIndex++) {
                if (ComponentsValue[componentIndex] is SceneEntityRuntimeIdComponent runtimeIdComponent) {
                    CachedSceneEntityRuntimeIdComponent = runtimeIdComponent;
                    return;
                }
            }
        }

        /// <summary>
        /// Notifies components and children that the enabled state changed.
        /// </summary>
        /// <param name="newEnabled">New enabled state.</param>
        protected virtual void ParentEnabledChange(bool newEnabled) {
            if (ComponentsValue != null) {
                for (int i = 0; i < ComponentsValue.Count; i++) {
                    Component component = ComponentsValue[i];
                    if (!ComponentExecutionPolicy.ShouldRunComponentLifecycle(component, this)) {
                        continue;
                    }

                    component.ParentEnabledChange(newEnabled);
                }
            }

            if (ChildrenValue != null) {
                for (int i = 0; i < ChildrenValue.Count; i++) {
                    ChildrenValue[i].ParentEnabledChange(ChildrenValue[i].IsHierarchyEnabled);
                }
            }
        }

        /// <summary>
        /// Notifies components and children that the static state changed.
        /// </summary>
        /// <param name="newEnabled">New static state.</param>
        protected virtual void ParentStaticChange(bool newEnabled) {
            if (ComponentsValue != null) {
                for (int i = 0; i < ComponentsValue.Count; i++) {
                    Component component = ComponentsValue[i];
                    if (ComponentExecutionPolicy.ShouldRunComponentLifecycle(component, this)) {
                        component.ParentStaticChange(newEnabled);
                    }
                }
            }

            if (ChildrenValue != null) {
                for (int i = 0; i < ChildrenValue.Count; i++) {
                    ChildrenValue[i].ParentStaticChange(newEnabled);
                }
            }
        }

        /// <summary>
        /// Rebuilds render and camera registrations for this subtree after a parent change that preserved enabled state.
        /// </summary>
        void RefreshRenderRegistrations() {
            if (!IsHierarchyEnabled || OwnerCore == null || OwnerCore.ObjectManager == null) {
                return;
            }

            RefreshRenderRegistrationsRecursive(this);
        }

        /// <summary>
        /// Recursively rebuilds render and camera registrations for one subtree after a reparent operation.
        /// </summary>
        /// <param name="entity">Current entity whose attached components should be refreshed.</param>
        static void RefreshRenderRegistrationsRecursive(Entity entity) {
            if (entity.Components != null) {
                for (int componentIndex = 0; componentIndex < entity.Components.Count; componentIndex++) {
                    Component component = entity.Components[componentIndex];
                    if (!ComponentExecutionPolicy.ShouldRunComponentLifecycle(component, entity)) {
                        continue;
                    }
                    if (component is IDrawable2D drawable2D) {
                        entity.OwnerCore.ObjectManager.RemoveFromRender2D(drawable2D);
                        entity.OwnerCore.ObjectManager.RegisterForRender2D(drawable2D);
                    }

                    if (component is IDrawable3D drawable3D) {
                        entity.OwnerCore.ObjectManager.RemoveFromRender3D(drawable3D);
                        entity.OwnerCore.ObjectManager.RegisterForRender3D(drawable3D);
                    }

                    if (component is ICamera camera) {
                        entity.OwnerCore.ObjectManager.RemoveCamera(camera);
                        entity.OwnerCore.ObjectManager.RegisterCamera(camera);
                    }
                }
            }

            if (entity.Children == null) {
                return;
            }

            for (int childIndex = 0; childIndex < entity.Children.Count; childIndex++) {
                RefreshRenderRegistrationsRecursive(entity.Children[childIndex]);
            }
        }

        /// <summary>
        /// Gets whether detaching the provided child should skip registration rebuilding because one side is actively disposing.
        /// </summary>
        /// <param name="entity">Child entity being detached.</param>
        /// <returns><c>true</c> when disposal is in progress and registration refresh should be suppressed.</returns>
        bool ShouldSuppressRegistrationRefreshForDetachment(Entity entity) {
            if (entity == null) {
                throw new ArgumentNullException(nameof(entity));
            }

            return IsDisposing || entity.IsDisposing;
        }

        /// <summary>
        /// Builds one affine transform matrix using the engine row-vector convention of scale, then rotation, then translation.
        /// </summary>
        /// <param name="position">Translation component to encode.</param>
        /// <param name="scale">Per-axis scale component to encode.</param>
        /// <param name="orientation">Quaternion rotation component to encode.</param>
        /// <returns>Affine transform matrix that applies scale, rotation, and translation in row-vector order.</returns>
        static float4x4 CreateTransformMatrix(float3 position, float3 scale, float4 orientation) {
            float4x4 rotation;
            float4x4.CreateFromQuaternion(ref orientation, out rotation);
            // A rotation about Z leaves the Z axis and homogeneous column intact.
            // Scale its two rows and supply the translation directly. Retain the
            // general products if invalid values could propagate through zero terms.
            if (orientation.X == 0f && orientation.Y == 0f) {
                Real m11 = scale.X * rotation.M11;
                Real m12 = scale.X * rotation.M12;
                Real m21 = scale.Y * rotation.M21;
                Real m22 = scale.Y * rotation.M22;
                if (RealEvaluation.IsFinite(m11) && RealEvaluation.IsFinite(m12) &&
                    RealEvaluation.IsFinite(m21) && RealEvaluation.IsFinite(m22) &&
                    RealEvaluation.IsFinite(scale.Z) && RealEvaluation.IsFinite(position.X) &&
                    RealEvaluation.IsFinite(position.Y) && RealEvaluation.IsFinite(position.Z)) {
                    return new float4x4(m11, m12, 0f, 0f, m21, m22, 0f, 0f,
                                        0f, 0f, scale.Z, 0f, position.X, position.Y, position.Z, 1f);
                }
            }
            float4x4 size;
            float4x4.CreateScale(scale.X, scale.Y, scale.Z, out size);
            float4x4 scaleRotation;
            float4x4.Multiply(ref size, ref rotation, out scaleRotation);
            float4x4 translation;
            float4x4.CreateTranslation(ref position, out translation);
            float4x4.Multiply(ref scaleRotation, ref translation, out float4x4 transform);
            return transform;
        }

        /// <summary>
        /// Recursively tears down this entity subtree, detaches its components, removes it from any parent, and unregisters it from the object manager.
        /// </summary>
        public void Dispose() {
            if (IsDisposing) {
                NativeOwnership.Release(ref ComponentsValue);
                NativeOwnership.Release(ref ChildrenValue);
                return;
            }

            IsDisposing = true;
            List<Component> detachedComponents = null;
            if (ComponentsValue != null) {
                detachedComponents = new List<Component>(ComponentsValue.Count);
                while (ComponentsValue.Count > 0) {
                    int componentIndex = ComponentsValue.Count - 1;
                    ReportDisposalStage("BeforeComponentRemove", componentIndex);
                    Component component = ComponentsValue[ComponentsValue.Count - 1];
                    RemoveComponent(component);
                    detachedComponents.Add(component);
                }

                ReportDisposalStage("BeforeComponentsListDelete", -1);
            }
            NativeOwnership.Release(ref ComponentsValue);

            if (ChildrenValue != null) {
                while (ChildrenValue.Count > 0) {
                    ReportDisposalStage("BeforeChildRemove", -1);
                    ReportChildDisposalStage("BeforeChildDispose", ChildrenValue[ChildrenValue.Count - 1]);
                    NativeOwnership.DisposeAndDelete(ChildrenValue[ChildrenValue.Count - 1]);
                    ReportDisposalStage("AfterChildDispose", -1);
                }

                ReportDisposalStage("BeforeChildrenListDelete", -1);
            }
            NativeOwnership.Release(ref ChildrenValue);

            if (detachedComponents != null) {
                for (int i = 0; i < detachedComponents.Count; i++) {
                    ReportDisposalStage("BeforeComponentDispose", i);
                    NativeOwnership.DisposeAndDelete(detachedComponents[i]);
                    ReportDisposalStage("AfterComponentDispose", i);
                    ReportDisposalStage("AfterComponentDelete", i);
                }
            }
            NativeOwnership.Delete(detachedComponents);

            if (Parent != null) {
                ReportDisposalStage("BeforeParentDetach", -1);
                Parent.RemoveChild(this);
            }

            ReportDisposalStage("BeforeObjectManagerRemoveEntity", -1);
            OwnerCore.ObjectManager.RemoveEntity(this);
            ReportDisposalStage("AfterObjectManagerRemoveEntity", -1);
            IsDisposedValue = true;
        }

        /// <summary>
        /// Throws when the entity already completed disposal and should no longer participate in runtime ownership flows.
        /// </summary>
        void ThrowIfDisposed() {
            if (IsDisposedValue) {
                throw new InvalidOperationException("Disposed entities cannot be used.");
            }
        }

        /// <summary>
        /// Reports one disposal stage for this entity when the active core has scene-manager disposal diagnostics.
        /// </summary>
        /// <param name="stage">Short disposal stage label.</param>
        /// <param name="componentIndex">Component index involved in the stage, or -1 for entity-level stages.</param>
        void ReportDisposalStage(string stage, int componentIndex) {
            ReportChildDisposalStage(stage, this, componentIndex);
        }

        /// <summary>
        /// Reports one disposal stage for another entity when the active core has scene-manager disposal diagnostics.
        /// </summary>
        /// <param name="stage">Short disposal stage label.</param>
        /// <param name="entity">Entity associated with the disposal stage.</param>
        void ReportChildDisposalStage(string stage, Entity entity) {
            ReportChildDisposalStage(stage, entity, -1);
        }

        /// <summary>
        /// Reports one disposal stage for another entity when the active core has scene-manager disposal diagnostics.
        /// </summary>
        /// <param name="stage">Short disposal stage label.</param>
        /// <param name="entity">Entity associated with the disposal stage.</param>
        /// <param name="componentIndex">Component index involved in the stage, or -1 for entity-level stages.</param>
        void ReportChildDisposalStage(string stage, Entity entity, int componentIndex) {
            if (OwnerCore == null) {
                return;
            }

            SceneManager sceneManager = OwnerCore.SceneManager;
            if (sceneManager == null) {
                return;
            }

            sceneManager.ReportEntityDisposalStage(stage, entity, componentIndex);
        }
    }
}

