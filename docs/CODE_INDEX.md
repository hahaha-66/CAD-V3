# 代码符号地图（CODE_INDEX）

> 重新生成：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gen_code_index.ps1`

## 1. 层级统计

| 层级 | 文件数 | 总行数 |
| --- | ---: | ---: |
| Contracts | 6 | 2483 |
| Infra | 10 | 3754 |
| Core | 72 | 52912 |
| Tasks | 40 | 28759 |
| App | 11 | 7771 |
| Ui | 36 | 24859 |
| Jdpaint | 27 | 20487 |
| **合计** | **202** | **141025** |

## 2. 高危大文件（≥ 1,100 行，上限 1,200 行）

| 文件 | 行数 | 余量 | 主要类型 |
| --- | ---: | ---: | --- |
| `src/App/Host/AcadComLauncher.cs` | 1195 [HIGH] | 5 | AcadComLauncher, ComWorkItem, RECT |
| `src/Core/Align/AlignPlanRunner.cs` | 1193 [HIGH] | 7 | AlignPlanRunner |
| `src/Ui/Jdpaint/JdpaintWorkspaceController.cs` | 1187 [HIGH] | 13 | JdpaintTemplatePreviewSnapshot, JdpaintRunStatusEventArgs, JdpaintConnectionEventArgs, JdpaintLogEventArgs, JdpaintBusyEventArgs ... (+2) |
| `src/Tasks/Task05Layout.Verify.cs` | 1186 [HIGH] | 14 | Task05Layout (partial), PbOutlineEntry, PbLabelBoxEntry, PbProblemDiag |
| `src/Ui/MainForm.cs` | 1184 [HIGH] | 16 | MainForm (partial) |
| `src/Jdpaint/StartpointClick.Part2.cs` | 1183 [HIGH] | 17 | StartpointClick (partial), StartPointClickMonitor, HookStartState |
| `src/Core/Cut/FacesAndPlanning.Part2.cs` | 1182 [HIGH] | 18 | FacesAndPlanning (partial), SegCacheEntry, IndexedDouble, ChainNode, IndexedChainNode ... (+2) |
| `src/Ui/LogViewerForm.cs` | 1179 [HIGH] | 21 | LogViewerForm |
| `src/Core/Cut/FacesAndPlanning.cs` | 1177 [HIGH] | 23 | CutPlanConfig, CutEntity, CutLoop, CutLoopNearest, CutLoopOfResult ... (+11) |
| `src/Core/Dimension/DimensionCore.cs` | 1161 [HIGH] | 39 | DimensionPoint, DimensionBBox, DimensionContour, DimensionCutLine, DimensionReference ... (+11) |
| `src/Core/Layout/GapBandsAndVerify.Part2.cs` | 1160 [HIGH] | 40 | GapBandsAndVerify (partial), PreverifyEntry |
| `src/App/Host/HostCoordinator.cs` | 1157 [HIGH] | 43 | HostCoordinator |
| `src/Jdpaint/MethodLibrary.cs` | 1154 [HIGH] | 46 | MthMethodRecord, MthTemplateChoice, TemplateDetailGroup, MthChoicesResult, CalibratedDetailsResult ... (+7) |
| `src/Ui/Jdpaint/JdpaintWorkspaceController.Execution.cs` | 1151 [HIGH] | 49 | JdpaintWorkspaceController (partial) |
| `src/Ui/SettingsForm.cs` | 1151 [HIGH] | 49 | SettingsSavedEventArgs, SettingsForm (partial), NavRowPanel, SearchClearButton, NavEntry ... (+1) |
| `src/Jdpaint/Win32Input.Part2.cs` | 1150 [HIGH] | 50 | Win32Input (partial) |
| `src/Jdpaint/PathTemplate.cs` | 1149 [HIGH] | 51 | TemplateChoice, PathTemplate (partial) |
| `src/Jdpaint/Accessibility.cs` | 1144 [HIGH] | 56 | WIN32_GUID, VariantRecord, VARIANT, AccessibilityError, ComInitialization ... (+7) |
| `src/Ui/Jdpaint/JdpaintFloatingBarForm.cs` | 1144 [HIGH] | 56 | JdpaintTemplateSelectedEventArgs, JdpaintPositionEventArgs, JdpaintFloatingBarForm, BarVisualState |
| `src/Core/Align/LabelsAndProbe.cs` | 1141 [HIGH] | 59 | LabelsAndProbe (partial), CopyFeaturePattern, CopyFeatureSuffix |
| `src/Core/Inset/InsetPlanner.cs` | 1140 [HIGH] | 60 | InsetPlanner |
| `src/Core/Layout/Labels.cs` | 1130 [HIGH] | 70 | BoardFooterLine, Labels (partial), ReferenceIdentityComparer, BandMap, FullWindowCacheKey ... (+5) |
| `src/Tasks/Task04Align.Part3.cs` | 1129 [HIGH] | 71 | Task04Align (partial), DqInteractivePick |
| `src/Ui/SettingsForm.Helpers.cs` | 1126 [HIGH] | 74 | SettingsForm (partial) |
| `src/Core/Layout/ProfileAndFrontier.Part2.cs` | 1120 [HIGH] | 80 | ProfileAndFrontier (partial), KernelCacheKey, BaseCandidateKey, ProfileCacheKey, PointSetIdentity ... (+4) |
| `src/Jdpaint/PathTemplate.Part2.cs` | 1112 [HIGH] | 88 | RemoteMemory, TemplateApplyResult, TemplateConfig, PathTemplate (partial) |

## 3. 全量文件与核心类型索引

### Contracts (6 个文件, 2483 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Contracts/ChineseErrorFormatter.cs` | 197 | ChineseErrorFormatter |
| `src/Contracts/Defaults.cs` | 84 | Defaults |
| `src/Contracts/SettingsSchema.Part2.cs` | 832 | SettingsSchema (partial), SortRow |
| `src/Contracts/SettingsSchema.cs` | 968 | StringIntPair, StringPair, SettingSpecTriple, SettingsSchema (partial) |
| `src/Contracts/Types.cs` | 353 | ErrorCode, TaskResult, TaskSpec |
| `src/Contracts/Version.cs` | 49 | VersionInfo |

### Infra (10 个文件, 3754 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Infra/Cad/AcadNativeCmd.cs` | 221 | AcadNativeCmd |
| `src/Infra/Cad/CadSelectionGuard.cs` | 68 | CadSelectionGuard |
| `src/Infra/Cad/LayerFilter.cs` | 249 | LayerInfo, LayerFilter |
| `src/Infra/Cad/PluginLog.cs` | 325 | PluginLog |
| `src/Infra/Cad/SysVarGuard.cs` | 194 | SysVarGuard |
| `src/Infra/Cad/UndoGuard.cs` | 104 | UndoGuard |
| `src/Infra/Cad/XDataIc.cs` | 289 | XDataIcInfo, XDataIc |
| `src/Infra/Graphics/GdiTextPolylines.cs` | 1056 | GdiPoint, GlyphData, FIXED, POINTFX, MAT2 ... (+7) |
| `src/Infra/Storage/AtomicJson.cs` | 536 | AtomicJson |
| `src/Infra/Storage/MiniJson.cs` | 712 | MiniJson, JsonParser, JsonWriter |

### Core (72 个文件, 52912 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Core/Align/AlignBatchSafety.cs` | 251 | AlignBatchSafety |
| `src/Core/Align/AlignModels.Part2.cs` | 166 | ScanContour (partial), AlignOptions (partial), AlignGroup (partial), AlignLayoutItem (partial), AlignLayoutKind ... (+5) |
| `src/Core/Align/AlignModels.cs` | 964 | AlignMath, AlignCollection, Point2D, BBox, Size2D ... (+28) |
| `src/Core/Align/AlignPlanRunner.cs` | 1193 [HIGH] | AlignPlanRunner |
| `src/Core/Align/AlignValueHelpers.cs` | 162 | AlignValueHelpers |
| `src/Core/Align/DeviationAndRotation.Part2.cs` | 316 | DeviationAndRotation (partial) |
| `src/Core/Align/DeviationAndRotation.cs` | 1093 | DeviationAndRotation (partial), MatchPair |
| `src/Core/Align/Grouping.Part2.cs` | 539 | Grouping (partial), MatchingEdge, MatchingEdgeKey, MatchingAdjEdge, MatchingSideNode ... (+3) |
| `src/Core/Align/Grouping.Part3.cs` | 951 | Grouping (partial), RankedShape, MatchCandidate |
| `src/Core/Align/Grouping.Part4.cs` | 584 | Grouping (partial) |
| `src/Core/Align/Grouping.cs` | 651 | Grouping (partial), GroupingContext, GroupGridRow, AttachmentChoice, SharedChoice ... (+3) |
| `src/Core/Align/LabelsAndProbe.Part2.cs` | 340 | LabelsAndProbe (partial) |
| `src/Core/Align/LabelsAndProbe.Part3.cs` | 207 | LabelsAndProbe (partial) |
| `src/Core/Align/LabelsAndProbe.cs` | 1141 [HIGH] | LabelsAndProbe (partial), CopyFeaturePattern, CopyFeatureSuffix |
| `src/Core/Align/LayoutAndValidate.Part2.cs` | 789 | LayoutAndValidate (partial), HorizontalPiece, MemberOwner |
| `src/Core/Align/LayoutAndValidate.cs` | 552 | LayoutAndValidate (partial), RawUnlabeledGroup |
| `src/Core/Align/SpatialAndGeometry.Part2.cs` | 1002 | SpatialAndGeometry (partial), Segment2, SegmentBoundsEntry, OutEdge |
| `src/Core/Align/SpatialAndGeometry.Part3.cs` | 546 | SpatialAndGeometry (partial), MemberPointsCacheKey |
| `src/Core/Align/SpatialAndGeometry.cs` | 740 | SpatialAndGeometry (partial), HorizontalPairCandidate, ShapeEntry, SapEntry, RowIdentityKey ... (+2) |
| `src/Core/Bh/BhFilter.cs` | 621 | BhPoint, BhOpenRow, BhColorPair, BhFilterResult, BhScanStat ... (+6) |
| `src/Core/Common/GeometryMath.cs` | 100 | GeometryMath |
| `src/Core/Common/MTextNormalizer.cs` | 65 | MTextNormalizer |
| `src/Core/Common/TaskBatchIsolation.cs` | 509 | Bounds2D, TaskLayerConfig, DimSignature, TaskBatchIsolation |
| `src/Core/Cut/AcutGeometry.cs` | 925 | AcutGeometry |
| `src/Core/Cut/CurvesAndHits.cs` | 546 | CurvesAndHits, SplitPt |
| `src/Core/Cut/CutModels.cs` | 479 | CutPoint, CutBBox, CutArcParams, CutHit, CutChainHit ... (+19) |
| `src/Core/Cut/FacesAndPlanning.Part2.cs` | 1182 [HIGH] | FacesAndPlanning (partial), SegCacheEntry, IndexedDouble, ChainNode, IndexedChainNode ... (+2) |
| `src/Core/Cut/FacesAndPlanning.cs` | 1177 [HIGH] | CutPlanConfig, CutEntity, CutLoop, CutLoopNearest, CutLoopOfResult ... (+11) |
| `src/Core/Cut/OffsetAndPaths.Part2.cs` | 780 | OffsetAndPaths (partial) |
| `src/Core/Cut/OffsetAndPaths.cs` | 821 | OffsetAndPaths (partial), CrossingEdge |
| `src/Core/Dimension/DimensionCore.Part2.cs` | 1046 | DimensionCore (partial), CutAxis, CutSeg, CutGroup, IndexedCutAxis ... (+1) |
| `src/Core/Dimension/DimensionCore.cs` | 1161 [HIGH] | DimensionPoint, DimensionBBox, DimensionContour, DimensionCutLine, DimensionReference ... (+11) |
| `src/Core/Impurity/ImpurityClassify.Part2.cs` | 669 | ImpurityClassify (partial), AreaDescItem, RectSizeKey, ParentRectKey |
| `src/Core/Impurity/ImpurityClassify.Part3.cs` | 840 | ImpurityClassify (partial) |
| `src/Core/Impurity/ImpurityClassify.cs` | 553 | ImpurityClassify (partial) |
| `src/Core/Impurity/ImpurityGeometry.Part2.cs` | 672 | ImpurityGeometry (partial), LoopEdge, CoreSeg |
| `src/Core/Impurity/ImpurityGeometry.cs` | 770 | ImpurityGeometry (partial), SapSortItem |
| `src/Core/Impurity/ImpurityModels.cs` | 717 | ImpurityConsts, ImpurityCancelledException, ImpurityPoint, ImpurityBox, ImpurityStyle ... (+19) |
| `src/Core/Impurity/ImpurityText.cs` | 495 | ImpurityText |
| `src/Core/Inset/InsetGeometry.cs` | 1007 | InsetGeometry, HeapEntry, ActiveMinHeap, AreaIndexPair, PieceSortEntry |
| `src/Core/Inset/InsetModels.cs` | 686 | InsetConstants, InsetPoint, InsetBox, InsetColorToken, InsetArcParams ... (+18) |
| `src/Core/Inset/InsetPlanner.cs` | 1140 [HIGH] | InsetPlanner |
| `src/Core/Layout/CompactLayoutHeuristics.cs` | 390 | CompactLayoutHeuristics |
| `src/Core/Layout/GapBandsAndVerify.Part2.cs` | 1160 [HIGH] | GapBandsAndVerify (partial), PreverifyEntry |
| `src/Core/Layout/GapBandsAndVerify.Part3.cs` | 640 | GapBandsAndVerify (partial) |
| `src/Core/Layout/GapBandsAndVerify.cs` | 589 | GapCheckThresholds, GapViolation, PreverifyHealResult, GapBandProfileKey, BandBlockBounds ... (+6) |
| `src/Core/Layout/Labels.Part2.cs` | 1098 | Labels (partial), OrientationCandidate |
| `src/Core/Layout/Labels.cs` | 1130 [HIGH] | BoardFooterLine, Labels (partial), ReferenceIdentityComparer, BandMap, FullWindowCacheKey ... (+5) |
| `src/Core/Layout/LayoutBatchSafety.cs` | 409 | LayoutBatchSafety, ReferenceBoardItemComparer |
| `src/Core/Layout/LayoutModels.Part2.cs` | 546 | ScanTextPart2, LayoutOptionsPart2, LayoutPiecePart2, BoardItemPart2, BoardStatePart2 ... (+10) |
| `src/Core/Layout/LayoutModels.cs` | 1031 | LayoutNumeric, Span2D, KernelBand, KernelWorkItem, DilationStep ... (+30) |
| `src/Core/Layout/OptionsAndPieces.Part2.cs` | 167 | OptionsAndPieces (partial) |
| `src/Core/Layout/OptionsAndPieces.Part3.cs` | 809 | OptionsAndPieces (partial) |
| `src/Core/Layout/OptionsAndPieces.cs` | 997 | OptionsAndPieces (partial) |
| `src/Core/Layout/OrchestrateAndValidate.Part2.cs` | 1049 | OrchestrateAndValidate (partial), GapOffsetEntry |
| `src/Core/Layout/OrchestrateAndValidate.cs` | 1014 | EmbeddedContourFilterResult, LayoutSummary, OrchestrateAndValidate (partial), SelectedContourEntry |
| `src/Core/Layout/PackingBoard.Part2.cs` | 695 | PackingBoard (partial), PassRank |
| `src/Core/Layout/PackingBoard.cs` | 1038 | PackingBoard (partial), BoardIdentityEntry |
| `src/Core/Layout/PackingStrategy.Part2.cs` | 753 | PackingStrategy (partial), BoardRank, SyntheticGroupEntry, SortEntry |
| `src/Core/Layout/PackingStrategy.Part3.cs` | 433 | PackingStrategy (partial) |
| `src/Core/Layout/PackingStrategy.cs` | 798 | PackingStrategy (partial), SpotChoice, CompactScore |
| `src/Core/Layout/PlacementAndDilation.Part2.cs` | 783 | PlacementAndDilation (partial) |
| `src/Core/Layout/PlacementAndDilation.Part3.cs` | 364 | PlacementAndDilation (partial) |
| `src/Core/Layout/PlacementAndDilation.Part4.cs` | 443 | PlacementAndDilation (partial) |
| `src/Core/Layout/PlacementAndDilation.cs` | 1065 | PlacementAndDilation (partial), RankedSpot |
| `src/Core/Layout/ProfileAndFrontier.Part2.cs` | 1120 [HIGH] | ProfileAndFrontier (partial), KernelCacheKey, BaseCandidateKey, ProfileCacheKey, PointSetIdentity ... (+4) |
| `src/Core/Layout/ProfileAndFrontier.Part3.cs` | 625 | ProfileAndFrontier (partial) |
| `src/Core/Layout/ProfileAndFrontier.cs` | 1097 | ProfileAndFrontier (partial) |
| `src/Core/Layout/TailRepackOps.cs` | 646 | TailRepackOps |
| `src/Core/Overlap/OverlapCore.Part2.cs` | 1049 | OverlapCore (partial), GeomRecord, StyleKey, BucketKey, CircleBucketKey ... (+7) |
| `src/Core/Overlap/OverlapCore.Part3.cs` | 897 | OverlapCore (partial) |
| `src/Core/Overlap/OverlapCore.cs` | 929 | OverlapPoint, OverlapVertexPair, OverlapEntity, OverlapSignature, OverlapPlanItem ... (+3) |

### Tasks (40 个文件, 28759 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Tasks/Common/CadEntityUtils.cs` | 570 | CadEntityUtils |
| `src/Tasks/Common/CadLayerOps.cs` | 164 | CadLayerOps |
| `src/Tasks/Common/CadPickOps.cs` | 270 | CadPickReferenceOptions, CadPickReferenceResult, CadPickOps |
| `src/Tasks/Common/CadScanner.Part2.cs` | 957 | CadScanner (partial) |
| `src/Tasks/Common/CadScanner.cs` | 797 | CadScanOptions, CadScanner (partial), CadLayerState |
| `src/Tasks/Common/CadTaskRunner.cs` | 192 | CadWriteOptions, CadTaskRunner |
| `src/Tasks/Common/DimAssocProtector.cs` | 793 | DimAssocProtector, SavedDimTextState |
| `src/Tasks/Task01Bh.Cluster.cs` | 391 | Task01Bh (partial), PeditCandidate |
| `src/Tasks/Task01Bh.Dimensions.cs` | 29 | Task01Bh (partial) |
| `src/Tasks/Task01Bh.Geometry.cs` | 990 | Task01Bh (partial), PolyVertex |
| `src/Tasks/Task01Bh.cs` | 903 | BhRunOptions, BhRunResult, Task01Bh (partial) |
| `src/Tasks/Task02Inset.Ops.cs` | 848 | Task02Inset (partial), OffsetAttemptResult |
| `src/Tasks/Task02Inset.Scan.cs` | 659 | Task02Inset (partial) |
| `src/Tasks/Task02Inset.cs` | 914 | NsRunOptions, NsApplyItemRecord, NsSkippedItem, NsApplyResult, NsBatchApplyOutcome ... (+1) |
| `src/Tasks/Task03Cut.Dimensions.cs` | 27 | Task03Cut (partial) |
| `src/Tasks/Task03Cut.DumpIo.cs` | 1001 | Task03Cut (partial), OpenBBoxInfo |
| `src/Tasks/Task03Cut.Models.cs` | 468 | QgRunOptions, QgPieceRecord, QgShapeResult, QgSkippedItem, QgApplyResult ... (+8) |
| `src/Tasks/Task03Cut.Planner.Part2.cs` | 598 | Task03Cut (partial) |
| `src/Tasks/Task03Cut.Planner.cs` | 726 | Task03Cut (partial), SegNodeRef, SegNodeItem, PolyNodeEntry, CutEdgeKey ... (+3) |
| `src/Tasks/Task03Cut.Select.cs` | 283 | Task03Cut (partial) |
| `src/Tasks/Task03Cut.cs` | 963 | Task03Cut (partial) |
| `src/Tasks/Task04Align.Helpers.cs` | 472 | Task04Align (partial) |
| `src/Tasks/Task04Align.Part2.cs` | 1058 | Task04Align (partial), DqLabelJob |
| `src/Tasks/Task04Align.Part3.cs` | 1129 [HIGH] | Task04Align (partial), DqInteractivePick |
| `src/Tasks/Task04Align.Verify.Part2.cs` | 302 | Task04Align (partial), LabelHealTarget |
| `src/Tasks/Task04Align.Verify.cs` | 1017 | Task04Align (partial), DqVerifyLabelBox |
| `src/Tasks/Task04Align.cs` | 1014 | DqRunOptions, DqApplyItemResult, DqLabelOverlap, DqLabelMove, DqDeformedDetail ... (+3) |
| `src/Tasks/Task05Layout.Draw.cs` | 1067 | Task05Layout (partial), GlyphTemplateKey, PbNativeLabelJob |
| `src/Tasks/Task05Layout.Models.cs` | 578 | PbRunOptions, PbApplyItemResult, PbApplyBoardResult, PbDeformedDetail, PbOversizedItem ... (+9) |
| `src/Tasks/Task05Layout.Ops.cs` | 687 | Task05Layout (partial) |
| `src/Tasks/Task05Layout.Select.cs` | 649 | Task05Layout (partial) |
| `src/Tasks/Task05Layout.Verify.cs` | 1186 [HIGH] | Task05Layout (partial), PbOutlineEntry, PbLabelBoxEntry, PbProblemDiag |
| `src/Tasks/Task05Layout.cs` | 1051 | Task05Layout (partial), PbPickResult |
| `src/Tasks/Task06Dimension.Part2.cs` | 1052 | Task06Dimension (partial) |
| `src/Tasks/Task06Dimension.cs` | 675 | BzRunOptions, BzDimensionRecord, BzSkippedItem, BzApplyResult, Task06Dimension (partial) |
| `src/Tasks/Task07Dedup.cs` | 937 | QcRunOptions, QcGroupResult, QcSkippedItem, QcApplyResult, Task07Dedup ... (+1) |
| `src/Tasks/Task08CleanImpurity.Ops.cs` | 1086 | Task08CleanImpurity (partial), ApplyCleanupOutcome, PromptDeleteOutcome, ApplyRestoreOutcome, GrayBlockContext ... (+1) |
| `src/Tasks/Task08CleanImpurity.Pick.cs` | 436 | Task08CleanImpurity (partial), InteractivePickState |
| `src/Tasks/Task08CleanImpurity.Scan.cs` | 908 | Task08CleanImpurity (partial), BlockColorScanState |
| `src/Tasks/Task08CleanImpurity.cs` | 912 | JtRunOptions, JthRunOptions, JtApplyResult, JthRestoreResult, Task08CleanImpurity (partial) |

### App (11 个文件, 7771 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/App/AppStateMachine.cs` | 581 | TaskPhase, InvalidStateTransitionError, AppStateMachine |
| `src/App/Engine/PluginCommands.Part2.cs` | 916 | PluginCommands (partial) |
| `src/App/Engine/PluginCommands.Settings.cs` | 647 | PluginCommands (partial) |
| `src/App/Engine/PluginCommands.cs` | 1078 | PluginEntry, PluginLogTraceListener, PluginCommands (partial) |
| `src/App/Host/AcadComLauncher.cs` | 1195 [HIGH] | AcadComLauncher, ComWorkItem, RECT |
| `src/App/Host/CadHotkeyController.cs` | 463 | CadHotkeyController |
| `src/App/Host/EmbeddedPluginCache.cs` | 270 | EmbeddedPluginCache, HashCacheEntry |
| `src/App/Host/HostCoordinator.cs` | 1157 [HIGH] | HostCoordinator |
| `src/App/Host/Program.cs` | 761 | Program, RollingFileTraceListener |
| `src/App/SettingsService.cs` | 255 | SettingsService |
| `src/App/TaskRegistry.cs` | 448 | TaskPage1Tuple, TaskRegistry |

### Ui (36 个文件, 24859 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Ui/AppIconHelper.cs` | 95 | AppIconHelper |
| `src/Ui/CadHomeGrid.InlineEditor.cs` | 719 | InlineParamsSavedEventArgs, CadHomeGrid (partial) |
| `src/Ui/CadHomeGrid.cs` | 691 | TaskCardActionEventArgs, CadHomeGrid (partial) |
| `src/Ui/CadTaskCardControl.cs` | 620 | CadGroupHeaderControl, CadTaskCardControl |
| `src/Ui/Controls/InlineBanner.cs` | 569 | InlineBannerLevel, InlineBanner |
| `src/Ui/Controls/ModernInputs.cs` | 623 | ModernInputDraw, ModernCheckBox, ModernRadioButton, ModernComboBox, ModernTextBoxHost ... (+1) |
| `src/Ui/Controls/ModernToggleSwitch.cs` | 317 | ModernToggleSwitch |
| `src/Ui/Controls/RoundedButton.cs` | 373 | UiButtonVariant, RoundedButton |
| `src/Ui/Controls/SurfaceCard.cs` | 250 | SurfaceCard |
| `src/Ui/Controls/ThemedForm.cs` | 208 | ThemedForm |
| `src/Ui/Controls/ThemedMessageDialog.cs` | 607 | ThemedMessageKind, ThemedMessageDialog |
| `src/Ui/Controls/UiDrawHelper.cs` | 370 | UiDrawHelper |
| `src/Ui/FaultAdvisorForm.cs` | 976 | FaultAdviceItem, FaultAdvice, LocateHandlesEventArgs, FaultAdvisorForm |
| `src/Ui/Jdpaint/JdpaintFloatingBarForm.cs` | 1144 [HIGH] | JdpaintTemplateSelectedEventArgs, JdpaintPositionEventArgs, JdpaintFloatingBarForm, BarVisualState |
| `src/Ui/Jdpaint/JdpaintHomePanel.Floating.cs` | 438 | JdpaintHomePanel (partial) |
| `src/Ui/Jdpaint/JdpaintHomePanel.cs` | 727 | JdpaintSettingsTabEventArgs, JdpaintChipClickEventArgs, JdpaintHomePanel (partial) |
| `src/Ui/Jdpaint/JdpaintSchemeEditorForm.Layout.cs` | 503 | JdpaintSchemeEditorForm (partial) |
| `src/Ui/Jdpaint/JdpaintSchemeEditorForm.cs` | 932 | JdpaintSchemeEditorForm (partial) |
| `src/Ui/Jdpaint/JdpaintTaskCardControl.cs` | 468 | JdpaintTaskCardControl |
| `src/Ui/Jdpaint/JdpaintWorkspaceController.Execution.cs` | 1151 [HIGH] | JdpaintWorkspaceController (partial) |
| `src/Ui/Jdpaint/JdpaintWorkspaceController.cs` | 1187 [HIGH] | JdpaintTemplatePreviewSnapshot, JdpaintRunStatusEventArgs, JdpaintConnectionEventArgs, JdpaintLogEventArgs, JdpaintBusyEventArgs ... (+2) |
| `src/Ui/LogViewerForm.cs` | 1179 [HIGH] | LogViewerForm |
| `src/Ui/MainForm.DockAndFocus.cs` | 582 | MainForm (partial) |
| `src/Ui/MainForm.cs` | 1184 [HIGH] | MainForm (partial) |
| `src/Ui/QuickParamDialog.cs` | 725 | QuickParamSavedEventArgs, QuickParamDialog |
| `src/Ui/SettingsForm.AutoSave.cs` | 470 | SettingsForm (partial), PillPanel |
| `src/Ui/SettingsForm.Cad2.cs` | 826 | SettingsForm (partial) |
| `src/Ui/SettingsForm.GeneralAndCad1.cs` | 595 | SettingsForm (partial) |
| `src/Ui/SettingsForm.Helpers.cs` | 1126 [HIGH] | SettingsForm (partial) |
| `src/Ui/SettingsForm.Jdpaint.cs` | 412 | SettingsForm (partial) |
| `src/Ui/SettingsForm.cs` | 1151 [HIGH] | SettingsSavedEventArgs, SettingsForm (partial), NavRowPanel, SearchClearButton, NavEntry ... (+1) |
| `src/Ui/SideRail.cs` | 675 | SideRailEventArgs, SideRail, RailItem |
| `src/Ui/ThemePalette.cs` | 869 | IThemeAwareControl, ThemePalette |
| `src/Ui/UiSmokeAuditor.cs` | 604 | UiMatrixAuditCallbacks, UiAuditResult, UiSmokeAuditor |
| `src/Ui/VectorIcons.cs` | 730 | VectorIcons |
| `src/Ui/Win32WindowHelper.cs` | 763 | Win32WindowHelper, RECT, RedrawFreezeScope |

### Jdpaint (27 个文件, 20487 行)

| 文件 | 行数 | 主要类型 |
| --- | ---: | --- |
| `src/Jdpaint/Accessibility.cs` | 1144 [HIGH] | WIN32_GUID, VariantRecord, VARIANT, AccessibilityError, ComInitialization ... (+7) |
| `src/Jdpaint/HotkeyManager.cs` | 1031 | HotkeyModifierOption, ParsedHotkey, HotkeyStartResult, HotkeyManager, HotkeyWorkerState |
| `src/Jdpaint/JdpaintParameters.cs` | 899 | ParameterError, RadiusCompensation, ApproachMethod, CuttingDirection, MachiningOrder ... (+10) |
| `src/Jdpaint/JdpaintPathDiscovery.Parsers.cs` | 492 | JdpaintPathDiscovery (partial) |
| `src/Jdpaint/JdpaintPathDiscovery.Probes.cs` | 566 | JdpaintPathDiscovery (partial) |
| `src/Jdpaint/JdpaintPathDiscovery.cs` | 581 | RunningJdpaintFollowDecision, JdpaintPathDiscovery (partial), CacheEntry, SortItem, DirNode |
| `src/Jdpaint/JdpaintWaitOps.cs` | 221 | JdpaintWaitOptions, JdpaintWaitOps |
| `src/Jdpaint/MethodLibrary.Part2.cs` | 788 | MethodLibrary (partial) |
| `src/Jdpaint/MethodLibrary.cs` | 1154 [HIGH] | MthMethodRecord, MthTemplateChoice, TemplateDetailGroup, MthChoicesResult, CalibratedDetailsResult ... (+7) |
| `src/Jdpaint/PathTemplate.Part2.cs` | 1112 [HIGH] | RemoteMemory, TemplateApplyResult, TemplateConfig, PathTemplate (partial) |
| `src/Jdpaint/PathTemplate.cs` | 1149 [HIGH] | TemplateChoice, PathTemplate (partial) |
| `src/Jdpaint/PathTemplateConsts.cs` | 206 | TemplateError, IToolpathWizardSession, IToolpathWizardBridge, TVITEMW, PathTemplateConsts |
| `src/Jdpaint/PathTemplateDialogs.cs` | 1081 | TemplateItem, DialogButtonInfo, GroupMethodMatch, TemplateDialog, StackEntry ... (+1) |
| `src/Jdpaint/PathTemplateWizardOps.cs` | 374 | TemplateSaveResult, PathTemplateWizardOps |
| `src/Jdpaint/SchemeStore.cs` | 444 | SchemeStoreError, SchemeIssue, SchemeStore |
| `src/Jdpaint/StartpointClick.Part2.cs` | 1183 [HIGH] | StartpointClick (partial), StartPointClickMonitor, HookStartState |
| `src/Jdpaint/StartpointClick.cs` | 656 | StartpointCanvasHit, StartpointResult, StartpointMonitorStartResult, StartpointClick (partial), CachedJdpaintEntry |
| `src/Jdpaint/ToolLibrary.cs` | 1090 | ToolLibraryError, ToolDoubleField, Tool, ToolGroup, ToolLibrary ... (+2) |
| `src/Jdpaint/ToolpathWizard.Part2.cs` | 940 | ToolpathWizard (partial) |
| `src/Jdpaint/ToolpathWizard.cs` | 694 | ControlReading, ControlReadingsResult, ToolpathWizardBridge, ToolpathWizard (partial) |
| `src/Jdpaint/ToolpathWizardConsts.cs` | 69 | ToolpathWizardConsts |
| `src/Jdpaint/ToolpathWizardPages.cs` | 968 | WizardPageSection, ToolMetaResult, ToolpathWizardPages |
| `src/Jdpaint/ToolpathWizardSession.cs` | 596 | ToolpathWizardError, WizardLedgerEntry, WizardSession, ToolpathWizardSession, LedgerFileRecord |
| `src/Jdpaint/ToolpathWizardTree.cs` | 492 | RowClickCandidate, ToolRowPath, ToolpathWizardTree |
| `src/Jdpaint/Win32Defs.cs` | 717 | JdpaintCancelledException, JdpaintCancelState, Win32DebugLog, Win32Defs, POINT ... (+10) |
| `src/Jdpaint/Win32Input.Part2.cs` | 1150 [HIGH] | Win32Input (partial) |
| `src/Jdpaint/Win32Input.cs` | 690 | WindowError, WindowInfo, Win32Input (partial), WindowCandidate |
