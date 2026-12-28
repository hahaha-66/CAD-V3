using System;
using System.Collections.Generic;
using PureCS.Core.Align;

namespace PureCS.Core.Align
{
    public sealed class ScanTextPart2 : ScanText
    {
        public bool Synthetic;
    }
}

namespace PureCS.Core.Layout
{
    public sealed class LayoutOptionsPart2 : LayoutOptions
    {
        public bool AllowCopyFastReplicate;
    }

    public sealed class LayoutPiecePart2 : LayoutPiece
    {
        public bool PianExpanded;
        public string PianSourceLabel;
        public string PianSourceKey;
        public List<LayoutPiece> CompactVariants;
        public string GeomSignature;
        public PieceProfile GeomSignatureProfile;
        public bool ProfileKeyIsBBox;

        public LayoutPiece ShallowCopy()
        {
            return (LayoutPiece)MemberwiseClone();
        }
    }

    public sealed class BoardItemPart2 : BoardItem
    {
        public bool PianExpanded;
        public string PianSourceLabel;
        public string PianSourceKey;
        public List<LayoutPiece> CompactVariants;
        public string GeomSignature;
        public PieceProfile GeomSignatureProfile;
        public bool ProfileKeyIsBBox;
    }

    public sealed class BoardStatePart2 : BoardState
    {
        public int RepeatCount;
        public List<BoardFooterLine> FooterLineObjects;
    }

    public static class LayoutPart2
    {
        public static bool GetAllowCopyFastReplicate(
            LayoutOptions options)
        {
            LayoutOptionsPart2 typed = options as LayoutOptionsPart2;
            return typed != null && typed.AllowCopyFastReplicate;
        }

        public static void SetAllowCopyFastReplicate(
            LayoutOptions options,
            bool value)
        {
            LayoutOptionsPart2 typed = options as LayoutOptionsPart2;
            if (typed != null)
            {
                typed.AllowCopyFastReplicate = value;
            }
        }

        public static int GetRepeatCount(BoardState board)
        {
            BoardStatePart2 typed = board as BoardStatePart2;
            if (typed != null && typed.RepeatCount > 0)
            {
                return typed.RepeatCount;
            }
            return 1;
        }

        public static void SetRepeatCount(
            BoardState board,
            int value)
        {
            BoardStatePart2 typed = board as BoardStatePart2;
            if (typed != null)
            {
                typed.RepeatCount = value;
            }
        }

        public static List<BoardFooterLine> GetFooterLineObjects(
            BoardState board)
        {
            BoardStatePart2 typed = board as BoardStatePart2;
            return typed == null ? null : typed.FooterLineObjects;
        }

        public static void SetFooterLineObjects(
            BoardState board,
            List<BoardFooterLine> lines)
        {
            BoardStatePart2 typed = board as BoardStatePart2;
            if (typed != null)
            {
                typed.FooterLineObjects = lines;
            }
        }

        public static bool GetPianExpanded(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.PianExpanded;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item != null && item.PianExpanded;
        }

        public static void SetPianExpanded(
            LayoutPiece piece,
            bool value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.PianExpanded = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.PianExpanded = value;
            }
        }

        public static string GetPianSourceLabel(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.PianSourceLabel;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item == null ? null : item.PianSourceLabel;
        }

        public static void SetPianSourceLabel(
            LayoutPiece piece,
            string value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.PianSourceLabel = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.PianSourceLabel = value;
            }
        }

        public static string GetPianSourceKey(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.PianSourceKey;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item == null ? null : item.PianSourceKey;
        }

        public static void SetPianSourceKey(
            LayoutPiece piece,
            string value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.PianSourceKey = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.PianSourceKey = value;
            }
        }

        public static List<LayoutPiece> GetCompactVariants(
            LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.CompactVariants;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item == null ? null : item.CompactVariants;
        }

        public static void SetCompactVariants(
            LayoutPiece piece,
            List<LayoutPiece> value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.CompactVariants = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.CompactVariants = value;
            }
        }

        public static string GetGeomSignature(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.GeomSignature;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item == null ? null : item.GeomSignature;
        }

        public static void SetGeomSignature(
            LayoutPiece piece,
            string value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.GeomSignature = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.GeomSignature = value;
            }
        }

        public static PieceProfile GetGeomSignatureProfile(
            LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.GeomSignatureProfile;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item == null ? null : item.GeomSignatureProfile;
        }

        public static void SetGeomSignatureProfile(
            LayoutPiece piece,
            PieceProfile value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.GeomSignatureProfile = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.GeomSignatureProfile = value;
            }
        }

        public static bool GetProfileKeyIsBBox(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.ProfileKeyIsBBox;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            return item != null && item.ProfileKeyIsBBox;
        }

        public static void SetProfileKeyIsBBox(
            LayoutPiece piece,
            bool value)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                typed.ProfileKeyIsBBox = value;
                return;
            }
            BoardItemPart2 item = piece as BoardItemPart2;
            if (item != null)
            {
                item.ProfileKeyIsBBox = value;
            }
        }

        public static LayoutPiece ShallowCopyPiece(LayoutPiece piece)
        {
            LayoutPiecePart2 typed = piece as LayoutPiecePart2;
            if (typed != null)
            {
                return typed.ShallowCopy();
            }
            LayoutPiecePart2 copy = new LayoutPiecePart2();
            CopyPieceFields(piece, copy);
            copy.PianExpanded = GetPianExpanded(piece);
            copy.PianSourceLabel = GetPianSourceLabel(piece);
            copy.PianSourceKey = GetPianSourceKey(piece);
            copy.CompactVariants = GetCompactVariants(piece);
            copy.GeomSignature = GetGeomSignature(piece);
            copy.GeomSignatureProfile = GetGeomSignatureProfile(piece);
            copy.ProfileKeyIsBBox = GetProfileKeyIsBBox(piece);
            return copy;
        }

        public static void CopyPieceFields(
            LayoutPiece source,
            LayoutPiece target)
        {
            target.Group = source.Group;
            target.Label = source.Label;
            target.Members = source.Members;
            target.ComponentIndex = source.ComponentIndex;
            target.ComponentCount = source.ComponentCount;
            target.ComponentBox = source.ComponentBox;
            target.SourceLeft = source.SourceLeft;
            target.SourceTop = source.SourceTop;
            target.RotationPoint = source.RotationPoint;
            target.RotationAngle = source.RotationAngle;
            target.RotationAngleDeg = source.RotationAngleDeg;
            target.RotationReason = source.RotationReason;
            target.RotatedBBox = source.RotatedBBox;
            target.RotatedCenter = source.RotatedCenter;
            target.Width = source.Width;
            target.Height = source.Height;
            target.LabelWidth = source.LabelWidth;
            target.LabelHeight = source.LabelHeight;
            target.SlotWidth = source.SlotWidth;
            target.SlotHeight = source.SlotHeight;
            target.ArcBendBefore = source.ArcBendBefore;
            target.SelectedHandles = source.SelectedHandles;
            target.Profile = source.Profile;
            target.ProfileKey = source.ProfileKey;
            target.Plate = source.Plate;
            target.Row = source.Row;
            target.SlotBox = source.SlotBox;
            target.ShapeTarget = source.ShapeTarget;
            target.ShapeDx = source.ShapeDx;
            target.ShapeDy = source.ShapeDy;
            target.ProfileBase = source.ProfileBase;
            target.Order = source.Order;
            target.LabelBox = source.LabelBox;
            target.LabelInsidePiece = source.LabelInsidePiece;
            target.LabelRotation = source.LabelRotation;
            target.LabelTarget = source.LabelTarget;
            target.LabelTextHeight = source.LabelTextHeight;
        }
    }

    public sealed class LayoutRejection
    {
        public string Label;
        public string Reason;
        public List<string> Handles;
        public List<ScanContour> Members;
        public BBox ComponentBox;
        public Size2D Size;
        public Size2D InnerSize;
        public bool Oversized;
        public List<string> Details;

        public LayoutRejection()
        {
            Label = "";
            Reason = "";
            Handles = new List<string>();
            Members = new List<ScanContour>();
            Details = new List<string>();
        }
    }

    public sealed class RotationCheck
    {
        public double Angle;
        public string Reason;
        public BBox Box;
        public double Width;
        public double Height;
        public bool Fits;
        public double BendScore;

        public RotationCheck()
        {
            Reason = "";
        }
    }

    public sealed class FitRotationResult
    {
        public double? Angle;
        public string Reason;
        public BBox? Box;
        public double Width;
        public double Height;
        public double? LongAngle;
        public double BendScore;
        public List<RotationCheck> Checked;

        public FitRotationResult()
        {
            Reason = "";
            Checked = new List<RotationCheck>();
        }
    }

    public sealed class LabelMetrics
    {
        public double Height;
        public double Width;
        public double TextHeight;

        public LabelMetrics(double height, double width, double textHeight)
        {
            Height = height;
            Width = width;
            TextHeight = textHeight;
        }
    }

    public sealed class PianExpandResult
    {
        public List<LayoutPiece> Pieces;
        public List<string> ExpandedHandles;
        public bool AnyExpanded;

        public PianExpandResult()
        {
            Pieces = new List<LayoutPiece>();
            ExpandedHandles = new List<string>();
        }
    }

    public sealed class SpotScore : IComparable<SpotScore>
    {
        public double DeltaUsed;
        public double NewUsed;
        public double X;
        public double NegHeight;

        public SpotScore(
            double deltaUsed,
            double newUsed,
            double x,
            double negHeight)
        {
            DeltaUsed = deltaUsed;
            NewUsed = newUsed;
            X = x;
            NegHeight = negHeight;
        }

        public int CompareTo(SpotScore other)
        {
            if (other == null)
            {
                return 1;
            }
            int compare = DeltaUsed.CompareTo(other.DeltaUsed);
            if (compare != 0)
            {
                return compare;
            }
            compare = NewUsed.CompareTo(other.NewUsed);
            if (compare != 0)
            {
                return compare;
            }
            compare = X.CompareTo(other.X);
            if (compare != 0)
            {
                return compare;
            }
            return NegHeight.CompareTo(other.NegHeight);
        }
    }

    public sealed class BoardMergeEntry
    {
        public string Key;
        public BoardState Board;
        public int Count;
        public bool Mergeable;

        public BoardMergeEntry(
            string key,
            BoardState board,
            int count,
            bool mergeable)
        {
            Key = key;
            Board = board;
            Count = count;
            Mergeable = mergeable;
        }
    }

    public sealed class BoardMergeResult
    {
        public List<BoardState> Boards;
        public List<BoardItem> Items;

        public BoardMergeResult()
        {
            Boards = new List<BoardState>();
            Items = new List<BoardItem>();
        }
    }

    public sealed class PackBoardsResult
    {
        public List<BoardState> Boards;
        public List<BoardItem> Items;

        // V2 Source: src/core/layout/packing_strategy.py:699-706 (_pack_boards result)
        public PackBoardsResult()
        {
            Boards = new List<BoardState>();
            Items = new List<BoardItem>();
        }
    }

    public delegate void LayoutProgressCallback(string message);
}
