using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class PbRunOptions
    {
        public string CleanLayer;
        public string AlignLayer;
        public string LayoutLayer;
        public string FrameLayer;
        public string PackMode;
        public double BoardW;
        public double BoardH;
        public double LeftMargin;
        public double RightMargin;
        public double TopMargin;
        public double BottomMargin;
        public double PieceGap;
        public double LabelGap;
        public double LabelColGap;
        public double LabelRowGap;
        public double BoardGap;
        public double BoardOffsetX;
        public string Customer;
        public string Material;
        public string Quantity;
        public List<string> LayoutPianFeatures;
        public List<string> Handles;
        public List<string> SelectedTextHandles;
        public List<string> ExcludedLayers;
        public bool Interactive;
        public bool CheckOnly;
        public bool IncludeExtendedCurves;
        public bool UseVectorGlyphs;
        public bool DrawInnerFrame;
        public bool IsolateOversized;
        public bool PromptOversizedInteractive;
        public bool MarkOversizedRed;
        public bool RestrictToSourceLayers;
        public bool AutoLabelFallback;
        public bool ForceSyntheticLabels;
        public int MaxHealRounds;
        public string GlyphFontName;
        public int GlyphCurveSteps;
        public Dictionary<string, object> ExtraOptions;

        // V2 Source: src/autocut_layout_align.py:131-685 + src/core/layout/options_and_pieces.py:170-286
        public PbRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            AlignLayer = Defaults.ALIGN_DEFAULT_LAYER;
            LayoutLayer = Defaults.LAYOUT_DEFAULT_LAYER;
            FrameLayer = Defaults.FRAME_DEFAULT_LAYER;
            PackMode = OptionsAndPieces.DEFAULT_PACK_MODE;
            BoardW = OptionsAndPieces.BOARD_W;
            BoardH = OptionsAndPieces.BOARD_H;
            LeftMargin = OptionsAndPieces.LEFT_MARGIN;
            RightMargin = OptionsAndPieces.RIGHT_MARGIN;
            TopMargin = OptionsAndPieces.TOP_MARGIN;
            BottomMargin = OptionsAndPieces.BOTTOM_MARGIN;
            PieceGap = OptionsAndPieces.PIECE_GAP;
            LabelGap = OptionsAndPieces.LABEL_GAP;
            LabelColGap = OptionsAndPieces.LABEL_COL_GAP;
            LabelRowGap = OptionsAndPieces.LABEL_ROW_GAP;
            BoardGap = OptionsAndPieces.BOARD_GAP;
            BoardOffsetX = OptionsAndPieces.BOARD_OFFSET_X;
            Customer = "";
            Material = "";
            Quantity = "";
            LayoutPianFeatures = new List<string>();
            Handles = new List<string>();
            SelectedTextHandles = new List<string>();
            ExcludedLayers = new List<string>();
            Interactive = false;
            CheckOnly = false;
            IncludeExtendedCurves = false;
            UseVectorGlyphs = true;
            DrawInnerFrame = false;
            IsolateOversized = true;
            PromptOversizedInteractive = false;
            MarkOversizedRed = true;
            RestrictToSourceLayers = false;
            AutoLabelFallback = true;
            ForceSyntheticLabels = false;
            MaxHealRounds = 2;
            GlyphFontName = PureCS.Infra.Graphics.GdiTextPolylines.DEFAULT_FONT_NAME;
            GlyphCurveSteps = PureCS.Infra.Graphics.GdiTextPolylines.DEFAULT_CURVE_STEPS;
            ExtraOptions = new Dictionary<string, object>();
        }
    }

    public sealed class PbApplyItemResult
    {
        public int Order;
        public int Plate;
        public string Label;
        public List<string> SourceHandles;
        public List<string> CopyHandles;
        public string LabelHandle;
        public bool LabelIsOutline;
        public List<string> LabelAllHandles;
        public double Left;
        public double Bottom;
        public double Right;
        public double Top;
        public double LabelX;
        public double LabelY;
        public double RotationAngleDeg;
        public double ShapeDx;
        public double ShapeDy;

        // V2 Source: src/layout_cad.py:611-670 (parse_result shape/label rows)
        public PbApplyItemResult()
        {
            Label = "";
            SourceHandles = new List<string>();
            CopyHandles = new List<string>();
            LabelHandle = "";
            LabelAllHandles = new List<string>();
        }
    }

    public sealed class PbApplyBoardResult
    {
        public int Index;
        public double Left;
        public double Bottom;
        public double Right;
        public double Top;
        public double InnerLeft;
        public double InnerBottom;
        public double InnerRight;
        public double InnerTop;
        public string FrameHandle;
        public string InnerFrameHandle;
        public string LabelHandle;
        public List<string> FooterHandles;
        public int RepeatCount;
        public double Fill;

        // V2 Source: src/layout_cad.py:637-661 (parse_result board/label/footer rows)
        public PbApplyBoardResult()
        {
            FrameHandle = "";
            InnerFrameHandle = "";
            LabelHandle = "";
            FooterHandles = new List<string>();
            RepeatCount = 1;
        }
    }

    public sealed class PbDeformedDetail
    {
        public string Label;
        public string SourceHandle;
        public string CopyHandle;
        public string Detail;

        // V2 Source: src/autocut_layout_align_verify.py:216-223 (deformed_details)
        public PbDeformedDetail()
        {
            Label = "";
            SourceHandle = "";
            CopyHandle = "";
            Detail = "";
        }
    }

    public sealed class PbOversizedItem
    {
        public string Label;
        public string Reason;
        public double Width;
        public double Height;
        public double InnerWidth;
        public double InnerHeight;
        public List<string> SourceHandles;
        public List<string> CopyHandles;
        public string LabelHandle;
        public bool MarkedRed;

        // V2 Source: src/autocut_layout_align_common.py:203-267 (oversized isolation)
        public PbOversizedItem()
        {
            Label = "";
            Reason = "";
            SourceHandles = new List<string>();
            CopyHandles = new List<string>();
            LabelHandle = "";
        }
    }

    public sealed class PbVerifyResult
    {
        public List<string> Problems;
        public List<string> DeformedHandles;
        public List<PbDeformedDetail> DeformedDetails;
        public int CheckedShapes;
        public int CheckedLabels;

        // V2 Source: src/autocut_layout_align_verify.py:570-577 (_verify_layout result)
        public PbVerifyResult()
        {
            Problems = new List<string>();
            DeformedHandles = new List<string>();
            DeformedDetails = new List<PbDeformedDetail>();
        }
    }

    public sealed class PbApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public bool Completed;
        public string LayoutLayer;
        public string FrameLayer;
        public string Message;
        public int BoardCount;
        public int ItemCount;
        public int SkippedCount;
        public int IsolatedShapes;
        public int IsolatedLabels;
        public int ExpectedInputContours;
        public int HealRounds;
        public List<string> CreatedHandles;
        public List<string> ShapeHandles;
        public List<string> LabelHandles;
        public List<string> BoardHandles;
        public List<string> BoardLabelHandles;
        public List<string> BoardFooterHandles;
        public List<string> DeformedHandles;
        public List<string> OversizedHandles;
        public List<string> Problems;
        public List<string> SkippedExceptions;
        public List<string> AutoHealed;
        public List<PbApplyItemResult> Items;
        public List<PbApplyBoardResult> Boards;
        public List<PbDeformedDetail> DeformedDetails;
        public List<PbOversizedItem> OversizedItems;
        public PbVerifyResult Verify;

        // V2 Source: src/autocut_layout_align.py:131-520 (run_once result summary)
        public PbApplyResult()
        {
            LayoutLayer = Defaults.LAYOUT_DEFAULT_LAYER;
            FrameLayer = Defaults.FRAME_DEFAULT_LAYER;
            Message = "";
            CreatedHandles = new List<string>();
            ShapeHandles = new List<string>();
            LabelHandles = new List<string>();
            BoardHandles = new List<string>();
            BoardLabelHandles = new List<string>();
            BoardFooterHandles = new List<string>();
            DeformedHandles = new List<string>();
            OversizedHandles = new List<string>();
            Problems = new List<string>();
            SkippedExceptions = new List<string>();
            AutoHealed = new List<string>();
            Items = new List<PbApplyItemResult>();
            Boards = new List<PbApplyBoardResult>();
            DeformedDetails = new List<PbDeformedDetail>();
            OversizedItems = new List<PbOversizedItem>();
        }

        // V2 Source: src/autocut_layout_align.py:131-520 (serializable PB report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["completed"] = Completed;
            root["layout_layer"] = LayoutLayer ?? "";
            root["frame_layer"] = FrameLayer ?? "";
            root["message"] = Message ?? "";
            root["board_count"] = BoardCount;
            root["item_count"] = ItemCount;
            root["skipped_count"] = SkippedCount;
            root["isolated_shapes"] = IsolatedShapes;
            root["isolated_labels"] = IsolatedLabels;
            root["expected_input_contours"] = ExpectedInputContours;
            root["heal_rounds"] = HealRounds;
            root["created_handles"] = ToStringObjects(CreatedHandles);
            root["shape_handles"] = ToStringObjects(ShapeHandles);
            root["label_handles"] = ToStringObjects(LabelHandles);
            root["board_handles"] = ToStringObjects(BoardHandles);
            root["board_label_handles"] = ToStringObjects(BoardLabelHandles);
            root["board_footer_handles"] = ToStringObjects(BoardFooterHandles);
            root["deformed_handles"] = ToStringObjects(DeformedHandles);
            root["oversized_handles"] = ToStringObjects(OversizedHandles);
            root["problems"] = ToStringObjects(Problems);
            root["skipped_exceptions"] = ToStringObjects(SkippedExceptions);
            root["auto_healed"] = ToStringObjects(AutoHealed);

            List<object> itemList = new List<object>();
            for (int i = 0; i < Items.Count; i++)
            {
                itemList.Add(ItemToDictionary(Items[i]));
            }
            root["items"] = itemList;

            List<object> boardList = new List<object>();
            for (int i = 0; i < Boards.Count; i++)
            {
                boardList.Add(BoardToDictionary(Boards[i]));
            }
            root["boards"] = boardList;

            List<object> deformedList = new List<object>();
            for (int i = 0; i < DeformedDetails.Count; i++)
            {
                deformedList.Add(DeformedToDictionary(DeformedDetails[i]));
            }
            root["deformed_details"] = deformedList;

            List<object> oversizedList = new List<object>();
            for (int i = 0; i < OversizedItems.Count; i++)
            {
                oversizedList.Add(OversizedToDictionary(OversizedItems[i]));
            }
            root["oversized_items"] = oversizedList;

            if (Verify != null)
            {
                Dictionary<string, object> v = new Dictionary<string, object>();
                v["problems"] = ToStringObjects(Verify.Problems);
                v["deformed_handles"] = ToStringObjects(Verify.DeformedHandles);
                v["checked_shapes"] = Verify.CheckedShapes;
                v["checked_labels"] = Verify.CheckedLabels;
                root["verify"] = v;
            }
            return root;
        }

        // V2 Source: src/autocut_layout_align.py:131-520 (serializable PB report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }

        // V2 Source: src/layout_cad.py:611-670
        private static Dictionary<string, object> ItemToDictionary(
            PbApplyItemResult item)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            if (item == null)
            {
                return row;
            }
            row["order"] = item.Order;
            row["plate"] = item.Plate;
            row["label"] = item.Label ?? "";
            row["source_handles"] = ToStringObjects(item.SourceHandles);
            row["copy_handles"] = ToStringObjects(item.CopyHandles);
            row["label_handle"] = item.LabelHandle ?? "";
            row["label_is_outline"] = item.LabelIsOutline;
            row["left"] = item.Left;
            row["bottom"] = item.Bottom;
            row["right"] = item.Right;
            row["top"] = item.Top;
            row["label_x"] = item.LabelX;
            row["label_y"] = item.LabelY;
            row["rotation_angle_deg"] = item.RotationAngleDeg;
            row["shape_dx"] = item.ShapeDx;
            row["shape_dy"] = item.ShapeDy;
            return row;
        }

        // V2 Source: src/layout_cad.py:637-661
        private static Dictionary<string, object> BoardToDictionary(
            PbApplyBoardResult board)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            if (board == null)
            {
                return row;
            }
            row["index"] = board.Index;
            row["left"] = board.Left;
            row["bottom"] = board.Bottom;
            row["right"] = board.Right;
            row["top"] = board.Top;
            row["inner_left"] = board.InnerLeft;
            row["inner_bottom"] = board.InnerBottom;
            row["inner_right"] = board.InnerRight;
            row["inner_top"] = board.InnerTop;
            row["frame_handle"] = board.FrameHandle ?? "";
            row["inner_frame_handle"] = board.InnerFrameHandle ?? "";
            row["label_handle"] = board.LabelHandle ?? "";
            row["footer_handles"] = ToStringObjects(board.FooterHandles);
            row["repeat_count"] = board.RepeatCount;
            row["fill"] = board.Fill;
            return row;
        }

        // V2 Source: src/autocut_layout_align_verify.py:216-223
        private static Dictionary<string, object> DeformedToDictionary(
            PbDeformedDetail detail)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            if (detail == null)
            {
                return row;
            }
            row["label"] = detail.Label ?? "";
            row["source_handle"] = detail.SourceHandle ?? "";
            row["copy_handle"] = detail.CopyHandle ?? "";
            row["detail"] = detail.Detail ?? "";
            return row;
        }

        // V2 Source: src/autocut_layout_align_common.py:203-267
        private static Dictionary<string, object> OversizedToDictionary(
            PbOversizedItem item)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            if (item == null)
            {
                return row;
            }
            row["label"] = item.Label ?? "";
            row["reason"] = item.Reason ?? "";
            row["width"] = item.Width;
            row["height"] = item.Height;
            row["inner_width"] = item.InnerWidth;
            row["inner_height"] = item.InnerHeight;
            row["source_handles"] = ToStringObjects(item.SourceHandles);
            row["copy_handles"] = ToStringObjects(item.CopyHandles);
            row["label_handle"] = item.LabelHandle ?? "";
            row["marked_red"] = item.MarkedRed;
            return row;
        }

        // V2 Source: src/autocut_layout_align.py:131-520
        private static List<object> ToStringObjects(IList<string> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int i = 0; i < values.Count; i++)
            {
                list.Add(values[i] ?? "");
            }
            return list;
        }
    }

    public sealed class PbLabelMove
    {
        public string Handle;
        public double TargetX;
        public double TargetTopY;
        public double Height;

        // V2 Source: src/layout_cad.py:854-942 (heal_labels_in_place moves)
        public PbLabelMove()
        {
            Handle = "";
        }
    }

    public sealed class PbMarkRedResult
    {
        public List<string> Handles;
        public List<string> Red;
        public List<string> Errors;

        // V2 Source: src/layout_cad.py:798-851 (mark_red)
        public PbMarkRedResult()
        {
            Handles = new List<string>();
            Red = new List<string>();
            Errors = new List<string>();
        }
    }

    public sealed class PbExecShape
    {
        public int Order;
        public string SourceHandle;
        public string CopyHandle;
        public BBox Box;

        // V2 Source: src/layout_cad.py:621-627 (parse_result C row)
        public PbExecShape()
        {
            SourceHandle = "";
            CopyHandle = "";
        }
    }

    public sealed class PbExecLabel
    {
        public int Order;
        public string SourceHandle;
        public string CopyHandle;
        public List<string> AllHandles;
        public double X;
        public double Y;

        // V2 Source: src/layout_cad.py:629-636 (parse_result L row)
        public PbExecLabel()
        {
            SourceHandle = "";
            CopyHandle = "";
            AllHandles = new List<string>();
        }
    }

    public sealed class PbExecBoard
    {
        public int Board;
        public double Left;
        public double Bottom;
        public double Right;
        public double Top;
        public string FrameHandle;
        public string InnerFrameHandle;
        public string LabelHandle;
        public List<string> LabelAllHandles;

        // V2 Source: src/layout_cad.py:637-652 (parse_result B/T rows)
        public PbExecBoard()
        {
            FrameHandle = "";
            InnerFrameHandle = "";
            LabelHandle = "";
            LabelAllHandles = new List<string>();
        }
    }

    public sealed class PbExecFooter
    {
        public int Board;
        public int Index;
        public string CopyHandle;
        public List<string> AllHandles;

        // V2 Source: src/layout_cad.py:653-658 (parse_result F row)
        public PbExecFooter()
        {
            CopyHandle = "";
            AllHandles = new List<string>();
        }
    }

    public sealed class PbExecRecord
    {
        public bool Ok;
        public int Count;
        public List<PbExecShape> Shapes;
        public List<PbExecLabel> Labels;
        public List<PbExecBoard> Boards;
        public List<PbExecFooter> BoardFooters;
        public List<string> CreatedHandles;
        public List<string> Errors;
        public List<string> Missing;

        // V2 Source: src/layout_cad.py:599-667 (parse_result)
        public PbExecRecord()
        {
            Shapes = new List<PbExecShape>();
            Labels = new List<PbExecLabel>();
            Boards = new List<PbExecBoard>();
            BoardFooters = new List<PbExecFooter>();
            CreatedHandles = new List<string>();
            Errors = new List<string>();
            Missing = new List<string>();
        }
    }
}
