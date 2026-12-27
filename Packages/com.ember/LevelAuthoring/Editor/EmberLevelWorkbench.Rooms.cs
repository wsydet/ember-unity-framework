using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

using Ember.LevelAuthoring.Editor.Editing;

namespace Ember.LevelAuthoring.Editor
{
    public sealed partial class EmberLevelWorkbench
    {
        #region 内部参数
        [NonSerialized] private EmberRoomCanvas _room;
        [NonSerialized] private EmberWorkbenchSample _sample;
        [NonSerialized] private readonly Dictionary<string,EmberRoomCanvas> _rooms=new();
        [NonSerialized] private string _blocked;
        [NonSerialized] private int _entryIndex;
        [NonSerialized] private string _entryError;
        private bool Editing => _room!=null || _blocked!=null;
        public EmberRoomCanvas Current => _room?.HasHost==true && HasAccess && _room?.Alive==true ? _room:null;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static EmberLevelWorkbench FindWindow()
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
            var window=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().FirstOrDefault(w=>w.HasAccess)
                ?? CreateInstance<EmberLevelWorkbench>();
            window.Show();
            window.Focus();
            return window;
        }

        private void Update()
        {
            if (_rooms.Count==0 || _room?.Making!=null) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) _room?.ReleaseTemporary();
            else if (_room!=null)
            {
                try { _room.ValidateTemporary(); }
                catch (Exception error) { _room.Status=error.Message; Repaint(); }
            }
            if (!HasAccess || _rooms.Values.Any(x=>!x.Alive))
            {
                Leave();
                _blocked="身份或适配器已失效。磁盘草稿保留。";
                Repaint();
            }
        }

        private void OnLostFocus() { if (_room?.HasHost==true && _room.Making==null) _room.Blur(); }

        private static string Short(string value) => string.IsNullOrEmpty(value)?"无":
            value.Length<=14?value:value.Substring(0,6)+"…"+value.Substring(value.Length-5);

        private static string Point(Vector2 p) => $"{p.x:0.###}, {p.y:0.###}";

        private static string Change(string a,string b)
        {
            if (a!=b && Short(a)==Short(b)) return (a??"未设置")+" → "+(b??"未设置");
            return Short(a)+" → "+Short(b);
        }

        private static IEnumerable<string> Fields(Field[] before,Field[] after)
        {
            var old=before.ToDictionary(f=>f.id);
            foreach (var field in after)
            {
                old.TryGetValue(field.id,out var prev);
                if (prev==null || (prev.type??"")!=(field.type??"") || (prev.value??"")!=(field.value??""))
                {
                    string type=(prev?.type??"")== (field.type??"")?"":" 类型 "+Change(prev?.type,field.type);
                    yield return (prev==null?"新增参数 ":"参数 ")+Short(field.id)+type+"  "+Change(prev?.value,field.value);
                }
                old.Remove(field.id);
            }
            foreach (var field in old.Values) yield return "移除参数 "+Short(field.id)+" · "+Short(field.value);
        }

        private static string CellChange(Cell a,Cell b)
        {
            var p=b??a;
            var label=Short(p.id)+" "+p.position;
            if (a==null || b==null)
                return (a==null?"新增格 ":"删除格 ")+label+" · "+Short(p.material)+" 手工 "+Short(p.manual)+" 种子 "+p.seed;
            var changes=new List<string>();
            if (a.position!=b.position) changes.Add($"位置 {a.position} → {b.position}");
            if ((a.material??"")!=(b.material??"")) changes.Add("材质 "+Change(a.material,b.material));
            if ((a.manual??"")!=(b.manual??"")) changes.Add("手工 "+Change(a.manual,b.manual));
            if (a.seed!=b.seed) changes.Add($"种子 {a.seed} → {b.seed}");
            if ((a.rule??"")!=(b.rule??"")) changes.Add("规则 "+Change(a.rule,b.rule));
            if ((a.resolved??"")!=(b.resolved??"")) changes.Add("解析 "+Change(a.resolved,b.resolved));
            if ((a.connections??"")!=(b.connections??"")) changes.Add("连接 "+Change(a.connections,b.connections));
            if (!a.transform.Equals(b.transform)) changes.Add("变换已改");
            if (!a.clip.Equals(b.clip)) changes.Add("裁切已改");
            return changes.Count==0?null:"修改格 "+label+" · "+string.Join("，",changes);
        }

        private static IEnumerable<string> Relations(Part a,Part b)
        {
            var old=(a?.bindings??Array.Empty<Binding>()).ToDictionary(x=>x.id);
            foreach (var link in b?.bindings??Array.Empty<Binding>())
            {
                string label="绑定 "+Short(link.id)+" · ";
                if (!old.TryGetValue(link.id,out var prev))
                    yield return label+Short(link.ownerId)+" / "+Short(link.socket)+(link.required?" 必需":" 可选")+(link.follow?" 跟随":" 固定");
                else
                {
                    var changes=new List<string>();
                    if ((prev.ownerId??"")!=(link.ownerId??"")) changes.Add("端点 "+Change(prev.ownerId,link.ownerId));
                    if ((prev.socket??"")!=(link.socket??"")) changes.Add("接口 "+Change(prev.socket,link.socket));
                    if ((prev.relation??"")!=(link.relation??"")) changes.Add("关系 "+Change(prev.relation,link.relation));
                    if (prev.follow!=link.follow) changes.Add(link.follow?"固定 → 跟随":"跟随 → 固定");
                    if (prev.required!=link.required) changes.Add(link.required?"可选 → 必需":"必需 → 可选");
                    if (!prev.transform.Equals(link.transform)) changes.Add("变换已改");
                    if (changes.Count>0) yield return label+string.Join("，",changes);
                }
                old.Remove(link.id);
            }
            foreach (var link in old.Values) yield return "解绑 "+Short(link.id)+" · "+Short(link.ownerId)+" / "+Short(link.socket);
        }

        internal static IEnumerable<string> Differences(Document before,Document after,Impact impact)
        {
            var old=before.parts.ToDictionary(p=>p.id);
            var current=after.parts.ToDictionary(p=>p.id);
            int add=impact.members.Count(id=>!old.ContainsKey(id));
            int remove=impact.members.Count(id=>!current.ContainsKey(id));
            yield return $"新增 {add}   删除 {remove}   影响 {impact.members.Length} 项";
            if (before.size!=after.size || before.core!=after.core)
                yield return $"房间 {Point(before.size)} → {Point(after.size)}  核心 {before.core} → {after.core}";
            if (before.localToGrid!=after.localToGrid || before.localToWorld!=after.localToWorld)
                yield return "房间坐标变换已调整";
            foreach (var field in Fields(before.properties,after.properties)) yield return "房间 · "+field;
            var groups=before.groups.ToDictionary(g=>g.id);
            foreach (var g in after.groups)
            {
                if (!groups.TryGetValue(g.id,out var prev))
                    yield return $"新组 {Short(g.id)} · {g.members.Length} 项";
                else if (prev.pivot!=g.pivot || !prev.members.SequenceEqual(g.members))
                {
                    var removed=prev.members.Except(g.members).ToArray();
                    var added=g.members.Except(prev.members).ToArray();
                    string label="组 "+Short(g.id)+" · ";
                    if (prev.pivot!=g.pivot) yield return label+"锚点 "+Point(prev.pivot)+" → "+Point(g.pivot);
                    if (removed.Length+added.Length==0 && !prev.members.SequenceEqual(g.members)) yield return label+"成员顺序调整";
                    foreach (var member in removed) yield return label+"移出 "+(added.Any(x=>Short(x)==Short(member))?member:Short(member));
                    foreach (var member in added) yield return label+"移入 "+(removed.Any(x=>Short(x)==Short(member))?member:Short(member));
                }
                groups.Remove(g.id);
            }
            foreach (var g in groups.Values) yield return $"解组 {Short(g.id)} · {g.members.Length} 项";
            foreach (string id in impact.members)
            {
                old.TryGetValue(id,out var a);
                current.TryGetValue(id,out var b);
                var p=b??a;
                if (p==null) { yield return "关联 · "+Short(id); continue; }
                string action=a==null?"新增":b==null?"删除":"影响";
                yield return $"{action} · {Short(p.layerId)} / {Short(p.kind)} · {Short(id)}";
                if (a!=null && b!=null && (a.kind!=b.kind || a.layerId!=b.layerId))
                    yield return $"原层与类型 {Short(a.layerId)} / {Short(a.kind)}";
                if (a==null || b==null || a.anchor!=b.anchor)
                    yield return "位置 "+(a!=null && b!=null?Point(a.anchor)+" → ":"")+Point(p.anchor);
                if (a!=null && b!=null && a.size!=b.size)
                    yield return $"尺寸 {Point(a.size)} → {Point(b.size)}";
                else if ((a==null || b==null) && p.size!=Vector2.zero) yield return "尺寸 "+Point(p.size);
                if ((a?.visualOffset??Vector2.zero)!=(b?.visualOffset??Vector2.zero))
                    yield return $"美术偏移 {Point(a?.visualOffset??Vector2.zero)} → {Point(b?.visualOffset??Vector2.zero)}";
                if ((a?.variant??"")!=(b?.variant??"")) yield return $"变体 {Short(a?.variant)} → {Short(b?.variant)}";
                if ((a?.visualKey??"")!=(b?.visualKey??"")) yield return "表现 "+Change(a?.visualKey,b?.visualKey);
                if (a!=null && b!=null && ((a.blueprintId??"")!=(b.blueprintId??"") || (a.libraryId??"")!=(b.libraryId??"") || a.blueprintRevision!=b.blueprintRevision))
                    yield return $"蓝图 {Change(a.blueprintId,b.blueprintId)} · v{a.blueprintRevision} → v{b.blueprintRevision} 库 {Change(a.libraryId,b.libraryId)}";
                else if (!string.IsNullOrEmpty(p.blueprintId)) yield return $"蓝图 {Short(p.blueprintId)} · v{p.blueprintRevision}";
                if (a?.blueprintId!=b?.blueprintId && !string.IsNullOrEmpty(a?.blueprintId)) yield return "移除引用 "+Short(a.blueprintId);
                var cells=(a?.cells??Array.Empty<Cell>()).ToDictionary(x=>x.id);
                int count=0;
                foreach (var cell in b?.cells??Array.Empty<Cell>())
                {
                    cells.TryGetValue(cell.id,out var prior);
                    var row=CellChange(prior,cell);
                    cells.Remove(cell.id);
                    if (row!=null && ++count<=4) yield return row;
                }
                foreach (var deleted in cells.Values)
                    if (++count<=4) yield return CellChange(deleted,null);
                if (count>4) yield return $"另有 {count-4} 格变化，展开查阅";
                foreach (var link in Relations(a,b)) yield return link;
                foreach (var field in Fields(a?.fields??Array.Empty<Field>(),b?.fields??Array.Empty<Field>())) yield return field;
            }
        }

        // 完整值只在展开时构造。切房或更换票据时不能沿用上一份展开内容。
        [NonSerialized] private Plan _displayPlan;
        [NonSerialized] private EmberRoomCanvas _displayRoom;
        [NonSerialized] private string[] _summary;
        [NonSerialized] private string _details;
        [NonSerialized] private bool _expanded;
        [NonSerialized] private int _detailPage;

        private void DrawChanges(EmberRoomCanvas c,Document before)
        {
            var p=c.Preview;
            var impact=p.Impact;
            void Line(string text) => GUILayout.Label(text,EditorStyles.wordWrappedLabel);
            GUILayout.Label($"房间 {Short(c.Key.roomId)} · {Short(c.Edit.Slot)}",EditorStyles.boldLabel);
            foreach (var error in impact.applyBlocks) EditorGUILayout.HelpBox("应用阻断 · "+error,MessageType.Error);
            foreach (var warning in impact.warnings) EditorGUILayout.HelpBox("警告 · "+warning,MessageType.Warning);
            foreach (var room in impact.affectedRooms) Line($"目标 {room.levelId} / {room.roomId} · {room.placementId}");
            foreach (var file in impact.files) Line("写入 "+file);
            if (p.NoChange || p.LocalSyncOnly) Line(c.Status);
            if (impact.writes.Length!=0)
                Line($"写入 {impact.writes.Length} 格 · "+string.Join("、",impact.writes.Take(2).Select(a=>Short(a.layer)+a.cell)));
            _expanded=EditorGUILayout.Foldout(_expanded,"完整字段、标识与摘要",true);
            if (_expanded)
            {
                _details??="摘要 "+p.Digest+"\n房间 "+Codec.Json(c.Key)+"\n影响 "+Codec.Json(impact)+
                    "\n之前 "+Codec.Json(before)+"\n之后 "+Codec.Json(p.After);
                const int length=600;
                int last=(_details.Length-1)/length;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("上一页")) _detailPage=Math.Max(0,_detailPage-1);
                    GUILayout.Label($"{_detailPage+1} / {last+1}");
                    if (GUILayout.Button("下一页")) _detailPage=Math.Min(last,_detailPage+1);
                }
                int start=_detailPage*length;
                Line(_details.Substring(start,Math.Min(length,_details.Length-start)));
            }
            _summary??=Differences(before,p.After,impact).ToArray();
            foreach (var row in _summary) Line(row);
        }

        private void Leave()
        {
            foreach (var item in _rooms.Values)
            {
                try { item.Close(); }
                catch (Exception error) { _message=error.Message; _messageError=true; }
            }
            _displayRoom=null; _displayPlan=null; _details=null; _summary=null;
            _rooms.Clear();
            _room=null;
            _blocked=null;
            _sample?.Dispose();
            _sample=null;
        }

        private void ShowRoom(RoomKey key,string slot,string page)
        {
            if (!HasAccess || EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active)
                throw new InvalidOperationException("当前不能进入房间制作");
            if (EmberLevelAdapters.Get(key.adapterId) is not IEmberLevelEditProvider provider)
                throw new InvalidOperationException("当前房间适配器不可用");
            string id=EmberLevelDraftStore.DraftPath(key,slot);
            if (!_rooms.TryGetValue(id,out var target))
            {
                var edit=EmberLevelEditSession.Open(key,slot);
                if (Codec.Equal(edit.CurrentScope,new Scope())) edit.SetScope(new Scope {linked=true});
                target=new EmberRoomCanvas(edit,provider,()=>this && _room==target && HasAccess &&
                    edit.HasHost,Repaint,ShowRoom);
                target.Workbench=this;
                target.Lookup=entry=>_rooms.TryGetValue(EmberLevelDraftStore.DraftPath(entry.key,entry.slot),out var other)
                    ?other.Thumbnail():null;
                _rooms.Add(id,target);
            }
            if (!target.Alive) throw new InvalidOperationException("房间提供者已更换");
            if (!string.IsNullOrEmpty(page)) target.Extensions.Single(x=>x.id==page && IsPage(x));
            CancelStroke();
            _placing=false;
            if (_room!=target) _room?.PanelState.environment?.Pause();
            _room?.Suspend();
            _blocked=null;
            _room=target;
            _room.Page=page??"";
            if (_room.Extensions.Any(x=>x.id==page && x.inspector!=null)) { _room.Right=true; _room.RightScroll=Vector2.zero; }
            _room.Display.SetWhite(_room.White);
            _room.Prune();
            Repaint();
        }

        internal void OpenExample()
        {
            if (!HasAccess || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("示例不可用");
            if (_sample==null)
            {
                var sample=new EmberWorkbenchSample();
                if (EmberLevelAdapters.GetForCleanup(sample.Id)!=null) throw new InvalidOperationException("示例 ID 已占用");
                _sample=sample;
                EmberLevelAdapters.Register(sample,"",()=>this && _sample==sample);
            }
            var entry=_sample.Rooms.First();
            ShowRoom(entry.key,entry.slot,"");
        }

        private void Entry()
        {
            using var disabled=new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active);
            if (_messageError && !EmberLevelAdapters.All.Any()) EditorGUILayout.HelpBox(_message,MessageType.Error);
            if (GUILayout.Button("房间制作   /   打开独立示例"))
            {
                Run(OpenExample);
                if (_room==null) { _sample?.Dispose(); _sample=null; }
                GUIUtility.ExitGUI();
            }
            var entries=new List<EmberRoomEntry>();
            var errors=new List<string>();
            foreach (var source in EmberLevelAdapters.All.OfType<IEmberWorkbenchSource>())
            {
                try { entries.AddRange(source.Rooms.Where(r=>r?.key?.adapterId==source.Id).ToArray()); }
                catch (Exception error) { errors.Add(source.Id+" · "+error.Message); }
            }
            _entryError=string.Join(" / ",errors);
            if (errors.Count!=0) GUILayout.Label(new GUIContent(_entryError,_entryError),EditorStyles.helpBox,GUILayout.Height(36));
            if (entries.Count==0) return;
            _entryIndex=Mathf.Clamp(_entryIndex,0,entries.Count-1);
            using (new EditorGUILayout.HorizontalScope())
            {
                _entryIndex=EditorGUILayout.Popup(_entryIndex,RoomLabels(entries));
                if (GUILayout.Button("制作",GUILayout.Width(60)))
                {
                    var entry=entries[_entryIndex];
                    Run(()=>ShowRoom(entry.key,entry.slot,""));
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static string[] RoomLabels(IReadOnlyList<EmberRoomEntry> entries)
        {
            var titles=entries.Select(r=>(r.label+" · "+r.slot).Replace('/','／')).ToArray();
            var duplicates=titles.GroupBy(t=>t).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
            for (int i=0;i<titles.Length;i++)
                if (duplicates.Contains(titles[i])) titles[i]=$"{i+1} · {titles[i]}";
            return titles;
        }

        private static bool IsPage(EmberWorkbenchExtension x) => x.panel is EmberPanel.Page or EmberPanel.Graph;
        private void RoomGUI()
        {
            using var batch=EmberExtensionProject.BeginCheckBatch();
            if (_blocked!=null || Current==null || EmberLevelTrialSession.Active || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (_room?.HasHost==true && _room.Making==null) _room.Blur();
                // 故障可能发生在 Layout 阶段，恢复栏不能依赖中断的 GUILayout 控件树。
                float width=Mathf.Max(100,position.width-8);
                EditorGUI.HelpBox(new Rect(4,2,width,27),_blocked??"房间制作已暂停，请先退出运行或恢复权限。",MessageType.Warning);
                if (EmberLevelTrialSession.Active && GUI.Button(new Rect(4,77,width,20),"停止并恢复")) EmberLevelTrialSession.Stop();
                if (_blocked!=null && Current!=null && !EditorApplication.isPlayingOrWillChangePlaymode &&
                    GUI.Button(new Rect(4,31,width,20),"重试房间")) { _blocked=null; GUIUtility.ExitGUI(); }
                if (!EmberLevelTrialSession.Active && GUI.Button(new Rect(4,54,width,20),"返回 Scene")) { Leave(); GUIUtility.ExitGUI(); }
                return;
            }
            try { DrawWorkbench(_room); }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                string message=error.Message;
                try { _room?.Cancel(); }
                catch (Exception cleanup) { message+=" · "+cleanup.Message; }
                if (_room!=null) _room.Status=message;
                if (Event.current.type==EventType.Layout || Event.current.type==EventType.Repaint)
                {
                    _blocked="房间绘制失败，草稿保留 · "+message;
                    Repaint();
                    if (_room!=null) _room.Page="";
                    GUIUtility.ExitGUI();
                }
                Repaint();
            }
        }

        private static void Perform(EmberRoomCanvas c,Action action)
        {
            action();
            GUI.FocusControl(null);
            EditorGUIUtility.editingTextField=false;
            GUIUtility.ExitGUI();
        }

        internal void DrawWorkbench(EmberRoomCanvas c)
        {
            var game=c.Making?.View;
            float w=game?.Width??position.width,h=game?.Height??position.height;
            var edit=c.Edit;
            var doc=edit.Snapshot();
            var frame=c.Frame(doc);
            var ex=c.Extensions;
            if (c.Page!="" && !ex.Any(x=>IsPage(x) && x.id==c.Page)) { c.Cancel(); c.Page=""; }
            if (c.Page!="" && Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Escape &&
                !EditorGUIUtility.editingTextField) { c.Cancel(); Event.current.Use(); }
            var s=c.Scope;
            float x=5,y=4;
            Rect Next(float width)
            {
                if (x+width>w-3) { x=5; y+=25; }
                var rect=new Rect(x,y,width,22);
                x+=width+3;
                return rect;
            }
            void Button(string title,Action action,float width=58,bool active=false)
            {
                var prior=GUI.backgroundColor;
                if (active) GUI.backgroundColor=new Color(.39f,.85f,.67f);
                bool click=GUI.Button(Next(width),title);
                GUI.backgroundColor=prior;
                if (click) Perform(c,action);
            }
            void Page(string id)
            {
                c.Cancel();
                c.Page=id;
                if (ex.Any(x=>x.id==id && x.inspector!=null)) { c.Right=true; c.RightScroll=Vector2.zero; }
            }
            if (game!=null)
            {
                Button("继续",c.Making.ToggleEdit);
                Button("重试",c.Making.Retry);
                Button("结束",EmberLevelTrialSession.Stop);
            }
            else Button("Scene",Leave);
            Button("房间",()=>Page(""),48,c.Page=="");
            foreach (var ext in ex.Where(IsPage)) Button(ext.title,()=>Page(ext.id),72,c.Page==ext.id);
            var key=edit.Key;
            var rooms=c.Source?.Rooms.Where(r=>r?.key?.adapterId==key.adapterId).ToArray();
            if (game==null && rooms?.Length>0)
            {
                int i=Array.FindIndex(rooms,r=>r.slot==edit.Slot && Codec.Equal(r.key,key));
                var roomLabels=RoomLabels(rooms);
                if (i<0)
                {
                    // 未列出的另存槽只作为当前值，不改变目录索引，也不冒充首项。
                    i=rooms.Length;
                    roomLabels=roomLabels.Append(("当前 · "+edit.Slot+" · "+key.roomId).Replace('/','／')).ToArray();
                }
                int next=EditorGUI.Popup(Next(150),i,roomLabels);
                if (rooms.Length>1 || i==rooms.Length)
                {
                    if (GUI.Button(Next(24),new GUIContent("<","上一房槽"))) next=i==0?rooms.Length-1:i-1;
                    if (GUI.Button(Next(24),new GUIContent(">","下一房槽"))) next=i+1>=rooms.Length?0:i+1;
                }
                if (i!=next && next>=0 && next<rooms.Length)
                    Perform(c,()=>ShowRoom(rooms[next].key,rooms[next].slot,""));
            }
            Button(c.White?"白盒 B":"美术 B",()=>c.SetWhite(!c.White),68,c.White);
            Button("判定 H",()=>c.Overlay=!c.Overlay,64,c.Overlay);
            if (ex.Any(a=>a.panel==EmberPanel.Graph && a.id==c.Page))
                GUI.Label(Next(257),"图操作请用 Unity 的撤销和重做",EditorStyles.boldLabel);
            else
            {
                Button("撤销",()=>c.History(false),46);
                Button("重做",()=>c.History(true),46);
                Button("保存草稿",c.Save,76);
                if (game==null) Button("应用差异",c.ReviewApply,80,c.Review!=null);
            }
            var trial=ex.FirstOrDefault(a=>a.panel==EmberPanel.Trial);
            if (game==null && c.Page=="" && EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial))
            {
                if (c.Source is IEmberMakingSource)
                {
                    if (c.Source is EmberWorkbenchSample sample) sample.HostSelector(Next(130));
                    Button("放试跳点",()=>{ c.Cancel(); c.PickStart=true; c.Status="点击稳定支撑面"; },78,c.PickStart);
                    Button("制作试玩",()=>EmberLevelTrialSession.StartMaking(c,c.StartPoint??
                        throw new InvalidOperationException("请先放试跳点")),78);
                }
                else if (trial==null) GUI.Label(Next(160),"未接制作 · 使用完整重开",EditorStyles.centeredGreyMiniLabel);
                trial?.draw?.Invoke(c,Next(156));
            }

            x=5; y+=26;
            Button(c.Left?"收起层":"展开层",()=>{c.Left=!c.Left;if(w<740 && c.Left)c.Right=false;});
            Button(c.Right?"收属性":"展属性",()=>{c.Right=!c.Right;if(w<740 && c.Right)c.Left=false;});
            int mode=GUI.Toolbar(Next(148),(int)s.mode,new[]{"全部","单层","自选"});
            if (mode!=(int)s.mode) Perform(c,()=>{
                s.mode=(Ember.LevelAuthoring.Editor.Editing.SelectionMode)mode;
                if (string.IsNullOrEmpty(s.active)) s.active=doc.layers.First().id;
                c.SetScope(s);
            });
            using (new EditorGUI.DisabledScope(s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single || c.Mode==EmberCanvasMode.Gameplay))
                Button("联动",()=>{s.linked=!s.linked;c.SetScope(s);},45,s.linked);
            float[] steps={0,1,.5f,.25f};
            int snap=EditorGUI.Popup(Next(94),Array.IndexOf(steps,c.Snap),new[]{"吸附关","吸附 1","吸附 0.5","吸附 0.25"});
            if (snap>=0 && steps[snap]!=c.Snap) { c.Cancel(); c.Snap=steps[snap]; }
            Button("全房",()=>c.Fit(new Rect(Vector2.zero,doc.size)),48);
            Button("镜头",()=>c.Fit(frame.camera),48);
            Button("辅助线",()=>c.HideGuides=!c.HideGuides,62,!c.HideGuides);
            string[] labels={"网格","房框","镜头","接口","作用区","测量","对齐"};
            var maskRect=Next(90);
            int mask=EditorGUI.MaskField(maskRect,(int)c.Guides,labels);
            c.Guides=(EmberGuides)(mask&127);
            if (Event.current.type==EventType.Repaint)
            {
                var label=new Rect(maskRect.x+2,maskRect.y+1,maskRect.width-21,maskRect.height-2);
                EditorGUI.DrawRect(label,EditorGUIUtility.isProSkin?new Color(.3f,.3f,.3f):new Color(.8f,.8f,.8f));
                GUI.Label(label,c.Guides==EmberGuides.All?"全部显示":c.Guides==0?"全部隐藏":"分项显示",EditorStyles.centeredGreyMiniLabel);
            }
            Button("取消",c.Cancel,48);
            if (w<740 && c.Left && c.Right)
            {
                if (c.Review!=null || c.FieldName!=null || ex.Any(a=>a.id==c.Page && a.inspector!=null)) c.Left=false;
                else c.Right=false;
            }
            float left=c.Left?Mathf.Min(214,w*.42f):0,right=c.Right?Mathf.Min(248,w*.46f):0;

            y+=27;
            float height=Mathf.Max(1,h-y-51);
            var canvas=new Rect(left,y,Mathf.Max(1,w-left-right),height);
            c.SetViewport(canvas);
            game?.Align(canvas);
            var ev=Event.current;
            if (ev.type==EventType.KeyDown && ev.keyCode==KeyCode.Escape && c.FieldName!=null &&
                string.IsNullOrEmpty(UnityEngine.Input.compositionString))
            { c.Cancel(); GUI.FocusControl(null); ev.Use(); }
            if (c.Page=="")
            {
                if (c.Input(ev,game?.Focused??(focusedWindow==this))) GUIUtility.ExitGUI();
                c.Draw();
            }
            else ex.Single(a=>IsPage(a) && a.id==c.Page).draw(c,canvas);
            if (game!=null)
            {
                var shade=new Color(.08f,.1f,.11f,.97f);

                EditorGUI.DrawRect(new Rect(0,h-51,w,51),shade);
                if (left>0) EditorGUI.DrawRect(new Rect(0,y,left,height),shade);
                if (right>0) EditorGUI.DrawRect(new Rect(w-right,y,right,height),shade);
            }
            if (left>0) LeftPanel(c,doc,ex,new Rect(0,y,left,height));
            if (right>0) RightPanel(c,doc,frame,ex,new Rect(w-right,y,right,height));
            GUI.Label(new Rect(7,h-50,w-14,21),$"{edit.Key.roomId} / {edit.Slot}   ·   v{edit.Version}   历史 {edit.Cursor}/{edit.HistoryCount}    {c.Pointer:F2}    {s.zoom:0.#} 点/格    {string.Join(" ",doc.layers.Where(a=>s.Includes(a.id) && !s.layers.Contains(a.id)).Select(a=>a.id))}");
            GUI.Label(new Rect(7,h-29,w-14,26),new GUIContent((game==null?"":"暂停编辑 · ")+c.Status,c.Status),EditorStyles.helpBox);
        }

        private static string[] Toggle(string[] list,string id) => list.Contains(id)?list.Where(x=>x!=id).ToArray():list.Append(id).ToArray();

        private static void LeftPanel(EmberRoomCanvas c,Document doc,EmberWorkbenchExtension[] extensions,Rect area)
        {
            GUILayout.BeginArea(area);
            try
            {
                var tabs=new[]{"图层","画笔","对象","片段"};
                int index=GUILayout.Toolbar(Array.IndexOf(tabs,c.Library),tabs);
                if (tabs[index]!=c.Library) Perform(c,()=>{c.Cancel();c.Library=tabs[index];});
                using var scroll=new EditorGUILayout.ScrollViewScope(c.LeftScroll);
                c.LeftScroll=scroll.scrollPosition;
                var s=c.Scope;
                if (index==0)
                {
                    string[] tools={"移动","仅美术","仅玩法","测量"};
                    int tool=GUILayout.SelectionGrid(string.IsNullOrEmpty(s.tool)?(int)c.Mode:-1,tools,2);
                    if (tool>=0 && (tool!=(int)c.Mode || !string.IsNullOrEmpty(s.tool))) Perform(c,()=>c.SelectTool((EmberCanvasMode)tool));
                    foreach (var layer in doc.layers.OrderByDescending(l=>l.order).ThenBy(l=>l.id,StringComparer.Ordinal))
                    {
                        EditorGUILayout.Space(5);
                        string id=layer.id;
                        bool picked=s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.All || (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single?s.active==id:s.selectedLayers.Contains(id));
                        if (GUILayout.Toggle(picked,id,EditorStyles.miniButton)!=picked)
                        {
                            s.active=id;
                            if (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.All) s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single;
                            else if (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Custom) s.selectedLayers=Toggle(s.selectedLayers,id);
                            Perform(c,()=>c.SetScope(s));
                        }
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            void Switch(string name,bool on,Action action)
                            {
                                if (GUILayout.Toggle(on,name,EditorStyles.miniButton)!=on)
                                    Perform(c,()=>{action();c.SetScope(s);});
                            }
                            Switch("显",!s.hidden.Contains(id),()=>s.hidden=Toggle(s.hidden,id));
                            Switch("锁",s.layers.Contains(id),()=>s.layers=Toggle(s.layers,id));
                            Switch("淡",s.dimmed.Contains(id),()=>s.dimmed=Toggle(s.dimmed,id));
                            Switch("独",s.solo==id,()=>s.solo=s.solo==id?"":id);
                        }
                        if (!string.IsNullOrEmpty(layer.readOnlyReason)) GUILayout.Label(layer.readOnlyReason,EditorStyles.wordWrappedLabel);
                    }
                }
                else
                {
                    var panel=new[]{EmberPanel.Tools,EmberPanel.Tools,EmberPanel.Objects,EmberPanel.Fragments}[index];
                    var tools=extensions.Where(x=>x.panel==panel).ToArray();
                    if (tools.Length==0) GUILayout.Label("尚未提供"+c.Library);
                    foreach (var tool in tools)
                    {
                        if (tool.layout!=null) tool.layout(c);
                        else if (tool.pointer==null) tool.draw?.Invoke(c,EditorGUILayout.GetControlRect(false,100));
                        else if (GUILayout.Button(tool.title)) Perform(c,()=>c.SelectTool(EmberCanvasMode.Move,tool.id));
                    }
                    if (GUILayout.Button("返回选择")) Perform(c,()=>c.SelectTool(EmberCanvasMode.Move));
                }
            }
            finally { GUILayout.EndArea(); }
        }

        private void RightPanel(EmberRoomCanvas c,Document doc,EmberCanvasFrame frame,EmberWorkbenchExtension[] extensions,Rect area)
        {
            GUILayout.BeginArea(area);
            try
            {
                if (_displayPlan!=c.Preview || _displayRoom!=c)
                {
                    if (c.Preview!=null && (_displayPlan==null || _displayRoom!=c || c.Review!=null) && c.FieldName==null)
                        c.RightScroll=Vector2.zero;
                    _displayPlan=c.Preview;
                    _displayRoom=c;
                    _summary=null;
                    _details=null;
                    _expanded=false;
                    _detailPage=0;
                }
                using var scroll=new EditorGUILayout.ScrollViewScope(c.RightScroll);
                c.RightScroll=scroll.scrollPosition;
                void Act(string title,Action action)
                {
                    if (GUILayout.Button(title)) Perform(c,action);
                }
                void Text(string t) => GUILayout.Label(t,EditorStyles.wordWrappedLabel);
                if (c.Review!=null)
                {
                    GUILayout.Label(c.Review,EditorStyles.boldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Act("确认 · "+c.Review,c.Confirm);
                        Act("取消",c.Cancel);
                    }
                    DrawChanges(c,c.Before);
                    if (c.Source is IEmberRoomGeometry or IEmberEnvironmentSource)
                    {
                        Text("定义引用");
                        EmberRoomPanels.References(c.Source.Read(c.Key).references.Prepend(c.Key).GroupBy(k=>Codec.Hash(k)).Select(g=>g.First()));
                    }
                    return;
                }
                if (c.Preview!=null && c.FieldName==null) DrawChanges(c,doc);
                var inspector=extensions.FirstOrDefault(x=>x.id==c.Page)?.inspector;
                if (inspector!=null) { inspector(c); return; }
                var ids=c.Scope.selection;
                var focus=doc.parts.Where(p=>ids.Contains(p.id)).ToArray();
                GUILayout.Label("属性  /  "+focus.Length,EditorStyles.boldLabel);
                Text(string.Join(" · ",ids));
                if (focus.Length==1)
                {
                    var part=focus[0];
                    if (!string.IsNullOrEmpty(part.blueprintId))
                        Text($"蓝图 {part.libraryId} / {part.blueprintId} v{part.blueprintRevision}\n放置 {part.placementId}\n摘要 {part.blueprintHash}");
                    Text($"位置 {part.anchor:F2}\n尺寸 {part.size:F2}\n美术偏移 {part.visualOffset:F3}");
                    if (c.FieldName==null)
                    {
                        Act(c.Mode==EmberCanvasMode.Visual?"编辑美术偏移":"编辑位置",()=>c.BeginNumber(false));
                        if (c.CanResize(doc,part.id)) Act("编辑尺寸",()=>c.BeginNumber(true));
                    }
                    else
                    {
                        GUILayout.Label(c.FieldName);
                        EditorGUI.BeginChangeCheck();
                        var v=EditorGUILayout.Vector2Field("",c.Value);
                        if (EditorGUI.EndChangeCheck()) c.PreviewNumber(v);
                        Act("确认数值",c.Confirm);
                        Act("取消数值",c.Cancel);
                    }
                    if (c.Mode!=EmberCanvasMode.Visual)
                        foreach (var b in part.bindings) Act("解绑 "+b.id+" → "+b.ownerId,()=>c.Unbind(part.id,b.id));
                }
                if (focus.Length>=2 && c.Mode!=EmberCanvasMode.Visual) Act("建立组",c.Group);
                foreach (var g in doc.groups.Where(x=>x.members.Any(ids.Contains)))
                {
                    Text("组 · "+string.Join("、",g.members));
                    if (c.Mode!=EmberCanvasMode.Visual) Act("解组（保留绑定）",()=>c.Ungroup(g.id));
                }
                foreach (var ext in extensions.Where(x=>x.panel==EmberPanel.Properties))
                    if (ext.layout!=null) ext.layout(c);
                    else ext.draw?.Invoke(c,EditorGUILayout.GetControlRect(false,25));
                if (c.Preview!=null && c.FieldName!=null) DrawChanges(c,doc);
                foreach (var issue in frame.issues) Act("定位 · "+issue.message,()=>c.Locate(issue.point,issue.member));
                EditorGUILayout.Space(8);
                if (c.Making!=null) return;
                GUILayout.Label("草稿与交换",EditorStyles.boldLabel);
                c.SlotName=EditorGUILayout.TextField(c.SlotName);
                using (new EditorGUILayout.HorizontalScope())
                {
                    Act("另存槽",()=>{c.Edit.SaveCopy(c.SlotName);c.Status="已另存 "+c.SlotName;});
                    Act("打开槽",()=>c.Jump(c.Key,c.SlotName));
                }
                Act("导出含历史 · 复制路径",()=>c.Export(true));
                Act("导出已应用 · 复制路径",()=>c.Export(false));
                void Import(ImportMode mode)
                {
                    string file=EditorUtility.OpenFilePanel("选择草稿","UserSettings/Ember/LevelExports","json");
                    if (file!="") c.ReviewImport(File.ReadAllBytes(file),mode);
                }
                Act("导入空槽",()=>Import(ImportMode.NewSlot));
                Act("合并草稿",()=>Import(ImportMode.Merge));
                Act("丢弃预览",c.ReviewDiscard);
                Text(c.Status);
            }
            finally { GUILayout.EndArea(); }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberLevelWorkbench OpenRoom(RoomKey key,string slot,string page="")
        {
            var window=FindWindow();
            window.ShowRoom(key,slot,page);
            return window;
        }
        #endregion
    }
}
