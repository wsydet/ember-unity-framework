// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using UnityEditor;

namespace Ember.UPMManager.Editor
{
    /// <summary>项目中心 GUI 与自动化共享门禁；重载后保留占用，查询结果不重放写入。</summary>
    public static class EmberProjectOperationGate
    {
        #region 内部参数
        private const string KEY = "Ember.ProjectOperation.Owner";
        [ThreadStatic] private static string _executing;
        private static Action _writeGuard;
        public static Func<string> PendingOperationResolver { private get; set; }
        public static string Owner => SessionState.GetString(KEY, "");
        #endregion

        #region 外部方法
        public static void Reserve(string id)
        {
            if (!string.IsNullOrEmpty(Owner) && Owner != id)
                throw new InvalidOperationException("项目中心操作占用：" + Owner);
            SessionState.SetString(KEY, id);
        }
        public static void Enter(string id)
        {
            if (Owner != id || _executing != null) throw new InvalidOperationException("操作归属不匹配。");
            _executing = id;
        }
        public static void TransferToSceneRestore(string parentId, string childId)
        {
            if (!string.IsNullOrEmpty(Owner) && Owner != parentId) throw new InvalidOperationException("场景恢复归属不匹配：" + Owner);
            SessionState.SetString(KEY, childId);
        }
        public static void Exit() { _writeGuard = null; _executing = null; }
        public static void Release(string id)
        {
            if (Owner == id) SessionState.EraseString(KEY);
        }
        public static void EnsureAvailable()
        {
            if (string.IsNullOrEmpty(Owner) && _executing == null)
            {
                string pending = PendingOperationResolver?.Invoke();
                if (!string.IsNullOrEmpty(pending)) Reserve(pending);
            }
            if (!string.IsNullOrEmpty(Owner) && Owner != _executing)
                throw new InvalidOperationException("项目中心操作占用：" + Owner);
        }
        public static void ConfigureWriteGuard(Action guard)
        {
            if (string.IsNullOrEmpty(_executing) || _executing != Owner) throw new InvalidOperationException("只有当前执行 owner 可配置写前复核。");
            _writeGuard = guard;
        }
        public static void ValidateWriteInputs()
        {
            EnsureAvailable(); _writeGuard?.Invoke();
        }
        #endregion
    }
}
