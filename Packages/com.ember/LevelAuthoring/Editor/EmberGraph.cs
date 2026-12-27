using System;
using System.Collections.Generic;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Edge = Ember.LevelAuthoring.Editor.EmberRoomGraphConnection;

namespace Ember.LevelAuthoring.Editor
{
    public sealed class EmberGraphCandidate
    {
        public string id, summary, leftError, rightError, externalRevision, expectedBusiness;
        public EmberRoomGraphSnapshot after;
    }

    /// <summary>只读候选必须包含所有外部版本和业务后像。写入只允许修改 Targets，不保存或嵌套事务。</summary>
    public interface IEmberGraphCandidates : IEmberRoomGraphAdapter
    {
        EmberRoomEntry Room(Object graph, string node);
        EmberGraphCandidate[] Candidates(Object graph, Edge original, RoomKey room, string slot, Document draft);
        void WriteCandidate(Object graph, string operation, Edge original, EmberGraphCandidate candidate);
        string ReadBusiness(Object graph, string candidateId);
    }

    public sealed class EmberGraphTicket : IDisposable
    {
        internal EmberGraphTicket() { }
        internal EmberRoomCanvas canvas;
        internal Object graph;
        internal object registration;
        internal string adapter, stamp, revision;
        internal Edge edge;
        internal bool closed;
        public string Operation { get; internal set; }
        public string Candidate { get; internal set; }
        public string Impact { get; internal set; }
        public EmberRoomGraphSnapshot After { get; internal set; }
        public void Dispose() => closed=true;
    }

    public static partial class EmberRoomGraphService
    {
        #region 内部方法
        internal static IEmberGraphCandidates ResolveCandidates(string adapter, Object graph, EmberRoomCanvas c)
        {
            var edit = c.Edit;
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Require(adapter,graph) is not IEmberGraphCandidates source ||
                source.Read(graph).Nodes.Count(n=>Codec.Equal(source.Room(graph,n.Id)?.key,edit.Key))!=1)
                throw new InvalidOperationException("当前房间没有唯一图节点");
            return source;
        }

        internal static string MakingRevision(string adapter,Object graph,string node,RoomKey key,EmberLevelDescriptor level)
        {
            if (Require(adapter,graph) is not IEmberGraphCandidates source ||
                !Codec.Equal(source.Room(graph,node)?.key,key) ||
                source.Read(graph).Nodes.Count(n=>Codec.Equal(source.Room(graph,n.Id)?.key,key))!=1)
                throw new InvalidOperationException("图来源与启动房间不匹配");
            ResolveTrial(adapter,graph,node,level);
            return Codec.Value(new object[]{adapter,GlobalObjectId.GetGlobalObjectIdSlow(graph).ToString(),
                node,Revision(adapter,graph)});
        }

        private static string EdgeKey(Edge e) => Codec.Value(new object[] {e.FromRoom,e.FromPort,e.ToRoom,e.ToPort,e.Bidirectional});

        private static string Projection(EmberRoomGraphSnapshot snapshot)
        {
            var nodes = snapshot.Nodes.Select(n=>Codec.Value(new object[] {
                n.Id,n.Title,n.GraphPosition,n.GraphSize,n.Source ? GlobalObjectId.GetGlobalObjectIdSlow(n.Source).ToString() : "",
                n.Ports.Select(p=>Codec.Value(new object[] {p.Id,p.Enabled,p.Entrance,p.Exit,p.Anchor,p.Normal,p.WorldAnchor}))
                    .OrderBy(x=>x,StringComparer.Ordinal).ToArray()
            })).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            return Codec.Hash(Codec.Value(new object[] {snapshot.RequireOpposedNormals,snapshot.RequireWorldAlignment,
                snapshot.WorldTolerance,nodes,snapshot.Connections.Select(EdgeKey).OrderBy(x=>x,StringComparer.Ordinal).ToArray()}));
        }

        private static void CheckPair(EmberRoomGraphSnapshot before, Edge edge, EmberRoomGraphSnapshot after)
        {
            void Reject() => throw new InvalidOperationException("需要保留原图规则、其他连线与原端口，双端一起替换");
            if (before.RequireOpposedNormals!=after.RequireOpposedNormals ||
                before.RequireWorldAlignment!=after.RequireWorldAlignment || before.WorldTolerance!=after.WorldTolerance ||
                before.Connections.Count(e=>EdgeKey(e)==EdgeKey(edge))!=1 ||
                after.Connections.Count!=before.Connections.Count+1 ||
                after.Connections.Any(e=>EdgeKey(e)==EdgeKey(edge)) ||
                before.Nodes.Any(n=>after.Nodes.All(a=>a.Id!=n.Id))) Reject();
            var added = after.Connections.ToList();
            foreach (var old in before.Connections.Where(e=>EdgeKey(e)!=EdgeKey(edge)))
                if (added.RemoveAll(e=>EdgeKey(e)==EdgeKey(old))!=1) Reject();
            var left = added.SingleOrDefault(e=>e.FromRoom==edge.FromRoom && e.FromPort==edge.FromPort);
            var right = added.SingleOrDefault(e=>e.ToRoom==edge.ToRoom && e.ToPort==edge.ToPort);
            if (left==null || right==null || left==right || left.ToRoom!=right.FromRoom ||
                left.Bidirectional!=edge.Bidirectional || right.Bidirectional!=edge.Bidirectional) Reject();
            var errors = EmberRoomGraphRules.Validate(after);
            if (errors.Length>0) throw new InvalidOperationException(string.Join(" · ",errors));
        }

        private static string TargetsStamp(Object[] targets)
        {
            return Codec.Hash(Codec.Value(targets.Select(t=>{
                string path=AssetDatabase.GetAssetPath(t);
                if (!t || !path.StartsWith("Assets/",StringComparison.Ordinal) || !System.IO.File.Exists(path))
                    throw new InvalidOperationException("图目标必须是已保存的项目资产");
                return GlobalObjectId.GetGlobalObjectIdSlow(t)+" "+path+" "+ApplyTransaction.Stamp(path);
            }).OrderBy(x=>x,StringComparer.Ordinal).ToArray()));
        }

        private static EmberGraphCandidate Build(EmberGraphTicket ticket, out string stamp)
        {
            var c = ticket.canvas;
            var graph = ticket.graph;
            var adapter = ticket.adapter;
            var source = ResolveCandidates(adapter,graph,c);
            if (!ReferenceEquals(Adapters[adapter],ticket.registration) || ticket.revision!=Revision(adapter,graph))
                throw new InvalidOperationException("原图或登记已变化");
            var before = source.Read(graph);
            var candidate = source.Candidates(graph,ticket.edge,c.Key,c.Edit.Slot,c.Edit.Snapshot()).Single(x=>x.id==ticket.Candidate);
            if (string.IsNullOrWhiteSpace(candidate.id) || string.IsNullOrWhiteSpace(candidate.externalRevision) ||
                string.IsNullOrWhiteSpace(candidate.expectedBusiness) || candidate.after==null ||
                !string.IsNullOrEmpty(candidate.leftError) || !string.IsNullOrEmpty(candidate.rightError))
                throw new InvalidOperationException("候选不完整 "+candidate.leftError+" "+candidate.rightError);
            CheckPair(before,ticket.edge,candidate.after);
            var targets=source.Targets(graph).Append(graph).Distinct().ToArray();
            if (candidate.after.Nodes.Any(n=>n.Source && !targets.Contains(n.Source)))
                throw new InvalidOperationException("候选节点未登记资产目标");
            stamp = Codec.Hash(Codec.Value(new object[] {Projection(before),Projection(candidate.after),TargetsStamp(targets),
                candidate.id,candidate.summary,candidate.externalRevision,candidate.expectedBusiness,
                c.Edit.Version,c.Edit.Slot,c.Key,Codec.Hash(c.Edit.Snapshot()),Codec.Hash(c.Source.Read(c.Key))}));
            ticket.Impact = candidate.summary+" · "+string.Join("、",targets.Select(t=>AssetDatabase.GetAssetPath(t)));
            return candidate;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberGraphTicket PreviewInsertion(string adapter,Object graph,EmberRoomCanvas canvas,Edge edge,string candidateId)
        {
            ResolveCandidates(adapter,graph,canvas);
            canvas.Cancel();
            var ticket = new EmberGraphTicket {canvas=canvas,graph=graph,adapter=adapter,edge=edge,Candidate=candidateId,
                registration=Adapters[adapter],revision=Revision(adapter,graph),Operation=Guid.NewGuid().ToString("N")};
            ticket.After = Build(ticket,out ticket.stamp).after;
            canvas.OwnPreview(ticket);
            return ticket;
        }

        public static void ConfirmInsertion(EmberGraphTicket ticket)
        {
            if (ticket.closed) throw new InvalidOperationException("图预览已失效");
            ticket.Dispose();
            EmberLevelAccess.RequireWrite();
            var candidate = Build(ticket,out var stamp);
            if (stamp!=ticket.stamp) throw new InvalidOperationException("图候选或引用已变化");
            string projection=Projection(candidate.after), business=candidate.expectedBusiness;
            var graph=ticket.graph;
            Mutate(ticket.adapter,graph,ticket.revision,"双端插入房间",a=>{
                if (!ReferenceEquals(ticket.registration,Adapters[ticket.adapter]))
                    throw new InvalidOperationException("图登记已变化");
                var source=(IEmberGraphCandidates)a;
                source.WriteCandidate(graph,ticket.Operation,ticket.edge,candidate);
                if (Projection(source.Read(graph))!=projection || source.ReadBusiness(graph,ticket.Candidate)!=business)
                    throw new InvalidOperationException("双端或业务回读不符，撤销本组");
            },true);
            ticket.canvas.Repaint();
        }
        #endregion
    }
}
