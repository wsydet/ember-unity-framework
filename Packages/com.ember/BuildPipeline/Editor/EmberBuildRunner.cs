using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    internal interface IEmberPlayerExecutor
    {
        void Validate(EmberBuildRequest request);
        EmberPlayerOutcome Execute(EmberBuildRequest request);
    }
    internal sealed class EmberPlayerOutcome
    {
        internal BuildResult result;
        internal BuildOptions options;
        internal double seconds;
        internal ulong size;
        internal string error;
        internal EmberBuildPlayerStep[] steps;
    }

    internal sealed class EmberUnityPlayerExecutor : IEmberPlayerExecutor
    {
        public void Validate(EmberBuildRequest request) => EmberBuildPreflight.Validate(request);
        public EmberPlayerOutcome Execute(EmberBuildRequest request)
        {
            request.CheckBootstrap();
            var profile = BuildProfile.GetActiveBuildProfile();
            BuildReport report = profile
                ? UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions { buildProfile = profile, locationPathName = request.playerPath, options = request.options })
                : UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = request.scenes, target = request.target, subtarget = request.subtarget, locationPathName = request.playerPath, options = request.options });
            if (report == null) throw new InvalidOperationException("Unity 未返回 BuildReport。");
            var steps = report.steps.Select(step => new EmberBuildPlayerStep { name = step.name, seconds = step.duration.TotalSeconds,
                errors = step.messages.Where(message => message.type == LogType.Error || message.type == LogType.Exception || message.type == LogType.Assert)
                    .Select(message => message.content).ToArray() }).ToArray();
            return new EmberPlayerOutcome { result = report.summary.result, options = report.summary.options,
                seconds = report.summary.totalTime.TotalSeconds, size = report.summary.totalSize,
                steps = steps, error = "BuildReport errors=" + report.summary.totalErrors + ", warnings=" + report.summary.totalWarnings + "\n" +
                    string.Join("\n", steps.SelectMany(step => step.errors)) };
        }
    }

    internal static class EmberBuildRunner
    {
        #region 内部参数
        internal static bool IsRunning { get; private set; }
        internal static EmberBuildRequest ActiveRequest { get; private set; }
        internal static EmberBuildResult ActiveResult { get; private set; }
        #endregion

        #region 外部方法
        internal static EmberBuildResult Run(EmberBuildSettings settings, EmberBuildSelection selection, CancellationToken cancellation = default)
            => RunWithExecutor(settings, selection, new EmberUnityPlayerExecutor(), cancellation);

        internal static EmberBuildResult RunWithExecutor(EmberBuildSettings settings, EmberBuildSelection selection, IEmberPlayerExecutor executor, CancellationToken cancellation = default, string statePath = null, string workRoot = null)
        {
            statePath ??= EmberBuildStateStore.StatePath;
            workRoot ??= EmberBuildStateStore.WorkRoot;
            string attempt = Guid.NewGuid().ToString("N");
            string work = Path.Combine(workRoot, "attempts", attempt);
            var result = new EmberBuildResult { startedUtc = DateTime.UtcNow.ToString("O"), resultPath = Path.Combine(work, "result.json"),
                rawInput = JsonUtility.ToJson(settings) + "\n" + JsonUtility.ToJson(selection) };
            var stages = new List<string>();
            FileStream projectLock = null;
            EmberBuildTransaction transaction = null;
            bool ownsRun = false, committed = false;
            try
            {
                Directory.CreateDirectory(work);
                Mirror(result); // record failure even before config validation
                if (IsRunning) throw new InvalidOperationException("构建重入已拒绝。");
                projectLock = EmberBuildStateStore.AcquireLock(); IsRunning = true; ownsRun = true;
                if (EmberBuildTransaction.PendingPaths().Length != 0) throw new InvalidOperationException("存在未恢复日志，请先执行具名恢复。");
                string stateFingerprint = EmberBuildStateStore.Fingerprint(statePath);
                var state = EmberBuildStateStore.LoadState(statePath);
                result.previousBuildNo = state.lastSuccessfulBuildNo; result.committedBuildNo = state.lastSuccessfulBuildNo;
                stages.Add("Freeze " + DateTime.UtcNow.ToString("O"));
                result.request = EmberBuildRequest.Freeze(settings, selection, EmberBuildStateStore.Next(state), attempt, work);
                executor.Validate(result.request);
                WriteNew(Path.Combine(work, "request.json"), result.request);
                WriteNew(Path.Combine(result.request.outputDirectory, "request.json"), result.request);
                WriteNew(Path.Combine(work, "build-info.json"), result.request.info);
                cancellation.ThrowIfCancellationRequested();
                transaction = EmberBuildTransaction.Snapshot(result.request, result);
                stages.Add("Apply " + DateTime.UtcNow.ToString("O"));
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    transaction.Apply();
                    EmberBuildPreflight.Recheck(result.request, false);
                    cancellation.ThrowIfCancellationRequested();
                    transaction.Journal.phase = "BuildStarted"; transaction.Save();
                    ActiveRequest = result.request; ActiveResult = result;
                    stages.Add("Execute " + DateTime.UtcNow.ToString("O"));
                    result.request.CheckBootstrap();
                    result.request.proof = Ember.Core.Editor.EmberBuildSceneRegistry.PrepareBuild(result.request.scenes);
                    var outcome = executor.Execute(result.request);
                    result.playerResult = outcome.result.ToString(); result.actualOptions = outcome.options;
                    result.playerSeconds = outcome.seconds; result.totalSize = outcome.size;
                    result.playerSteps = outcome.steps;
                    if (outcome.result == BuildResult.Cancelled) throw new OperationCanceledException("Unity BuildReport.Cancelled");
                    if (outcome.result != BuildResult.Succeeded) throw new InvalidOperationException("Unity Player 构建失败：" + outcome.error);
                    if (!result.prepared) throw new InvalidOperationException("PrepareForBuild 防线未执行。");
                    EmberBuildPlatform.ValidateActual(result.request, new BuildPlayerOptions { target = result.request.target, subtarget = result.request.subtarget, scenes = result.request.scenes, locationPathName = result.request.playerPath, options = outcome.options });
                    if (!File.Exists(result.request.playerPath) || new FileInfo(result.request.playerPath).Length == 0) throw new IOException("Player 产物不存在/为空。");
                    result.artifactVerified = true;
                }
                finally
                {
                    EmberSceneBuildProcessor.Clear();
                    result.request.proof = null;
                    ActiveRequest = null; ActiveResult = null;
                    stages.Add("Restore " + DateTime.UtcNow.ToString("O"));
                    result.restorationErrors = transaction.Restore();
                    result.recoveryRequired = result.restorationErrors.Length != 0;
                }
                if (result.recoveryRequired) throw new InvalidOperationException("临时字段恢复失败，不提交编号。");
                EmberBuildPreflight.Recheck(result.request, false);
                if (EmberBuildStateStore.Fingerprint(statePath) != stateFingerprint) throw new IOException("编号状态在执行期间被外部修改。");
                result.status = "Succeeded"; result.committedBuildNo = result.request.info.buildNo;
                result.endedUtc = DateTime.UtcNow.ToString("O"); result.stages = stages.ToArray();
                transaction.Journal.phase = "PreparedSuccess"; transaction.Save();
                state.lastSuccessfulBuildNo = result.committedBuildNo; state.lastSuccessfulAttemptId = attempt; state.lastSuccessfulResult = result;
                EmberBuildStateStore.Write(statePath, state, stateFingerprint);
                committed = true; // sole authority; never roll back a committed number
            }
            catch (OperationCanceledException error) { result.status = result.recoveryRequired ? "Failed" : "Cancelled"; result.errors = new[] { error.ToString() }; }
            catch (Exception error)
            {
                // A read-back failure after replacement may still have committed. Reconcile before declaring failure.
                try
                {
                    var state = EmberBuildStateStore.LoadState(statePath);
                    if (state.lastSuccessfulAttemptId == attempt) { result = state.lastSuccessfulResult; committed = true; }
                }
                catch { /* preserve original failure and journal */ }
                if (!committed) { result.status = "Failed"; result.committedBuildNo = result.previousBuildNo; result.errors = new[] { error.ToString() }; }
                else result.recordingWarning = error.ToString();
            }
            finally
            {
                result.endedUtc ??= DateTime.UtcNow.ToString("O"); result.stages = stages.ToArray();
                try
                {
                    Mirror(result);
                    if (transaction != null && !result.recoveryRequired) transaction.Complete();
                }
                catch (Exception error) { result.recordingWarning = error.ToString(); }
                if (ownsRun) { IsRunning = false; ActiveRequest = null; ActiveResult = null; EditorUtility.ClearProgressBar(); }
                projectLock?.Dispose();
            }
            return result;
        }

        internal static void Mirror(EmberBuildResult result)
        {
            EmberBuildStateStore.Write(result.resultPath, result, EmberBuildStateStore.Fingerprint(result.resultPath));
            if (result.request != null && Directory.Exists(result.request.outputDirectory))
            { string path = Path.Combine(result.request.outputDirectory, "result.json"); EmberBuildStateStore.Write(path, result, EmberBuildStateStore.Fingerprint(path)); }
        }

        internal static void WriteNew(string path, object data) => EmberBuildStateStore.Write(path, data, "missing");
        #endregion
    }
}
