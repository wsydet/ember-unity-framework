using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal partial class EmberWorkbenchSample : IEmberToneWorld
    {
        #region 内部参数
        [Serializable]
        private sealed class ToneGraph
        {
            public EmberToneSettings[] chapters={
                new() {mode=EmberToneMode.Explicit,toneId="T-A"},
                new() {mode=EmberToneMode.Explicit,toneId="T-B"}
            };
            public InitialRoom[] rooms={};
        }

        [Serializable]
        private sealed class InitialRoom
        {
            public int chapter;
            public EmberToneSettings initial;
        }

        private static readonly EmberToneCatalog SampleCatalog=new(1,
            new[]{new EmberToneDefinition("T-A","暖阳",0,"沙丘","金光"),
                  new EmberToneDefinition("T-B","寒夜",1,"雪原","夜色")},
            new[]{"沙丘","雪原"},new[]{"金光","夜色"},new[]{
                new EmberToneMaterial("地形","block",Array.Empty<string>(),true,"block","常态"),
                new EmberToneMaterial("交互物","switch",new[]{"T-A"},false,"switch","常态"),
                new EmberToneMaterial("交互物","switch.blue",new[]{"T-B"},false,"switch",ICE_SWITCH)});
        internal const string ICE_SWITCH="冰蓝机关";
        private ToneGraph _graph;
        private string _graphStamp;
        private string GraphPath => _folder+"chapters.settings";
        private readonly Stack<(int chapter,EmberToneSettings value)> _undoTone=new(),_redoTone=new();
        EmberToneCatalog IEmberToneWorld.Catalog => SampleCatalog;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void LoadGraph()
        {
            var bytes=ApplyTransaction.Read(GraphPath);
            _graph=bytes==null?new ToneGraph():Codec.Unpack<ToneGraph>(bytes);
            _graphStamp=Codec.HashBytes(bytes);
        }

        private EmberRoomEntry[] SampleRooms()
        {
            var entries=new List<EmberRoomEntry>{Entry("arc","回廊"),Entry("gallery","展厅"),Entry("deck","露台")};
            for (int i=0;i<_graph.rooms.Length;i++)
                entries.Add(Entry("tone-"+i,"章节 "+(_graph.rooms[i].chapter+1)+" · 房间 "+(i+1)));
            return entries.ToArray();
        }

        private InitialRoom Initial(string id) => id.StartsWith("tone-",StringComparison.Ordinal)?
            _graph.rooms[int.Parse(id.Substring(5))]:null;
        private int ChapterIndex(string id) => Initial(id)?.chapter??(id=="deck"?1:0);

        internal static Color ToneColor(EmberToneResult result)
        {
            Color tint=result.Background switch
            {
                "沙丘"=>new Color(.9f,.45f,.18f,.3f),
                "雪原"=>new Color(.05f,.7f,.72f,.3f),
                _=>Color.clear
            };
            return result.Effect switch
            {
                "金光"=>Color.Lerp(tint,new Color(1,.8f,.3f,.35f),.4f),
                "夜色"=>Color.Lerp(tint,new Color(.12f,.12f,.5f,.45f),.55f),
                _=>tint
            };
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        EmberToneChapter IEmberToneWorld.Chapter(EmberWorkspaceContext view)
        {
            int index=ChapterIndex(view.Stamp.Room);
            return new EmberToneChapter((index+1).ToString(),_graphStamp,_graph.chapters[index]);
        }

        void IEmberToneWorld.Change(EmberWorkspaceContext view,EmberToneChapter expected,
            EmberToneOperation operation,EmberToneSettings value)
        {
            EmberLevelAccess.RequireWrite();
            int index=ChapterIndex(view.Stamp.Room);
            if (EditorApplication.isPlayingOrWillChangePlaymode || view.Stamp.Source!=Id ||
                expected.Id!=(index+1).ToString() || _graphStamp!=expected.Revision)
                throw new InvalidOperationException("示例章节已失效");
            EmberTone.Validate(value);
            var graph=Codec.Copy(_graph);
            var history=operation==EmberToneOperation.UndoChapter?_undoTone:_redoTone;
            var previous=(index,graph.chapters[index]);
            switch (operation)
            {
                case EmberToneOperation.Chapter: graph.chapters[index]=value.Copy(); break;
                case EmberToneOperation.Create:
                    graph.rooms=graph.rooms.Append(new InitialRoom {chapter=index,initial=value.Copy()}).ToArray();
                    break;
                case EmberToneOperation.UndoChapter:
                case EmberToneOperation.RedoChapter:
                    if (history.Count==0 || history.Peek().chapter!=index)
                        throw new InvalidOperationException("当前章节没有可用历史");
                    graph.chapters[index]=history.Peek().value;
                    break;
                default: throw new InvalidOperationException("请使用房间草稿命令");
            }
            var key=Rooms.First().key;
            var stage=ApplyTransaction.Stage(key,GraphPath,_graphStamp,Codec.Pack(graph));
            ApplyTransaction.Write(key,"chapters",new List<ApplyTransaction.Item>{stage},()=>{
                if (!Codec.Equal(graph,Codec.Unpack<ToneGraph>(ApplyTransaction.Read(GraphPath))))
                    throw new IOException("示例章节回读不符");
            },()=>{});
            _graph=graph;
            _graphStamp=stage.after;
            if (operation==EmberToneOperation.Create) return;
            if (operation==EmberToneOperation.Chapter) _redoTone.Clear();
            else history.Pop();
            (operation==EmberToneOperation.UndoChapter?_redoTone:_undoTone).Push(previous);
        }
        #endregion
    }
}
