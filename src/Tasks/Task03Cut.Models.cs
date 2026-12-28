using System;
using System.Collections.Generic;
using PureCS.Contracts;
using PureCS.Core.Cut;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class QgRunOptions
    {
        public string CleanLayer;
        public string CutLayer;
        public double OverMm;
        public bool DeleteSource;
        public bool CheckOnly;
        public bool Interactive;
        public bool IncludeBlocks;
        public int BlkMax;
        public double BboxMargin;
        public double AreaTolRel;
        public double SumTolRel;
        public List<string> Handles;
        public List<string> ExcludedLayers;
        public string ReferenceTieHandle;
        public bool HasTieColor;
        public int TieColor;
        public int TieTrueColor;

        // V2 Source: src/autocut.py:98-123 + src/autocut_sel.py:318-323 (CFG & _run_cut options)
        public QgRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            CutLayer = Defaults.CUT_DEFAULT_LAYER;
            OverMm = 3.0;
            DeleteSource = true;
            CheckOnly = false;
            Interactive = false;
            IncludeBlocks = true;
            BlkMax = 300;
            BboxMargin = 30.0;
            AreaTolRel = 1e-7;
            SumTolRel = 1e-7;
            Handles = new List<string>();
            ExcludedLayers = new List<string>();
            ReferenceTieHandle = "";
            HasTieColor = false;
            TieColor = 0;
            TieTrueColor = 0;
        }
    }

    public sealed class QgPieceRecord
    {
        public string Name;
        public string Handle;
        public double ExpectedArea;
        public double CadArea;

        // V2 Source: src/autocut_runner.py:217-227 (made piece record)
        public QgPieceRecord()
        {
            Name = "";
            Handle = "";
        }

        // V2 Source: src/autocut_runner.py:217-227 (made piece record)
        public QgPieceRecord(string name, string handle, double expectedArea, double cadArea)
        {
            Name = name ?? "";
            Handle = handle ?? "";
            ExpectedArea = expectedArea;
            CadArea = cadArea;
        }
    }

    public sealed class QgShapeResult
    {
        public string Handle;
        public bool Ok;
        public bool Ring;
        public int Pieces;
        public double OrigArea;
        public double CadSum;
        public double ExpectedSum;
        public double Diff;
        public double OverMm;
        public int BadCorners;
        public List<string> Holes;
        public List<string> PieceHandles;
        public List<QgPieceRecord> PieceRecords;
        public List<string> Fail;
        public List<string> DeleteFailed;
        public List<string> Restored;
        public List<string> RollbackFailed;
        public bool DeleteVerified;
        public string Error;

        // V2 Source: src/autocut_runner.py:267-350 + 498-502 (shape cut result dict)
        public QgShapeResult()
        {
            Handle = "";
            Holes = new List<string>();
            PieceHandles = new List<string>();
            PieceRecords = new List<QgPieceRecord>();
            Fail = new List<string>();
            DeleteFailed = new List<string>();
            Restored = new List<string>();
            RollbackFailed = new List<string>();
            Error = "";
        }

        // V2 Source: src/autocut_runner.py:267-350 (serializable shape result)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["handle"] = Handle ?? "";
            row["ok"] = Ok;
            row["ring"] = Ring;
            row["pieces"] = Pieces;
            row["orig"] = OrigArea;
            row["cad_sum"] = CadSum;
            row["expected_sum"] = ExpectedSum;
            row["diff"] = Diff;
            row["over_mm"] = OverMm;
            row["bad_corners"] = BadCorners;
            row["holes"] = QgApplyResult.ToStringObjects(Holes);
            row["handles"] = QgApplyResult.ToStringObjects(PieceHandles);
            row["fail"] = QgApplyResult.ToStringObjects(Fail);
            row["delete_failed"] = QgApplyResult.ToStringObjects(DeleteFailed);
            row["restored"] = QgApplyResult.ToStringObjects(Restored);
            row["rollback_failed"] = QgApplyResult.ToStringObjects(RollbackFailed);
            row["delete_verified"] = DeleteVerified;
            row["error"] = Error ?? "";

            List<object> recRows = new List<object>();
            for (int i = 0; i < PieceRecords.Count; i++)
            {
                QgPieceRecord pr = PieceRecords[i];
                Dictionary<string, object> pDict = new Dictionary<string, object>();
                pDict["name"] = pr.Name ?? "";
                pDict["handle"] = pr.Handle ?? "";
                pDict["expected_area"] = pr.ExpectedArea;
                pDict["cad_area"] = pr.CadArea;
                recRows.Add(pDict);
            }
            row["piece_records"] = recRows;
            return row;
        }
    }

    public sealed class QgSkippedItem
    {
        public string Handle;
        public string Reason;

        // V2 Source: src/autocut_sel.py:482-537 (skipped_plans item)
        public QgSkippedItem()
        {
            Handle = "";
            Reason = "";
        }

        // V2 Source: src/autocut_sel.py:482-537 (skipped_plans item)
        public QgSkippedItem(string handle, string reason)
        {
            Handle = handle ?? "";
            Reason = reason ?? "";
        }
    }

    public sealed class QgApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public bool DeleteSource;
        public bool DeleteAuditOk;
        public string CutLayer;
        public double OverMm;
        public int TieColor;
        public int TieTrueColor;
        public string TieHandle;
        public int ScannedCount;
        public int BlockUsed;
        public int BlockTotal;
        public int TieCandidateCount;
        public int SelectedCount;
        public int ValidCount;
        public int ShapeGroupCount;
        public int PlanCount;
        public int OkShapeCount;
        public int FailedShapeCount;
        public int TotalPieceCount;
        public int DimLocked;
        public int DimDisassoc;
        public List<QgShapeResult> Results;
        public List<QgSkippedItem> Skipped;
        public List<string> UncutContainers;
        public List<string> Problems;
        public List<string> Logs;
        public string Message;

        // V2 Source: src/autocut_sel.py:604-680 (_run_cut summary result)
        public QgApplyResult()
        {
            CutLayer = Defaults.CUT_DEFAULT_LAYER;
            TieHandle = "";
            Results = new List<QgShapeResult>();
            Skipped = new List<QgSkippedItem>();
            UncutContainers = new List<string>();
            Problems = new List<string>();
            Logs = new List<string>();
            Message = "";
        }

        // V2 Source: src/autocut_sel.py:604-680 (serializable QG report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["delete_source"] = DeleteSource;
            root["delete_audit_ok"] = DeleteAuditOk;
            root["cut_layer"] = CutLayer ?? "";
            root["over_mm"] = OverMm;
            root["tie_color"] = TieColor;
            root["tie_true_color"] = TieTrueColor;
            root["tie_handle"] = TieHandle ?? "";
            root["scanned_count"] = ScannedCount;
            root["block_used"] = BlockUsed;
            root["block_total"] = BlockTotal;
            root["tie_candidate_count"] = TieCandidateCount;
            root["selected_count"] = SelectedCount;
            root["valid_count"] = ValidCount;
            root["shape_group_count"] = ShapeGroupCount;
            root["plan_count"] = PlanCount;
            root["ok_shape_count"] = OkShapeCount;
            root["failed_shape_count"] = FailedShapeCount;
            root["total_piece_count"] = TotalPieceCount;
            root["dim_locked"] = DimLocked;
            root["dim_disassoc"] = DimDisassoc;
            root["uncut_containers"] = ToStringObjects(UncutContainers);
            root["problems"] = ToStringObjects(Problems);
            root["logs"] = ToStringObjects(Logs);
            root["message"] = Message ?? "";

            List<object> shapeRows = new List<object>();
            for (int i = 0; i < Results.Count; i++)
            {
                shapeRows.Add(Results[i].ToDictionary());
            }
            root["results"] = shapeRows;

            List<object> skippedRows = new List<object>();
            for (int i = 0; i < Skipped.Count; i++)
            {
                QgSkippedItem s = Skipped[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["handle"] = s.Handle ?? "";
                row["reason"] = s.Reason ?? "";
                skippedRows.Add(row);
            }
            root["skipped"] = skippedRows;

            return root;
        }

        // V2 Source: src/autocut_sel.py:604-680 (serializable QG report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }

        // V2 Source: src/autocut_sel.py:604-680 (string list helper)
        internal static List<object> ToStringObjects(IList<string> values)
        {
            List<object> rows = new List<object>();
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    rows.Add(values[i] ?? "");
                }
            }
            return rows;
        }
    }

    public static partial class Task03Cut
    {
        internal sealed class CutColorKey : IEquatable<CutColorKey>
        {
            public int Eff;
            public int TrueColor;

            // V2 Source: src/autocut_sel_pick.py:106-123 (_parse_color_token)
            public CutColorKey(int eff, int trueColor)
            {
                Eff = eff;
                TrueColor = trueColor > 0 ? trueColor : 0;
            }

            // V2 Source: src/autocut_sel_pick.py:570-573 (_color_label)
            public string Label()
            {
                if (TrueColor > 0)
                {
                    return Eff.ToString() + ":" + TrueColor.ToString();
                }
                return Eff.ToString();
            }

            // V2 Source: src/autocut_sel_pick.py:576-579 (_entity_matches_tie_colors)
            public bool Equals(CutColorKey other)
            {
                if (other == null)
                {
                    return false;
                }
                return Eff == other.Eff && TrueColor == other.TrueColor;
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as CutColorKey);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (Eff * 397) ^ TrueColor;
                }
            }
        }

        internal sealed class CutDumpEntity
        {
            public string Handle;
            public int Color;
            public int Eff;
            public int TrueColor;
            public bool Closed;
            public string Type;
            public string Layer;
            public bool InBlock;
            public List<CutPoint> Points;
            public List<double> Bulges;

            // V2 Source: src/infra/cad/autocut_dump_io.py:786-820 (parse_dump entity dict)
            public CutDumpEntity()
            {
                Handle = "";
                Type = "";
                Layer = "";
                Points = new List<CutPoint>();
                Bulges = new List<double>();
            }

            // V2 Source: src/core/cut/faces_and_planning.py:18-45 (CutEntity conversion)
            public CutEntity ToCutEntity()
            {
                return new CutEntity(
                    Handle,
                    Layer,
                    Closed,
                    new List<CutPoint>(Points),
                    new List<double>(Bulges));
            }
        }

        internal sealed class CutDumpResult
        {
            public List<CutDumpEntity> Entities;
            public Dictionary<string, CutDumpEntity> ByHandle;
            public int BlockUsed;
            public int BlockTotal;

            // V2 Source: src/infra/cad/autocut_dump_io.py:780-820 (parse_dump result + LAST_BLK)
            public CutDumpResult()
            {
                Entities = new List<CutDumpEntity>();
                ByHandle = new Dictionary<string, CutDumpEntity>(StringComparer.OrdinalIgnoreCase);
            }
        }

        internal sealed class TieRefInfo
        {
            public string Handle;
            public int RawColor;
            public int EffColor;
            public int TrueColor;
            public string Type;

            // V2 Source: src/autocut_sel_pick.py:155-184 (_parse_tie)
            public TieRefInfo()
            {
                Handle = "";
                Type = "";
            }
        }

        internal sealed class TiePickStats
        {
            public int ByColor;
            public int ByLayer;
            public int Polyline;
            public int Arc;
            public int SkipNonLine;
            public int SkipShort;
            public int SkipClosed;
        }

        internal sealed class CutShapePlan
        {
            public string Handle;
            public List<string> Holes;
            public bool Ring;
            public string Layer;
            public double AOrig;
            public double AOuter;
            public double AHole;
            public double ASum;
            public double OverMm;
            public int Bad;
            public List<CutPiece> Pieces;

            // V2 Source: src/autocut_planner.py:42-43 + src/core/cut/faces_and_planning.py:1060-1071
            public CutShapePlan()
            {
                Handle = "";
                Holes = new List<string>();
                Layer = "";
                Pieces = new List<CutPiece>();
            }
        }

        internal sealed class CutChordItem
        {
            public CutPoint P0;
            public CutPoint P1;
            public List<CutPoint> Path;
            public double Bulge;
            public bool OnBnd0;
            public bool OnBnd1;

            // V2 Source: src/autocut_planner.py:114-240 (chord / partial_cut dict)
            public CutChordItem()
            {
            }

            // V2 Source: src/autocut_planner.py:259 (dedupe conversion)
            public CutTie ToCutTie()
            {
                CutBBox bb;
                if (Math.Abs(Bulge) >= 1e-12 && (Path == null || Path.Count <= 2))
                {
                    bb = AcutGeometry.SegBboxExact(P0, P1, Bulge);
                }
                else if (Path != null && Path.Count >= 2)
                {
                    bb = AcutGeometry.PointsBbox(Path);
                }
                else
                {
                    bb = AcutGeometry.SegBboxExact(P0, P1, 0.0);
                }
                return new CutTie(P0, P1, bb, Path, Bulge);
            }
        }
    }
}
