# 包内 EditMode 全量失败清单

作业 `6c6233cfddcc42c495565f376c943bde`：1463 项，1371 通过、91 失败、1 跳过。当前字体相关两个测试类未出现在失败或跳过清单中；另有独立 15/15 通过证据。未取得修改前全量基线，因此不宣称这些失败均为预先存在。

分组：Ember.BuildPipeline.Editor 4；Ember.Core.Fsm 26；Ember.LevelAuthoring.Tests 35；Ember.UI.Tests 26。

| 用例 | 状态 | 首条信息 |
| --- | --- | --- |
| Ember.BuildPipeline.Editor.Tests.EmberBuildConfigurationTests.IncompleteStateCannotSilentlyResetNumber("{}") | Failed:Error | System.IO.DirectoryNotFoundException : Could not find a part of the path 'G:\d.UnityProject\ember-unity-framework\Library\EmberBuildPipeline\test-invalid-42f320ec39604c77a012fdbe11f08ca0.json'. |
| Ember.BuildPipeline.Editor.Tests.EmberBuildConfigurationTests.IncompleteStateCannotSilentlyResetNumber("{\"schemaVersion\":1}") | Failed:Error | System.IO.DirectoryNotFoundException : Could not find a part of the path 'G:\d.UnityProject\ember-unity-framework\Library\EmberBuildPipeline\test-invalid-a2960363471d456bb28970ebd50d1364.json'. |
| Ember.BuildPipeline.Editor.Tests.EmberBuildConfigurationTests.IncompleteStateCannotSilentlyResetNumber("{\"schemaVersion\":2,\"lastSuccessfulBuildNo\":9}") | Failed:Error | System.IO.DirectoryNotFoundException : Could not find a part of the path 'G:\d.UnityProject\ember-unity-framework\Library\EmberBuildPipeline\test-invalid-2a7087835bce4b8682262177d9513b8d.json'. |
| Ember.BuildPipeline.Editor.Tests.EmberBuildConfigurationTests.IncompleteStateCannotSilentlyResetNumber("{\"schemaVersion\":1,\"lastSuccessfulBuildNo\":\"9\"}") | Failed:Error | System.IO.DirectoryNotFoundException : Could not find a part of the path 'G:\d.UnityProject\ember-unity-framework\Library\EmberBuildPipeline\test-invalid-485077e3bc6b49b79c1441d7ccbc3f51.json'. |
| Ember.Core.Fsm.Tests.EmberFsmBlueprintAccessTests.OldWindowRejectsGraphAndLayoutOperationsWithoutLosingGraph | Failed |   Expected: same as < (Ember.Core.Fsm.EmberFsmGraph)> |
| Ember.Core.Fsm.Tests.EmberFsmBlueprintAccessTests.ParameterExtensionsShareModuleAvailability | Failed |   Expected: True |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintCollapseAndRefreshCannotControlRunningMachine | Failed |   Expected: 2 |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintCollapsedProxiesPreserveEveryCrossBoundaryIdentity | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintCompositeBoundsContainChildrenAndEntriesAreNotEdges | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintCyclesMissingParentAndDefaultRemainDiagnosable | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintDragGridSnapKeepsParentAndSelectedDescendantTogether | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintExplicitOverlapRepairIncludesReferencesAndSurvivesCloneRoundTrip | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintFitUsesNewBoundsOnSameFrameNavigationAndMove | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintImmediateRefreshPreservesUnrenderedNodePosition | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintInvalidGraphReportsErrorsWithoutRuntimeCreation | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintLegacyLayoutSurvivesMigrationAndSameFrameSaveReopen | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintLocalReferencesPreserveIdentityAndNavigateWithoutRunning | Failed |   Expected: 48 |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintNavigationPreservesSingleCanvasCoordinates | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintObservationSelectsExactInstanceAndClearsEndedSource | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintParentAndNestedMultiMoveApplyExactlyOnceIncludingHiddenChildren | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.BlueprintRefreshDoesNotConstructOrMutateGraph | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.CapturedOriginMapsSharedSourcePerNodeAndKeepsTwoHostsIndependent | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.Core.Fsm.Tests.EmberFsmTests.ExtensionDisablePreservesLayoutCandidateAndSerializableDraft | Failed:Error | System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutBranchKeepsOutsideAndPinnedCompositeProtectsDescendants | Failed |   Expected: <empty> |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutLongLabelsAndOutOfScopeConflictRemainExplicit | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutPinnedConflictRejectsInsteadOfUnlocking | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutPinPersistenceAndCollapsedDescendantsRoundTrip | Failed |   Expected: True |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutPreviewCancelApplyUndoRedoAndRefresh | Failed:Error | System.InvalidOperationException : Sequence contains no matching element |
| Ember.Core.Fsm.Tests.EmberFsmTests.LayoutRuntimeObservationAndPresetChangesKeepCoordinates | Failed |   Expected: True |
| Ember.Core.Fsm.Tests.EmberFsmTests.ObservationShowsRejectionFaultAndDisabledDiagnosticsWithoutReevaluation | Failed:Error | System.NullReferenceException : Object reference not set to an instance of an object |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.AssetConfigureFailureRollsBackExistingAndNewAssets | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.FractionalScaledStampFailsBeforeMutatingMap | Failed |   Expected: <System.ArgumentException> |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.MoveUpdatesOldAndNewOccupancy | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.PaintEraseAndUndoPreserveOccupancy | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.ScaledGridUsesWorldDimensionsWithoutChangingTransform(2.0f,0.5f,4,8) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.ScaledGridUsesWorldDimensionsWithoutChangingTransform(-2.0f,2.0f,4,2) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.ScaledGridUsesWorldDimensionsWithoutChangingTransform(0.5f,0.5f,16,8) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.SpriteAndCollisionMatchNonSquareGridWithCustomPivot(16.0f,0,False) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.SpriteAndCollisionMatchNonSquareGridWithCustomPivot(64.0f,1,False) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelAuthoringTests.SpriteAndCollisionMatchNonSquareGridWithCustomPivot(32.0f,3,True) | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.GuiButtonCallbackFailuresRollBackAndRenderErrors | Failed |   必须定位到一个实际已绘制的按钮：复制 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.GuiButtonsCopyDeleteUndoRedoMaintainIdentityAndReferences | Failed |   必须定位到一个实际已绘制的按钮：复制 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.GuiSceneRangeRendersComponentUndoRedoAndFailureDiagnostic | Failed |   Scene GUI 缓冲区中应有测试适配器绘制的洋红色范围 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.PlainObjectsRemainEditableWithoutAdapter | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.PrefabFallbackPlacementOverridesDuplicateDeleteAndPriorityRemainValid | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.PublicServiceUsesSameResolverEvenWithExplicitNull | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.RegistrationRejectsDuplicateNamesAndAllowsResolverAgreement | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.ResolverConflictBlocksWorkbenchBeforeMutation | Failed |   Expected: String containing "test.other" |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.StaleResolverAndThrownResolverCannotFallBackToNull | Failed |   Expected: String containing "test.raw" |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.WorkbenchDeleteUndoesObjectAndReferenceTogether | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.WorkbenchDuplicatePreservesSourceAndUndoesIdentityAndReferencesTogether | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberLevelObjectResolutionTests.WorkbenchRangeReadsRealComponentAndReportsCallbackFailure | Failed:Error | System.InvalidOperationException : 扩展未启用或依赖/兼容条件不满足：ember.level.authoring。请检查 Ember 项目中心的扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ArbitraryPortsValidateWithoutTwelveSlotRestriction | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ArrangementPreservesInputGraphAndHandlesCyclesAndDisconnectedRooms | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.CanvasRendersPortsAndMovementKeepsDraftOutOfOriginalAsset | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.DisabledExtensionBlocksPublicApisAndOldWindowPreservesAssetAndDraft | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.DisabledExtensionKeepsOwnedTrialStopAndCleanupAvailable | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ExistingAssetLayoutAndConnectionsUndoWithoutChangingGuidOrWorldOrigins | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ExplicitProjectObservationScopeStillRequiresExtensionAndModule | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.FormalConfigurationActuallyAddsAndRemovesMenusAndGuardsAuthoringApis | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ModuleAndTemplateScopesRejectAccessDespiteGenericExtensionEnabled | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.ProductFailureRollsBackAndExternalChangesRejectStaleDraft | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.RejectsOccupiedWrongDirectionDisabledAndUnalignedWorldPorts | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberRoomGraphTests.UnknownConfigurationFailsClosedAndRetainsOriginalBytes | Failed:Error | SetUp : System.InvalidOperationException : 请在空闲编辑状态保存扩展组合。 |
| Ember.LevelAuthoring.Tests.EmberTerrainCacheLifecycleTests.TwoCacheInvalidationsRestoreReferencesWithoutChangingTileState | Failed |   规则格应自动恢复 |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS01_PreviewCapturesOrderedLoadedAndUnloadedScenesWithoutMutation | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS02_SamePathChangedGuidAndBytes_ParksThenOpensNewMarker | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS03_MissingActivePathRequiresExplicitTargetBeforeParking | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS04_ProtectsDirtyUntitledAndEveryPrefabStage("dirty") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS04_ProtectsDirtyUntitledAndEveryPrefabStage("untitled") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS04_ProtectsDirtyUntitledAndEveryPrefabStage("prefab") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS04_ProtectsDirtyUntitledAndEveryPrefabStage("dirtyPrefab") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS05_OnlySceneContextChangesInvalidateIntent("active") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS05_OnlySceneContextChangesInvalidateIntent("meta") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS05_OnlySceneContextChangesInvalidateIntent("loaded") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS06_CloseFaultNeverStartsFileLoad(0) | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS06_CloseFaultNeverStartsFileLoad(1) | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS07_RollbackCanRestoreButRecoveryCannot(False) | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS07_RollbackCanRestoreButRecoveryCannot(True) | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS08_OpenFailureRetriesOnlySceneStep | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS09_UnknownParkingOwnerRejectsWithoutClaimingUntitled | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS10_UserNewSceneBlocksRestoreWithoutClosingIt | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS11_OpenCallbackDirtyIsReportedAndNeverSaved | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS12_ExplicitExistingTargetsConfirmationDoesNotWriteScenes | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS13_ExistingTargetsConfirmationRejectsChangedContext("extra") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS13_ExistingTargetsConfirmationRejectsChangedContext("dirty") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS13_ExistingTargetsConfirmationRejectsChangedContext("session") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS13_ExistingTargetsConfirmationRejectsChangedContext("guid") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberProjectLoadSceneEditTests.LS13_ExistingTargetsConfirmationRejectsChangedContext("business") | Failed(Parent) | OneTimeSetUp:   Expected: True |
| Ember.UI.Tests.EmberTemplateDirectoryCommitEditTests.UnknownBackupOverlapStaleAndNested_AreRejected("nested") | Failed |   Expected: instance of <System.InvalidOperationException> |
| Ember.UI.Tests.EmberTemplateSkillsEditTests.IndependentUpdate_FailureRollsBackEveryTarget(0) | Failed |   Expected string length 7291 but was 7361. Strings differ at index 4175. |

跳过项：Ember.UI.Tests.EmberTemplateFileSystemEditTests.Owned_LinksAreRejectedWithoutFollowingTargets("file")：文件 symlink 未测；创建权限不可用，Win32=1314。

完整堆栈保存于证据归档的 `full-editmode-result.json`。本清单为当前对话自检，不是消费端验收。
