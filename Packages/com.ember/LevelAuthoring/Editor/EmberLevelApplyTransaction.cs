using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
#endif
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Ember.LevelAuthoring.Tests")]

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>发生中断时由原提供者重新确认可恢复路径并恢复内存。缺少证明则保持冻结。</summary>
    public interface IEmberLevelRecovery
    {
        bool Owns(RoomKey key, string path);
        void Reconcile(RoomKey key, bool committed);
    }

    internal static class ApplyTransaction
    {
        #region 内部参数
        private const string ACTIVE = Codec.Root + "/pending.json";
        private const string LOCK = Codec.Root + "/write.lock";

        [Serializable]
        internal sealed class Item
        {
            public RoomKey key;
            public string path, before, after, backup;
            public string candidateId;
            public bool draft;
            [NonSerialized] internal byte[] bytes;
        }

        [Serializable]
        private sealed class Journal
        {
            public string id, slot;
            public RoomKey key;
            public bool committed;
            public int completed;
            public Item[] items;
        }

        // 仅测试程序集可设置，用于模拟磁盘边界的异常及进程退出。
        internal static Action<int> AfterReplace;
        internal static bool SimulateMissingIdentity;
        internal static Action BeforeProgress;
        internal static Action AfterCommit;
        internal static Action<string,string,int> OnConflict;
        internal sealed class Interrupted : Exception { }
#if UNITY_EDITOR_WIN
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern uint GetFileAttributesW(string path);

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME creation, access, write;
            public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
#endif
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static FileStream Lock()
        {
            CheckPath(LOCK);
            Directory.CreateDirectory(Codec.Root);
            return File.Open(LOCK, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private static string Identity(FileStream file)
        {
#if UNITY_EDITOR_WIN
            if (!SimulateMissingIdentity && GetFileInformationByHandle(file.SafeFileHandle,out var info) &&
                (info.indexHigh != 0 || info.indexLow != 0))
                return $"{info.volume}:{info.indexHigh}:{info.indexLow}";
#endif
            return null;
        }

        // 用同一个读句柄核验文件身份与摘要。缺少文件标识时只允许首次操作。
        private static string Inspect(string path,string hash)
        {
            CheckPath(path);
            if (hash=="absent")
            {
                if (File.Exists(path) || Directory.Exists(path)) throw new IOException("目标已存在 "+path);
                return "absent";
            }
            using var stream=File.OpenRead(path);
            // 常规草稿使用 Codec 的平台摘要，保持同一读句柄核验物理身份。
            if (stream.Length<=Codec.LIMIT)
            {
                string digest=Codec.HashBytes(Codec.ReadExchange(stream));
                if (digest!=hash) throw new IOException($"文件变化 {path} 预期 {hash} 实际 {digest}");
                return Identity(stream);
            }
            using var sha=System.Security.Cryptography.SHA256.Create();
            string actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
            if (actual!=hash) throw new IOException($"文件变化 {path} 预期 {hash} 实际 {actual}");
            return Identity(stream);
        }

        private static void RequireIdentity(string path,string expected,string id)
        {
            if (string.IsNullOrEmpty(id) || Inspect(path,expected)!=id)
                throw new IOException($"无法确认本次文件身份 {path}，预期标识 {id}，保留原件与清单");
        }

        private static bool Contended(IOException error)
        {
            int code=error.HResult & 0xffff;
            // ERROR_SHARING_VIOLATION、ERROR_LOCK_VIOLATION、ERROR_UNABLE_TO_REMOVE_REPLACED
            return code==32 || code==33 || code==1175;
        }

        private static string Put(string path, byte[] bytes, string expected,
            Action<string> register=null,string requiredId=null)
        {
            using var timing=EmberWorkspaceTiming.Measure(path==ACTIVE?"Transaction.Journal":"Transaction.Put");
            CheckPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = TemporaryPath(path);
            string hash=Codec.HashBytes(bytes);
            string owned=null;
            try
            {
                using (var stream = File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    owned=Identity(stream);
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                register?.Invoke(owned);
                if (Inspect(temp,hash)!=owned) throw new IOException("暂存文件已变化 "+temp);
                string original=Inspect(path,expected);
                if (!string.IsNullOrEmpty(requiredId) && original!=requiredId) throw new IOException("回滚时目标已被替换 "+path);
                for (int attempt=0;;attempt++)
                {
                    try
                    {
                        if (expected=="absent") File.Move(temp,path);
                        else File.Replace(temp,path,null);
                        return hash;
                    }
                    catch (IOException failure) when (attempt<3 && Contended(failure) && owned!=null && original!=null)
                    {
                        // 不以异常推断未写入。失败时与退避后都要确认原件及本次临时件未变。
                        RequireIdentity(temp,hash,owned);
                        RequireIdentity(path,expected,original);
                        OnConflict?.Invoke(path,temp,failure.HResult);
                        System.Threading.Thread.Sleep(4 << attempt);
                        RequireIdentity(temp,hash,owned);
                        RequireIdentity(path,expected,original);
                    }
                }
            }
            catch (Exception failure)
            {
                string detail=$"写入失败 {path} 前像 {expected} 候选 {hash} ({failure.HResult:X8}) {failure.Message}";
                try
                {
                    RequireIdentity(temp,hash,owned);
                    File.Delete(temp);
                }
                catch (Exception cleanup)
                {
                    throw new IOException($"{detail}。请核对原件与暂存路径 {temp}，未确认清理。{cleanup.Message}",failure);
                }
                throw new IOException(detail,failure);
            }
        }

        // 大稿的 Base64 前像可能单独超过交换上限。只压缩本地草稿，保留旧清单读取。
        private static string Backup(byte[] bytes,bool draft)
        {
            using var timing=EmberWorkspaceTiming.Measure("Transaction.Backup");
            if (bytes==null) return "";
            if (draft && bytes.Length>=256*1024) return "z:" + EmberDraftBlock.Encode(bytes);
            return Convert.ToBase64String(bytes);
        }

        private static void RequireJournal(string expected)
        {
            if (Stamp(ACTIVE)!=expected) throw new IOException("未决清单变化，请人工核对 "+ACTIVE+" 预期 "+expected);
        }

        private static void Verify(Journal journal, bool committed)
        {
            foreach (var item in journal.items)
                if (committed && !string.IsNullOrEmpty(item.candidateId))
                    RequireIdentity(item.path,item.after,item.candidateId);
                else if (Stamp(item.path) != (committed ? item.after : item.before))
                    throw new IOException("目标摘要变化，保留事务 " + item.path);
        }

        private static void Restore(Journal journal)
        {
            if (journal.completed<0 || journal.completed>journal.items.Length)
                throw new IOException("清单进度无效，保留现场 "+journal.id);
            for (int index=journal.items.Length-1;index>=0;index--)
            {
                var item=journal.items[index];
                string actual = Stamp(item.path);
                if (actual == item.before) continue;
                if (actual != item.after) throw new IOException("回滚遇到第三方内容 " + item.path);
                // 有物理标识时始终核对，不因进度已登记而放宽。无标识时只恢复已明确完成且摘要一致的项。
                if (!string.IsNullOrEmpty(item.candidateId)) RequireIdentity(item.path,item.after,item.candidateId);
                else if (index>=journal.completed)
                    throw new IOException("未确认本次落位，保留原件和清单，请人工核对 "+item.path);
                if (item.before == "absent") File.Delete(item.path);
                else
                {
                    var bytes = item.draft && item.backup.StartsWith("z:",StringComparison.Ordinal)
                        ? EmberDraftBlock.Decode(item.backup.Substring(2)) : Convert.FromBase64String(item.backup);
                    if (Codec.HashBytes(bytes) != item.before) throw new IOException("备份损坏 " + item.path);
                    Put(item.path,bytes,actual,requiredId:item.candidateId);
                }
            }
            Verify(journal,false);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 同目录保证原子落位。临时名与目标名无关，避免叠加弃稿备份的长文件名。
        internal static string TemporaryPath(string path) =>
            Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N") + ".tmp");

        private static FileAttributes Attributes(string path)
        {
#if UNITY_EDITOR_WIN
            // 仅普通盘符路径。失败时保留托管异常和缺失路径的处理。
            if (path.Length<260 && path.Length>2 && path[1]==':' && path.IndexOf('\0')<0)
            {
                uint value=GetFileAttributesW(path);
                if (value!=uint.MaxValue) return (FileAttributes)value;
            }
#endif
            return File.GetAttributes(path);
        }

        internal static void CheckPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)) throw new IOException("路径非法 " + path);
            var segments=path.Replace('\\','/').Split('/');
            string current = ".";
#if UNITY_EDITOR_WIN
            current=Path.GetFullPath(current);
#endif
            foreach (var segment in segments)
            {
                if (segment=="" || segment=="." || segment==".." || segment.Contains(':') ||
                    segment.EndsWith(" ",StringComparison.Ordinal) || segment.EndsWith(".",StringComparison.Ordinal))
                    throw new IOException("路径非法 " + path);
                current = Path.Combine(current,segment);
                // 每次重新查询整个路径。一次属性查询同时覆盖目录、文件与链接。
                FileAttributes attributes;
                try { attributes=Attributes(current); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("链接路径 " + path);
            }
        }

        internal static byte[] Read(string path)
        {
            using (EmberWorkspaceTiming.Measure("File.Path",detail:path))
            {
                CheckPath(path);
                if (!File.Exists(path)) return null;
            }
            using var timing=EmberWorkspaceTiming.Measure("File.Read",detail:path);
            if (Path.GetFileName(path)=="draft.json" && path.StartsWith(Codec.Root,StringComparison.Ordinal))
                return Codec.ReadExchange(path);
            return File.ReadAllBytes(path);
        }

        internal static string Stamp(string path)
        {
            using var timing=EmberWorkspaceTiming.Measure("File.Stamp",detail:path);
            var bytes=Read(path);
            using var hashing=EmberWorkspaceTiming.Measure("File.Hash",detail:path);
            return Codec.HashBytes(bytes);
        }
        internal static void Ready()
        {
            if (Read(ACTIVE) != null) throw new IOException("存在未决关卡事务，请先恢复");
            var pending=MakingMarkers().FirstOrDefault();
            if (pending!=null) throw new IOException("存在未恢复的制作稿，请退出试玩并按房间恢复 "+pending);
        }

        private static IEnumerable<string> MakingMarkers()
        {
            CheckPath(Codec.Root);
            return Directory.Exists(Codec.Root)
                ? Directory.EnumerateFiles(Codec.Root,"making-*-pending.json")
                : Array.Empty<string>();
        }

        internal static Item Stage(RoomKey key, string path, string expected, byte[] bytes, bool draft = false)
        {
            using var timing=EmberWorkspaceTiming.Measure("Transaction.Stage");
            if (!draft && Path.GetFullPath(path).StartsWith(Path.GetFullPath(Codec.Root),StringComparison.OrdinalIgnoreCase))
                throw new IOException("来源不能指向草稿目录");
            byte[] before = Read(path);
            if (Codec.HashBytes(before) != expected) throw new IOException("原文变化 " + path);
            return new Item {key=key,path=path,before=expected,after=Codec.HashBytes(bytes),draft=draft,
                backup=Backup(before,draft),bytes=bytes ?? throw new IOException("缺少暂存")};
        }

        internal static void Write(RoomKey key, string slot, List<Item> items, Action verify, Action restore)
        {
            using var timing=EmberWorkspaceTiming.Measure("Transaction.Write");
            using var handle = Lock();
            Ready();
            if (items.Select(i => Path.GetFullPath(i.path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
                throw new IOException("重复目标");
            var journal = new Journal {id=Guid.NewGuid().ToString("N"),key=key,slot=slot,items=items.ToArray()};
            foreach (var item in items) item.candidateId=null;
            Verify(journal,false);
            string marker=Put(ACTIVE,Codec.Pack(journal),"absent");
            try
            {
                foreach (var item in items)
                {
                    Put(item.path,item.bytes,item.before,id =>
                    {
                        // 在原子操作之前持久化本次临时件的物理身份。后续未尝试项没有标识。
                        item.candidateId=id;
                        if (id!=null) marker=Put(ACTIVE,Codec.Pack(journal),marker);
                    });
                    int index=journal.completed++;
                    if (item.candidateId==null)
                    {
                        // 无文件标识的平台仅在 Move/Replace 返回成功后登记。未登记即中断时保留双方，不重放。
                        BeforeProgress?.Invoke();
                        marker=Put(ACTIVE,Codec.Pack(journal),marker);
                    }
                    AfterReplace?.Invoke(index);
                }
                verify?.Invoke();
                Verify(journal,true);
                journal.committed = true;
                marker=Put(ACTIVE,Codec.Pack(journal),marker);
            }
            catch (Exception error) when (!(error is Interrupted))
            {
                try
                {
                    RequireJournal(marker);
                    Restore(journal);
                    restore?.Invoke();
                    Verify(journal,false);
                    RequireJournal(marker);
                    File.Delete(ACTIVE);
                }
                catch (Exception rollback) { throw new AggregateException("未完全恢复，保留清单",error,rollback); }
                throw;
            }
            // 清单清理失败不能逆转已经确认的结果。下次打开先核后像。
            try { AfterCommit?.Invoke(); RequireJournal(marker); File.Delete(ACTIVE); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // 仅恢复尚未通过下一帧验证的单槽提交。外部变化时保留双方，不覆盖第三方原文。
        internal static void RestoreMaking(RoomKey key,string slot,string path,string expected,byte[] before,byte[] candidate,string candidateId)
        {
            if (path!=EmberLevelDraftStore.DraftPath(key,slot) || Codec.HashBytes(candidate)!=expected)
                throw new IOException("制作稿身份或已发布摘要不匹配");
            var item=new Item {key=key,path=path,before=Codec.HashBytes(before),after=expected,draft=true,
                candidateId=candidateId,backup=Backup(before,true)};
            // 该入口只接收已提交、尚未通过下一帧验证的单槽候选。
            var late=new Journal {id=Guid.NewGuid().ToString("N"),key=key,slot=slot,completed=1,items=new[]{item}};
            try
            {
                using var handle=Lock();
                Ready();
                if (Stamp(path)!=expected) throw new IOException("检测到外部修改");
                Restore(late);
            }
            catch (Exception error)
            {
                // 槽目录包含两段长摘要，冲突副本放在根目录，保证临时文件名不超出 Windows 限制。
                string prefix=Path.Combine(Codec.Root,"making-"+late.id);
                string detail=$"制作稿恢复失败 {key.roomId}/{slot} {path}。请退出试玩并解除占用，核对 {prefix}-*，使用 Recover 恢复原房间后再重开。";
                try
                {
                    // 独立名称仅允许新建。即使原事务仍持锁或尚未清理也不能覆盖它的清单。
                    Put(prefix+"-pending.json",Codec.Pack(late),"absent");
                    if (before!=null) Put(prefix+"-before.json",before,"absent");
                    Put(prefix+"-candidate.json",candidate,"absent");
                }
                catch (Exception save)
                {
                    error=new AggregateException("未能完整保存恢复材料，请人工核对",error,save);
                }
                var failure=new IOException(detail+error.Message,error);
                failure.Data["makingPrefix"]=prefix;
                throw failure;
            }
        }

        internal static void Recover(RoomKey key, IEmberLevelEditProvider provider)
        {
            using var handle = Lock();
            RecoverActive(key,provider);
            // 原提交清单可先核验候选并清除。晚到失败清单仍阻止重新打开，直到原始字节恢复。
            foreach (var path in MakingMarkers().ToArray())
            {
                var data=Read(path);
                var late=Codec.Unpack<Journal>(data);
                if (!Codec.Equal(key,late.key)) throw new IOException("请按原制作房间恢复 "+path);
                if (late.committed || late.items?.Length!=1 || !late.items[0].draft ||
                    !Codec.Equal(key,late.items[0].key) || late.items[0].path!=EmberLevelDraftStore.DraftPath(key,late.slot) ||
                    Path.GetFileName(path)!="making-"+late.id+"-pending.json")
                    throw new IOException("制作稿恢复清单身份不符 "+path);
                string marker=Codec.HashBytes(data);
                string markerId=Inspect(path,marker);
                Restore(late);
                if (markerId!=null) RequireIdentity(path,marker,markerId);
                else if (Stamp(path)!=marker) throw new IOException("制作稿恢复清单变化 "+path);
                File.Delete(path);
            }
        }

        private static void RecoverActive(RoomKey key, IEmberLevelEditProvider provider)
        {
            byte[] data = Read(ACTIVE);
            if (data == null) return;
            var journal = Codec.Unpack<Journal>(data);
            string marker=Codec.HashBytes(data);
            if (!Codec.Equal(key,journal.key)) throw new IOException("恢复身份不同 " + journal.key.roomId);
            var recovery = provider as IEmberLevelRecovery;
            foreach (var item in journal.items)
            {
                CheckPath(item.path);
                string draft = EmberLevelDraftStore.DraftPath(key,journal.slot);
                bool discardBackup = Path.GetDirectoryName(item.path) == Path.GetDirectoryName(draft)
                    && item.before == "absent" && System.Text.RegularExpressions.Regex.IsMatch(
                        Path.GetFileName(item.path),"^discard-[a-f0-9]{32}[.]json$");
                bool migrationBackup = item.before=="absent" && item.path==Codec.LegacyBackup(item.after)
                    && System.Text.RegularExpressions.Regex.IsMatch(item.after,"^[0-9A-F]{64}$")
                    && journal.items.Any(i=>i.draft && i.path==draft && i.before==item.after);
                if (item.draft ? item.path != draft && !discardBackup && !migrationBackup
                    : recovery == null || !recovery.Owns(Codec.Copy(item.key),item.path))
                    throw new IOException("未登记恢复路径 " + item.path);
            }
            RequireJournal(marker);
            if (!journal.committed) Restore(journal);
            Verify(journal,journal.committed);
            foreach (var target in journal.items.Where(i => !i.draft).GroupBy(i => Codec.Hash(i.key)))
                recovery.Reconcile(Codec.Copy(target.First().key),journal.committed);
            Verify(journal,journal.committed);
            RequireJournal(marker);
            File.Delete(ACTIVE);
        }
        #endregion
    }
}
