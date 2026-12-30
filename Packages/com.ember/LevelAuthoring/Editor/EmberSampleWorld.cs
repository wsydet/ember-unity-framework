using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>示例的局部物理、绘制与输入均由会话持有，不注册到项目状态机或正式存储。</summary>
    internal class EmberSampleWorld : IEmberMakingWorld
    {
        #region 内部参数
        private sealed class PauseLease : IDisposable
        {
            internal EmberSampleWorld owner;
            public void Dispose() { if (owner._pause==this) owner._pause=null; }
        }

        private sealed class Piece
        {
            internal string owner,layer;
            internal SpriteRenderer art;
            internal Collider2D collider;
            internal bool decoration,iceSwitch;
            internal Color color;
            internal Vector2 offset;
        }

        private readonly List<Piece> _pieces=new();
        private readonly List<Object> _resources=new();
        private Scene _scene;
        private EmberWorkbenchSample _source;
        private EmberWorkbenchSample.MemoryStore _memory;
        private RoomKey _key;
        private EmberObjectContext Context => new(_source,_key,_source.ActiveSlot);
        private Document _doc,_before,_after;
        private Impact _impact;
        private PauseLease _pause;
        private IDisposable _actorRegistration;
        private Sprite _block,_white;
        private Scope _displayScope;
        private bool _displayWhite;
        private bool _left,_right,_grounded;
        private float _vertical;
        private int _frame;
        private Vector2 _origin;
        internal SpriteRenderer Actor { get; private set; }
        public Camera Camera { get; private set; }
        public virtual IEmberMakingStore Store => _memory;
        public virtual bool Busy => false;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private GameObject Create(string label)
        {
            var go=new GameObject(label);
            SceneManager.MoveGameObjectToScene(go,_scene);
            return go;
        }

        private Sprite Sprite(Texture2D texture)
        {
            _resources.Add(texture);
            var sprite=UnityEngine.Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),
                Vector2.one*.5f,texture.width,0,SpriteMeshType.FullRect);
            _resources.Add(sprite);
            return sprite;
        }

        private void PieceAt(Part p,Rect box,EmberCanvasStyle style,bool physical,bool decoration)
        {
            if (box.width<=0 || box.height<=0) return;
            var go=Create(p.id);
            var piece=new Piece {owner=p.id,layer=p.layerId,decoration=decoration,
                color=style.tint,iceSwitch=p.kind=="区域" && p.variant==EmberWorkbenchSample.ICE_SWITCH,
                offset=decoration?Vector2.zero:p.visualOffset};
            _pieces.Add(piece);
            go.transform.position=_origin+box.center;
            go.transform.localScale=box.size;
            if (physical)
            {
                var collider=go.AddComponent<BoxCollider2D>();
                collider.size=Vector2.one;
                collider.isTrigger=style.role==EmberCanvasRole.Action;
                piece.collider=collider;
            }
            var child=Create("art");
            child.transform.SetParent(go.transform,false);
            child.transform.localPosition=Vector2.zero;
            piece.art=child.AddComponent<SpriteRenderer>();
            piece.art.sprite=_block;
            piece.art.sortingOrder=decoration?3:1;
        }

        private void Rebuild(Document doc,string[] members)
        {
            var context=Context;
            var shapes=context.Shapes(doc,new ViewContext());
            foreach (var piece in _pieces.Where(p=>members.Contains(p.owner)).ToArray())
            {
                piece.art.transform.parent.gameObject.SetActive(false);
                Object.Destroy(piece.art.transform.parent.gameObject);
                _pieces.Remove(piece);
            }
            foreach (var p in doc.parts.Where(p=>members.Contains(p.id)))
            {
                var rows=shapes.Where(x=>x.ownerId==p.id && !x.marker && !x.inactive).ToArray();
                foreach (var shape in rows)
                {
                    var style=context.Style(p,shape);
                    if (style.role==EmberCanvasRole.Essential || shape.visual && context.Find(p)==null && rows.Any(x=>!x.visual)) continue;
                    foreach (var path in shape.paths.Where(path=>path.open))
                    {
                        var b=EmberWorkbenchSample.Bounds(path);
                        PieceAt(p,new Rect(b.x,b.y-.1f,b.width,.1f),style,true,false);
                    }
                    foreach (var strip in EmberWorkbenchSample.Strips(shape))
                        PieceAt(p,strip,style,style.gameplay && !shape.visual,shape.visual);
                }
            }
            Physics2D.SyncTransforms();
        }

        private void Apply(Document doc)
        {
            var changed=_impact.members.Where(id=>
            {
                var a=_doc.parts.FirstOrDefault(p=>p.id==id);
                var b=doc.parts.FirstOrDefault(p=>p.id==id);
                if (a==null || b==null || Context.Find(b)!=null || a.anchor!=b.anchor || a.size!=b.size || a.kind!=b.kind ||
                    Context.Terrain?.Policy.Owns(b)==true) return true;
                foreach (var piece in _pieces.Where(p=>p.owner==id))
                {
                    var style=Context.Style(b,Context.Shapes(doc,new ViewContext()).First(s=>s.ownerId==id));
                    piece.offset=piece.decoration?Vector2.zero:b.visualOffset;
                    if (piece.decoration) piece.art.transform.parent.position+=(Vector3)(b.visualOffset-a.visualOffset);
                    piece.color=style.tint;
                    piece.iceSwitch=b.kind=="区域" && b.variant==EmberWorkbenchSample.ICE_SWITCH;
                }
                return false;
            }).ToArray();
            if (changed.Length!=0) Rebuild(doc,changed);
            _doc=doc;
            Display(_displayScope,_displayWhite);
        }

        private void Step()
        {
            if (_pause!=null || _frame==Time.frameCount || !Actor || !Camera || !EditorApplication.isPlaying) return;
            _frame=Time.frameCount;
            // 示例运动跟随游戏时间。限步避免切换窗口后跳过支撑面。
            float dt=Mathf.Min(Time.deltaTime,.033f);
            var p=(Vector2)Actor.transform.position-_origin;
            int direction=(_right?1:0)-(_left?1:0);
            if (direction!=0) Actor.flipX=direction<0;
            p.x=Mathf.Clamp(p.x+direction*dt*6,.5f,_doc.size.x-.5f);
            _vertical-=26*dt;
            var next=p.y+_vertical*dt;
            _grounded=false;
            foreach (var piece in _pieces.Where(x=>x.collider && !x.collider.isTrigger))
            {
                var b=piece.collider.bounds;
                float top=b.max.y-_origin.y+.75f;
                if (p.x+_origin.x<b.min.x || p.x+_origin.x>b.max.x || p.y<top-.001f || next>top) continue;
                next=top;
                _grounded=true;
                _vertical=0;
            }
            p.y=next;
            Actor.transform.position=_origin+p;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void Open(EmberWorkbenchSample source,EmberWorkbenchSample.MemoryStore memory,RoomKey key,Document doc,
            EmberMakingStart start,EmberCanvasDisplay display)
        {
            _source=source;
            _memory=memory;
            _key=key;
            _doc=doc;
            _origin=doc.localToWorld.MultiplyPoint3x4(Vector3.zero);
            _scene=SceneManager.CreateScene("Making-"+memory.RequestId,new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            Camera=Create("Making Camera").AddComponent<Camera>();
            Camera.orthographic=true;
            Camera.depth=200;
            Camera.clearFlags=CameraClearFlags.SolidColor;
            Camera.backgroundColor=new Color(.018f,.044f,.043f);
            Camera.nearClipPlane=.1f;
            Camera.farClipPlane=15;
            _block=Sprite(EmberWorkbenchSample.Texture(false));
            var texture=new Texture2D(1,1);
            texture.SetPixel(0,0,Color.white);
            texture.Apply();
            _white=Sprite(texture);
            Actor=Create("Guide").AddComponent<SpriteRenderer>();
            Actor.sprite=Sprite(EmberWorkbenchSample.Texture(true));
            Actor.transform.localScale=new Vector3(1.4f,1.5f,1);
            Actor.sortingOrder=100;
            Rebuild(doc,doc.parts.Select(p=>p.id).ToArray());
            Display(new Scope(),false);
            Reset(doc,start);
            var actor=doc.parts.FirstOrDefault(p=>p.kind=="参照");
            // 示例提前指定 Room 的静帧，切换模式、暂停和重新取景都不采入 Game 动画帧。
            var still=Actor.sprite.texture;
            if (actor!=null)
                _actorRegistration=display.Register(actor.id,()=>{
                    var center=(Vector2)Actor.transform.position-_origin;
                    return new[]{new Shape {ownerId=actor.id,id="actor",visual=true,paths=new[]{
                        new Contour {points=new[]{center+new Vector2(-.4f,-.75f),center+new Vector2(.4f,-.75f),
                            center+new Vector2(.4f,.75f),center+new Vector2(-.4f,.75f)}}}}};
                },s=>new EmberCanvasStyle {role=EmberCanvasRole.Essential,image=still,
                    bounds=new Rect((Vector2)Actor.transform.position-_origin-new Vector2(.7f,.75f),new Vector2(1.4f,1.5f)),
                    uv=Actor.flipX?new Rect(1,0,-1,1):new Rect(0,0,1,1)});
            EditorApplication.update+=Step;
        }

        internal bool Hit(Vector2 local) => _scene.GetPhysicsScene2D().OverlapPoint(local+_origin)!=null;

        public virtual bool Current(string id,RoomKey key) => _scene.IsValid() && _scene.isLoaded &&
            Camera && Camera.gameObject.scene==_scene && Actor && Actor.gameObject.scene==_scene &&
            _source.Ready(id) && Codec.Equal(_key,key) && _memory.IsIsolated;
        public IDisposable Pause() => _pause==null? _pause=new PauseLease {owner=this}:throw new InvalidOperationException();
        public bool OwnsPause(IDisposable lease) => lease!=null && lease==_pause;
        public virtual bool Supports(Part p) => p.version==1 && p.kind is "结构" or "图形" or "区域" ||
            Context.Find(p) is {rebuild:true,reset:true};

        public void Validate(Document after,Impact impact,EmberMakingStart start)
        {
            var player=new Rect((Vector2)Actor.transform.position-_origin-new Vector2(.39f,.749f),new Vector2(.78f,1.49f));
            foreach (var shape in Context.Shapes(after,new ViewContext()).Where(s=>!s.visual && !s.inactive && !s.marker && impact.members.Contains(s.ownerId)))
                if (Context.Style(after.Get(shape.ownerId),shape).gameplay &&
                    shape.paths.Any(path=>player.Overlaps(EmberWorkbenchSample.Bounds(path))))
                    throw new InvalidOperationException("运行角色占用目标位置");
        }

        public virtual void Stage(Document after,Impact impact) { _before=_doc; _after=after; _impact=impact; }
        public virtual void Publish() => Apply(_after);
        public void Rollback()
        {
            if (_before==null) return;
            Rebuild(_before,_impact.members);
            _doc=_before;
            Display(_displayScope,_displayWhite);
        }

        public virtual void Verify(Document doc)
        {
            if (!Codec.Equal(_doc,doc) || !_scene.GetPhysicsScene2D().IsValid() ||
                _pieces.Any(p=>!p.art || p.collider && (!p.collider.enabled || !Hit((Vector2)p.collider.bounds.center-_origin))))
                throw new InvalidOperationException("物理副本与草稿不匹配");
        }

        public virtual void Reset(Document current,EmberMakingStart start)
        {
            ClearInput();
            _vertical=0;
            _grounded=true;
            Actor.flipX=start.facing<0;
            Actor.transform.position=_origin+start.feet+Vector2.up*.75f;
            Camera.transform.position=(Vector3)(_origin+current.size*.5f)+Vector3.back*10;
            Camera.orthographicSize=Mathf.Max(current.size.y,current.size.x/Camera.aspect)*.55f;
            _memory.resets++;
        }

        public virtual void Display(Scope scope,bool white)
        {
            // 只改样例拥有的临时相机。回滚时 _doc 已换回原稿，白盒和旧房沿用原底色。
            if (Camera)
            {
                var background=new Color(.018f,.044f,.043f);
                if (!white && EmberTone.Read(_doc)!=null)
                {
                    var wash=_source.Wash(_key,_doc);
                    background=Color.Lerp(background,new Color(wash.r,wash.g,wash.b),wash.a);
                }
                Camera.backgroundColor=background;
            }
            foreach (var piece in _pieces)
            {
                var art=piece.art;
                art.enabled=(!white || !piece.decoration) && scope.Visible(piece.layer);
                art.transform.position=art.transform.parent.position+(white?Vector3.zero:(Vector3)piece.offset);
                art.sprite=white?_white:_block;
                var tint=white?new Color(.83f,.94f,.89f):piece.color;
                if (piece.collider && piece.collider.isTrigger)
                {
                    if (white || !piece.iceSwitch) tint=EmberWorkbenchSample.TriggerTint;
                    else tint.a=EmberWorkbenchSample.TriggerTint.a;
                }
                if (scope.Dimmed(piece.layer)) tint.a*=.25f;
                art.color=tint;
            }
            // 发布门禁期间外部目标不可用，重建和回滚都沿用上次成功应用的显示。
            if (scope!=_displayScope) _displayScope=Codec.Copy(scope);
            _displayWhite=white;
        }

        public virtual void Run(Event e)
        {
            if (e.type is not (EventType.KeyDown or EventType.KeyUp)) return;
            bool down=e.type==EventType.KeyDown;
            if (e.keyCode==KeyCode.LeftArrow) _left=down;
            else if (e.keyCode==KeyCode.RightArrow) _right=down;
            else if (e.keyCode==KeyCode.Space)
            {
                if (down && _grounded) { _vertical=12; _grounded=false; }
            }
            else return;
            e.Use();
        }

        public virtual void ClearInput() { _left=_right=false; }
        public void Dispose()
        {
            EditorApplication.update-=Step;
            _actorRegistration?.Dispose();
            if (Camera) Camera.enabled=false;
            if (_scene.IsValid() && _scene.isLoaded && EditorApplication.isPlaying)
                SceneManager.UnloadSceneAsync(_scene);
            foreach (var obj in _resources) if (obj) Object.DestroyImmediate(obj);
        }
        #endregion
    }
}
