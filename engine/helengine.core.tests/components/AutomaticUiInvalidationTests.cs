using helengine;
namespace helengine.core.tests.components {
    /// <summary>Exercises retained UI invalidation through real components and hierarchy changes.</summary>
    public sealed class AutomaticUiInvalidationTests {
        /// <summary>Actual visual changes invalidate; identical assignments preserve the retained generation.</summary>
        [Theory]
        [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
        public void Changed_visual_state_invalidates_once_and_equal_assignments_do_not(int kind) {
            using var core=new Core(new CoreInitializationOptions{ContentStreamSource=new HostFileSystemContentStreamSource(AppContext.BaseDirectory)});
            core.Initialize(null,null,null,new PlatformInfo("test","test"));
            var root=new Entity(core);root.InitComponents();root.InitChildren();
            var camera=new CameraComponent{LayerMask=1,RenderSettings=new CameraRenderSettings{CacheIsolatedColorLayer=true,AutomaticUiInvalidation=true}};
            root.AddComponent(camera);
            var item=new Entity(core);item.InitComponents();item.InitChildren();root.AddChild(item);
            var shape=new RoundedRectComponent();var sprite=new SpriteComponent();var text=new TextComponent();var clip=new ClipRectComponent();
            item.AddComponent(shape);item.AddComponent(sprite);item.AddComponent(text);item.AddComponent(clip);root.InitializeHierarchy();
            long before=camera.RenderSettings.ColorLayerRevision;
            Change(kind,item,shape,sprite,text,clip);
            Assert.True(camera.RenderSettings.ColorLayerRevision>before);
            long changed=camera.RenderSettings.ColorLayerRevision;
            Change(kind,item,shape,sprite,text,clip);
            Assert.Equal(changed,camera.RenderSettings.ColorLayerRevision);
            root.Dispose();
        }
        /// <summary>Moving a stale parent still invalidates descendants on another layer, while hidden changes remain inert.</summary>
        [Fact]
        public void Parent_changes_invalidate_unread_descendant_transforms_and_hidden_changes_do_not() {
            using var core=new Core(new CoreInitializationOptions{ContentStreamSource=new HostFileSystemContentStreamSource(AppContext.BaseDirectory)});
            core.Initialize(null,null,null,new PlatformInfo("test","test"));
            var root=new Entity(core);root.InitComponents();root.InitChildren();
            var camera=new CameraComponent{LayerMask=2,RenderSettings=new CameraRenderSettings{CacheIsolatedColorLayer=true,AutomaticUiInvalidation=true}};
            root.AddComponent(camera);
            var parent=new Entity(core){LayerMask=1};parent.InitChildren();parent.InitComponents();root.AddChild(parent);
            var child=new Entity(core){LayerMask=2};child.InitChildren();child.InitComponents();parent.AddChild(child);
            var shape=new RoundedRectComponent();child.AddComponent(shape);root.InitializeHierarchy();
            long initial=camera.RenderSettings.ColorLayerRevision;
            parent.LocalPosition=new float3(5,0,0);
            Assert.True(camera.RenderSettings.ColorLayerRevision>initial);
            long moved=camera.RenderSettings.ColorLayerRevision;
            parent.LocalPosition=new float3(10,0,0);
            Assert.True(camera.RenderSettings.ColorLayerRevision>moved);
            parent.Enabled=false;
            long hidden=camera.RenderSettings.ColorLayerRevision;
            shape.Radius=33;parent.LocalPosition=new float3(20,0,0);
            Assert.Equal(hidden,camera.RenderSettings.ColorLayerRevision);
            parent.Enabled=true;
            Assert.True(camera.RenderSettings.ColorLayerRevision>hidden);
            root.Dispose();
        }

        /// <summary>Visual notifications affect only opted-in cameras whose layer intersects the change.</summary>
        [Fact]
        public void Layer_notifications_preserve_other_layers_and_manual_caches() {
            using var core=new Core(new CoreInitializationOptions{ContentStreamSource=new HostFileSystemContentStreamSource(AppContext.BaseDirectory)});
            core.Initialize(null,null,null,new PlatformInfo("test","test"));
            var root=new Entity(core);root.InitComponents();root.InitChildren();
            var first=new CameraComponent{LayerMask=1,RenderSettings=new CameraRenderSettings{AutomaticUiInvalidation=true}};
            var second=new CameraComponent{LayerMask=2,RenderSettings=new CameraRenderSettings{AutomaticUiInvalidation=true}};
            var manual=new CameraComponent{LayerMask=1,RenderSettings=new CameraRenderSettings{CacheIsolatedColorLayer=true}};
            root.AddComponent(first);root.AddComponent(second);root.AddComponent(manual);root.InitializeHierarchy();
            long other=second.RenderSettings.ColorLayerRevision,owned=manual.RenderSettings.ColorLayerRevision;
            long before=first.RenderSettings.ColorLayerRevision;
            core.ObjectManager.InvalidateRender2D(1);
            Assert.True(first.RenderSettings.ColorLayerRevision>before);
            Assert.Equal(other,second.RenderSettings.ColorLayerRevision);
            Assert.Equal(owned,manual.RenderSettings.ColorLayerRevision);
            long previous=first.RenderSettings.ColorLayerRevision;
            first.Viewport=new float4(0,0,.5,.5);
            Assert.True(first.RenderSettings.ColorLayerRevision>previous);
            Assert.True(new CameraRenderSettings(first.RenderSettings).AutomaticUiInvalidation);
            root.Dispose();
        }

        /// <summary>Repeated button layout must not restore a different implicit corner radius and invalidate idle chrome.</summary>
        [Fact]
        public void Equal_button_size_preserves_explicit_corner_radius_and_retained_revision() {
            using var core=new Core(new CoreInitializationOptions{ContentStreamSource=new HostFileSystemContentStreamSource(AppContext.BaseDirectory)});
            core.Initialize(null,null,null,new PlatformInfo("test","test"));
            var root=new Entity(core);root.InitComponents();root.InitChildren();
            var camera=new CameraComponent{LayerMask=1,RenderSettings=new CameraRenderSettings{AutomaticUiInvalidation=true}};
            root.AddComponent(camera);
            var child=new Entity(core);child.InitComponents();child.InitChildren();root.AddChild(child);
            var button=new ButtonComponent("",new int2(80,60),null){SystemTextStyle=new SystemTextStyle(SystemTextRole.Body)};child.AddComponent(button);root.InitializeHierarchy();
            button.SetSize(new int2(80,60));button.SetCornerRadius(8);
            long before=camera.RenderSettings.ColorLayerRevision;
            button.SetSize(new int2(80,60));
            Assert.Equal(before,camera.RenderSettings.ColorLayerRevision);
            Assert.Equal(8,(float)child.Components.OfType<RoundedRectComponent>().Single().Radius);
            root.Dispose();
        }

        /// <summary>Depth reordering and visible membership invalidate retained pixels without polling queue Version.</summary>
        [Fact]
        public void Depth_and_membership_changes_invalidate_before_queue_order_is_read() {
            using var core=new Core(new CoreInitializationOptions{ContentStreamSource=new HostFileSystemContentStreamSource(AppContext.BaseDirectory)});
            core.Initialize(null,null,null,new PlatformInfo("test","test"));
            var root=new Entity(core);root.InitComponents();root.InitChildren();
            var camera=new CameraComponent{LayerMask=1,RenderSettings=new CameraRenderSettings{CacheIsolatedColorLayer=true,AutomaticUiInvalidation=true}};
            root.AddComponent(camera);
            var first=new Entity(core);first.InitComponents();first.InitChildren();root.AddChild(first);
            var second=new Entity(core);second.InitComponents();second.InitChildren();root.AddChild(second);
            var firstShape=new RoundedRectComponent();var secondShape=new RoundedRectComponent();
            first.AddComponent(firstShape);second.AddComponent(secondShape);root.InitializeHierarchy();
            var queue=(RenderList2D)camera.RenderQueue2D;
            int initialOrder=queue.Version;
            Assert.Same(firstShape,queue[0]);
            long before=camera.RenderSettings.ColorLayerRevision;
            first.LocalPosition=new float3(0,0,20);
            Assert.True(camera.RenderSettings.ColorLayerRevision>before);
            Assert.NotEqual(initialOrder,queue.Version);
            Assert.Same(secondShape,queue[0]);
            before=camera.RenderSettings.ColorLayerRevision;
            second.Enabled=false;
            Assert.True(camera.RenderSettings.ColorLayerRevision>before);
            Assert.Equal(1,queue.Count);
            before=camera.RenderSettings.ColorLayerRevision;
            second.Enabled=true;
            Assert.True(camera.RenderSettings.ColorLayerRevision>before);
            Assert.Equal(2,queue.Count);
            before=camera.RenderSettings.ColorLayerRevision;
            core.ObjectManager.InvalidateRender2D(1);
            Assert.True(camera.RenderSettings.ColorLayerRevision>before);
            root.Dispose();
        }

        /// <summary>Applies repeatable values rather than incremental mutations so equal setters are tested.</summary>
        static void Change(int kind,Entity entity,RoundedRectComponent shape,SpriteComponent sprite,TextComponent text,ClipRectComponent clip) {
            switch(kind) {
                case 0:shape.FillColor=new byte4(17,29,51,255);break;
                case 1:sprite.SourceRect=new float4(.2,.1,.5,.7);break;
                case 2:text.Text="changed";break;
                case 3:clip.Size=new int2(80,90);break;
                case 4:entity.LocalPosition=new float3(40,50,0);break;
                case 5:entity.Enabled=false;break;
            }
        }
    }
}
