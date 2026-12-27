using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal sealed class EmberTerrainBrush
    {
        #region 内部参数
        private readonly HashSet<string> _selection=new();
        private readonly HashSet<Vector2Int> _stroke=new();
        private Vector2Int _start,_last;
        private string _owner;
        private string _previewStatus;
        private int _mode;
        private readonly EmberTerrainStroke _input=new();
        internal readonly EmberWorkbenchExtension Tool;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Layout(EmberRoomCanvas canvas)
        {
            var d=canvas.Edit.Snapshot();
            var projection=canvas.Objects.Terrain;
            var parts=d.parts.Where(projection.Policy.Owns).Where(p=>canvas.Scope.Includes(p.layerId)).ToArray();
            if (parts.Length==0) { GUILayout.Label("当前范围无地形成员"); return; }
            int index=Math.Max(0,Array.FindIndex(parts,p=>p.id==_owner));
            var part=parts[EditorGUILayout.Popup(index,parts.Select(p=>p.layerId+" / "+p.id).ToArray())];
            if (_owner!=part.id)
            {
                _owner=part.id;
                _selection.Clear();
                _input.material=part.cells.FirstOrDefault()?.material??"";
            }
            _selection.IntersectWith(part.cells.Select(c=>c.id));
            if (GUILayout.Button(canvas.Scope.tool==Tool.id?"地形画笔 · 已启用":"启用地形画笔"))
                canvas.SelectTool(EmberCanvasMode.Move,Tool.id);
            _mode=GUILayout.SelectionGrid(_mode,new[]{"框选","连通","增选","减选","绘制","擦除","移动"},2);
            GUILayout.Label($"已选 {_selection.Count} / {part.cells.Length} 格");
            if (_mode==6 && Linked(canvas,d,part))
                EditorGUILayout.HelpBox("联动需要整件选中。关闭联动可只移动格片。",MessageType.Info);
            if (GUILayout.Button("清空选区")) _selection.Clear();
            _input.owner=_owner;
            var width=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=52;
            try
            {
                _input.material=EditorGUILayout.TextField("材质",_input.material);
                _input.rule=EditorGUILayout.TextField("变体",_input.rule);
                _input.seed=EditorGUILayout.IntField("种子",_input.seed);
                _input.manual=EditorGUILayout.TextField("手工片",_input.manual);
            }
            finally { EditorGUIUtility.labelWidth=width; }
            void Apply(string label,EmberTerrainAction action)
            {
                if (!GUILayout.Button(label)) return;
                _input.action=action;
                _input.selected=_selection.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                canvas.Propose(_input.Set(canvas.Begin()));
                canvas.Confirm();
            }
            using (new EditorGUI.DisabledScope(_selection.Count==0))
            {
                Apply("更换材质",EmberTerrainAction.Material);
                Apply("应用变体与种子",EmberTerrainAction.Variant);
                Apply("锁定手工片",EmberTerrainAction.Lock);
                Apply("解锁为自动",EmberTerrainAction.Unlock);
                Apply("清除选格",EmberTerrainAction.Erase);
            }
            var rows=projection.Project(d);
            foreach (var c in part.cells)
            {
                var row=rows[c.id];
                if (row.problem!=null) EditorGUILayout.HelpBox(row.problem,MessageType.Warning);
                if (_selection.Contains(c.id)) GUILayout.Label($"{c.position} · {row.mask} · {row.style.label} · {c.seed}");
            }
        }

        private static bool Linked(EmberRoomCanvas canvas,Document d,Part p) =>
            canvas.Scope.linked && canvas.Scope.mode!=SelectionMode.Single &&
            (d.groups.Any(g=>g.members.Contains(p.id)) || p.bindings.Any(b=>b.required && b.follow) ||
             d.parts.Any(x=>x.bindings.Any(b=>b.ownerId==p.id && b.follow && b.required)));

        private void Propose(EmberRoomCanvas canvas,Command command)
        {
            canvas.Propose(command);
            _previewStatus=canvas.Status;
        }

        private void Cancel(EmberRoomCanvas canvas)
        {
            if (canvas.Preview!=null && _previewStatus!=null && canvas.Status==_previewStatus)
                canvas.Status="已取消地形预览";
            _previewStatus=null;
        }

        private void Pointer(EmberRoomCanvas canvas,EventType type,Vector2 local)
        {
            if (type==EventType.MouseUp) return;
            var d=canvas.Edit.Snapshot();
            var projection=canvas.Objects.Terrain;
            var policy=projection.Policy;
            var p=d.parts.First(x=>policy.Owns(x) && canvas.Scope.Includes(x.layerId) && (_owner==null || _owner==x.id));
            _owner=p.id;
            var point=Vector2Int.FloorToInt(local);
            if (type==EventType.MouseDown)
            {
                _stroke.Clear();
                _last=_start=point;
            }
            var grid=p.cells.ToDictionary(c=>c.position);
            if (_mode<4)
            {
                var picked=grid.Keys.Where(v=>v.x>=Math.Min(_start.x,point.x) && v.x<=Math.Max(_start.x,point.x) &&
                    v.y>=Math.Min(_start.y,point.y) && v.y<=Math.Max(_start.y,point.y)).ToHashSet();
                if (_mode==1)
                {
                    var rows=projection.Project(d);
                    picked.Clear();
                    var queue=new Queue<Vector2Int>();
                    if (grid.ContainsKey(point)) { queue.Enqueue(point); picked.Add(point); }
                    while (queue.Count!=0)
                    {
                        var a=queue.Dequeue();
                        var mask=rows[grid[a].id].mask;
                        for (int i=0;i<EmberTerrainProjection.Steps.Length;i++)
                        {
                            var b=a+EmberTerrainProjection.Steps[i];
                            if ((mask & (1<<i))==0 || picked.Contains(b) || !grid.TryGetValue(b,out var peer)) continue;
                            // 两端都认可当前边，不能沿已被策略裁掉的对角扩散。
                            int reverse=i<4?(i+2)%4:4+(i-2)%4;
                            if ((rows[peer.id].mask & (1<<reverse))==0) continue;
                            picked.Add(b);
                            queue.Enqueue(b);
                        }
                    }
                }
                if (_mode<2 && !Event.current.shift && !Event.current.control) _selection.Clear();
                foreach (var pos in picked)
                    if (_mode==3 || Event.current.control) _selection.Remove(grid[pos].id);
                    else _selection.Add(grid[pos].id);
                canvas.Status="地形 · 已选 "+_selection.Count+" 格";
                return;
            }
            if (_mode==6 && Linked(canvas,d,p))
            {
                if (p.cells.Length==0 || !_selection.SetEquals(p.cells.Select(c=>c.id)))
                    throw new InvalidOperationException("联动需选完整成员 "+p.id+"，或关闭联动仅移动格片");
                var move=canvas.Gesture;
                move.ids=new[]{p.id};
                move.from=_start;
                move.to=point;
                Propose(canvas,move);
                return;
            }
            int steps=Math.Max(1,Mathf.CeilToInt(Vector2.Distance(_last,point)));
            if (steps>4096) throw new InvalidOperationException("单段笔画过长");
            for (int i=0;i<=steps;i++) _stroke.Add(Vector2Int.RoundToInt(Vector2.Lerp(_last,point,(float)i/steps)));
            _last=point;
            _input.owner=p.id;
            _input.action=_mode==4?EmberTerrainAction.Paint:_mode==5?EmberTerrainAction.Erase:EmberTerrainAction.Move;
            _input.delta=point-_start;
            _input.points=_stroke.OrderBy(v=>v.x).ThenBy(v=>v.y).ToArray();
            _input.selected=(_mode==5?p.cells.Where(c=>_stroke.Contains(c.position)).Select(c=>c.id):_selection)
                .OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            if (_mode==5 && _input.selected.Length==0) return;
            Propose(canvas,_input.Set(canvas.Gesture));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberTerrainBrush()
        {
            Tool=new EmberWorkbenchExtension {id="ember.terrain",title="地形",panel=EmberPanel.Tools,
                pointer=Pointer,cancel=Cancel,layout=Layout,allowInMaking=true};
        }

        internal bool Selected(Shape shape) => shape.ownerId==_owner && _selection.Contains(shape.cellId);
        #endregion
    }
}
