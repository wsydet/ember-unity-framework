using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Ticket = Ember.Core.Editor.ModuleAssemblyReview.Ticket;
using Reader = Ember.Core.Editor.ModuleDeclarationReader;

namespace Ember.Core.Editor
{
    /// <summary>凭据只提供核对证据。一次写尝试从记录意图到切换指针之间始终禁止重放。</summary>
    internal sealed class ModuleTicketStore
    {
        private readonly string _root, _project, _key;
        private readonly string _domain;

        internal ModuleTicketStore(string root, string project, string key, string domain)
        {
            _root = root;
            _project = project;
            _key = key;
            _domain = domain;
        }

        private string Get(string field) => SessionState.GetString(_key + field, "");
        private void Set(string field, string value) => SessionState.SetString(_key + field, value);
        internal string Pending => Get("file");
        internal string Status => Get("compile");
        internal string Block => Get("attempt") == "" ? "" :
            "写入结果未知，禁止重放。请人工比较当前源码、原件备份与预写清单，确认恢复后再放弃待办。\n" + Get("attempt");
        internal bool Ready(Ticket ticket) => ModuleAssemblyReview.Reloaded(Status, ticket.domain, Get("start"), _domain);

        internal void Started()
        {
            if (Pending == "") return;
            Set("compile", "编译中");
            Set("start", _domain);
        }

        internal void Failed(string message)
        {
            if (Pending != "") Set("compile", message);
        }

        internal void Finished()
        {
            if (Pending != "" && Status == "编译中") Set("compile", "编译完成");
        }

        internal void Forget()
        {
            foreach (string field in new[] { "file", "seal", "attempt", "compile", "start" })
                SessionState.EraseString(_key + field);
        }

        internal Ticket Load()
        {
            string file = Pending;
            if (file == "" || !file.StartsWith(_root, StringComparison.Ordinal)) throw new IOException("无当前会话凭据。");
            EmberTemplateTransaction.ValidatePathLinks(file);
            byte[] bytes = File.ReadAllBytes(file);
            if (Reader.Hash(bytes) != Get("seal")) throw new IOException("待核凭据已改变，请人工核对 " + file);
            var ticket = JsonUtility.FromJson<Ticket>(Encoding.UTF8.GetString(bytes));
            if (ticket == null || ticket.schema != 2 || ticket.project != _project ||
                string.IsNullOrEmpty(ticket.outside) || PathOf(ticket) != file)
                throw new IOException("凭据版本或项目不匹配，请保留原件并重新预览 " + file);
            return ticket;
        }

        internal void Begin(Ticket ticket)
        {
            if (Pending != "" || Block != "") throw new IOException("已有待办，请先核对。");
            Activate(ticket, Persist(ticket));
        }

        internal void Require(Ticket t, bool commit, bool restore)
        {
            if (Block != "") throw new IOException(Block);
            if (Pending != PathOf(t) || t.project != _project || JsonUtility.ToJson(Load()) != JsonUtility.ToJson(t))
                throw new IOException("指针已变化，禁止重放。");
            if (restore && (!commit || t.state != "已写待核") ||
                commit && !restore && t.state != "本地待核" && t.state != "部署待核")
                throw new IOException("禁止重放。");
            if (!restore && !Ready(t)) throw new IOException("尚无本轮成功编译与域重载证据。" + Status);
        }

        internal void Transition(Ticket current, Ticket next, Action transaction, Action beforeActivation = null)
        {
            Require(current, true, next.state == "还原待核");
            if (next.id != current.id || next.project != current.project || next.input != current.input ||
                next.output != current.output || next.outside != current.outside ||
                next.state != (current.state == "已写待核" ? "还原待核" : "已写待核"))
                throw new IOException("非法凭据转换。");
            next.domain = _domain;
            string seal = Persist(next);
            Set("attempt", Pending + "\n" + PathOf(next));
            try { transaction(); }
            catch (Exception ex)
            {
                if (ex.Data["EmberRollbackCompleted"] is true || ex.Data["ModuleGuardRejected"] is true)
                {
                    Set("attempt", "");
                    Set("compile", "未提交，请放弃待办后重新预览");
                    throw new IOException("未提交或已回滚，请放弃待办并重新预览。" + ex.Message, ex);
                }
                throw new IOException(Block + "\n" + ex.Message + "\n" + ex.Data["EmberRecoveryReceipt"] + " " + ex.Data["EmberRetainStage"], ex);
            }
            beforeActivation?.Invoke();
            Activate(next, seal);
        }

        private string PathOf(Ticket t) => _root + t.id + "-" + t.state + ".json";

        private string Persist(Ticket t)
        {
            string file = PathOf(t);
            EmberTemplateTransaction.ValidatePathLinks(file);
            Directory.CreateDirectory(_root);
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(t, true));
            if (File.Exists(file))
            {
                if (!File.ReadAllBytes(file).SequenceEqual(bytes)) throw new IOException("已有不同的预写文件，请重新预览 " + file);
            }
            else using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write)) stream.Write(bytes, 0, bytes.Length);
            return Reader.Hash(bytes);
        }

        private void Activate(Ticket t, string seal)
        {
            if (Reader.Hash(File.ReadAllBytes(PathOf(t))) != seal) throw new IOException("预写凭据已改变。" + Block);
            Set("seal", seal);
            Set("file", PathOf(t));
            Set("compile", "等待编译");
            Set("start", "");
            Set("attempt", "");
        }
    }
}
