// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;

namespace Ember.Core.Editor
{
    [Serializable] internal sealed class EmberOperationRequest
    {
        public int schemaVersion;
        public string action, projectRoot, operationId, previewToken;
        public string[] targetIds;
        public EmberOperationParameters parameters = new EmberOperationParameters();
        public EmberOperationAuthorization authorization;
    }
    [Serializable] internal sealed class EmberOperationParameters
    {
        public string sceneMigrationJson;
        public bool structureMigration;
        public int bumpField = 2;
        public string versionPolicy = "seal_changed";
        public string targetVersion, revision = "main", catalogTicket;
        public string scenePolicy = "restore_existing_paths", parentOperationId;
        public string sceneRestorePolicy = "restore_parked";
        public EmberOperationScene[] sceneSetup;
        public string[] protectedPaths;
        public EmberOperationChoice[] choices;
    }
    [Serializable] internal sealed class EmberOperationAuthorization
    {
        public string source;
        public string[] actions, targetIds, paths, backupSkillIds;
    }
    [Serializable] internal sealed class EmberOperationChoice { public string path, choice; }
    [Serializable] internal sealed class EmberOperationDifference
    {
        public string candidateHash, candidateGuid, oldGuid, incomingGuid, localGuid;
        public string path, kind, oldHash, incomingHash, localHash, choice;
        public bool conflict;
    }
    [Serializable] internal sealed class EmberOperationEvent { public string phase, atUTC; }
    [Serializable] internal sealed class EmberOperationScene
    {
        public string path, handle, raw, meta, guid;
        public bool loaded, active, dirty, valid;
    }
    [Serializable] internal sealed class EmberOperationError
    {
        public string type, message, stack;
        public int hresult;
        public string[] data;
        public int index, parentIndex, referenceIndex;
    }
    [Serializable] internal sealed class EmberOperationResult
    {
        public int schemaVersion = 1;
        public string operationId, action, status, message, projectRoot, packagePath, frameworkVersion;
        public string previewToken, inputFingerprint, requestFingerprint, domainId;
        public EmberTemplateLoadSnapshot progress;
        public string requestJson, importStatus = "not_required", compileStatus = "not_required", cleanupStatus = "not_started";
        public bool filesCommitted, reloadSessionRequired, sourceProject;
        public string[] targetIds, identities, beforeIdentities, dirtyObjects, blockers, backupSkillIds, backupPaths, recoveryPaths;
        public string[] readOnlyDirtyObjects;
        public EmberOperationDifference[] differences;
        public EmberOperationEvent[] events = Array.Empty<EmberOperationEvent>();
        public EmberOperationError error;
        public EmberOperationError[] errors;
        public string detailJson;
        public EmberOperationScene[] scenePlan;
        public string prefabPath, sceneStatus = "not_required", neutralSceneName;
        public int neutralSceneHandle;
        public string sceneSession, parkingHandle, parkedContext, restoreContext, loadedBusinessFingerprint, parentOperationId, sceneRestoreOperationId;
        public int parkedEpoch, sceneEpoch;
        public EmberOperationScene[] targetScenes, actualScenes;
        public string[] closedScenes, dirtyAfterOpen;
    }
}
