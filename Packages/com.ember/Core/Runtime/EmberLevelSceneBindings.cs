using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine.SceneManagement;

namespace Ember.Core
{
    /// <summary>由模式工厂提供。宿主完整路径和 GUID 至少提供一个，未指定项传 null。</summary>
    public sealed class EmberLevelSceneBinding
    {
        public string LevelId, HostId, HostPath, HostGuid;
        public string[] AuxiliaryIds = Array.Empty<string>();
    }

    /// <summary>主线程使用。业务适配器独占入口，先检查逻辑请求与配置来源，再取得本次进入权。</summary>
    public sealed class EmberLevelSceneBindings
    {
        #region 内部参数
        private readonly EmberModeSession _session;
        private readonly Dictionary<string, (EmberExtraIdentity Host, HashSet<string> Members)> _levels = new();
        private Entry _active;
        // 跨会话保留尚未排空的加载，避免旧回调释放新实例。
        private static readonly HashSet<Reservation> Pending = new();
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal EmberLevelSceneBindings(EmberModeSession session, EmberLevelSceneBinding[] rows)
        {
            _session = session;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.LevelId) || row.LevelId != row.LevelId.Trim() ||
                    !ids.Add(row.LevelId) || row.AuxiliaryIds == null ||
                    !session.Snapshot.TryResolveExtraIdentity(row.HostId, EmberExtraUsage.Gameplay, out var host) ||
                    !host.Matches(row.HostPath, row.HostGuid))
                    throw new InvalidOperationException("逻辑关卡重复或宿主错绑：" + row?.LevelId);
                var members = new HashSet<string>();
                foreach (var id in row.AuxiliaryIds)
                    if (!members.Add(id) || !session.Snapshot.TryResolveExtraIdentity(id, EmberExtraUsage.Auxiliary, out _))
                        throw new InvalidOperationException($"附加场景重复或未授权：{row.LevelId} / {id}");
                _levels.Add(row.LevelId, (host, members));
            }
        }

        public bool TryBegin(string levelId, string hostPath, string hostGuid, CancellationToken cancellation, out Entry entry)
        {
            entry = null;
            if (!_session.IsCurrent || _active != null || cancellation.IsCancellationRequested || levelId == null ||
                !_levels.TryGetValue(levelId, out var level) || !level.Host.Matches(hostPath, hostGuid)) return false;
            entry = _active = new Entry(this, levelId, level.Host, cancellation);
            return true;
        }

        /// <summary>进入失败或退出时释放。切换同宿主关卡须由业务先完成原位交接或退出。</summary>
        public sealed class Entry : IDisposable
        {
            private readonly EmberLevelSceneBindings _owner;
            private readonly CancellationToken _cancellation;
            public string LevelId { get; }
            public EmberExtraIdentity Host { get; }
            public bool IsCurrent => _owner._active == this && _owner._session.IsCurrent && !_cancellation.IsCancellationRequested;

            internal Entry(EmberLevelSceneBindings owner, string levelId, EmberExtraIdentity host, CancellationToken cancellation)
            {
                _owner = owner;
                LevelId = levelId;
                Host = host;
                _cancellation = cancellation;
            }

            public EmberTransitionOperation RequestGameplay(EmberStateMachine machine, object args)
            {
                if (!IsCurrent || machine.ModeSession != _owner._session)
                    throw new InvalidOperationException("关卡入口已过期：" + LevelId);
                return machine.RequestGameplayExtra(_owner._session, Host.Id, args, _cancellation);
            }

            public bool TryReserve(string id, string path, string guid, out Reservation reservation)
            {
                reservation = null;
                if (!IsCurrent || !_owner._levels[LevelId].Members.Contains(id) ||
                    !_owner._session.Snapshot.TryResolveExtraIdentity(id, EmberExtraUsage.Auxiliary, out var identity) ||
                    !identity.Matches(path, guid) || SceneManager.GetSceneByPath(identity.Path).IsValid()) return false;
                foreach (var held in Pending)
                    if (string.Equals(held.Identity.Guid, identity.Guid, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(held.Identity.Path, identity.Path, StringComparison.OrdinalIgnoreCase)) return false;
                reservation = new Reservation(this, identity);
                Pending.Add(reservation);
                return true;
            }

            public void Dispose()
            {
                if (_owner._active == this) _owner._active = null;
            }
        }

        /// <summary>仅传入本次加载返回的实例。取消或过期也须等加载结束，按实例卸载后再释放预留。</summary>
        public sealed class Reservation
        {
            private readonly Entry _entry;
            private Scene _scene;
            public EmberExtraIdentity Identity { get; }
            public bool IsCurrent => Pending.Contains(this) && _entry.IsCurrent;

            internal Reservation(Entry entry, EmberExtraIdentity identity)
            {
                _entry = entry;
                Identity = identity;
            }

            public bool TryAccept(Scene scene)
            {
                if (!IsCurrent || _scene.IsValid() || !scene.IsValid() || !scene.isLoaded || scene.path != Identity.Path)
                    return false;
                _scene = scene;
                return true;
            }

            public bool ReleaseAfterCleanup()
            {
                if (_scene.IsValid() || SceneManager.GetSceneByPath(Identity.Path).IsValid()) return false;
                return Pending.Remove(this);
            }
        }
        #endregion
    }
}
