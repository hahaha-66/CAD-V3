using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public partial class ScanContour
    {
        public int? FrameLabelCount;
    }

    public partial class AlignOptions
    {
        public double MinArea = 1.0;
        public double MinContourSize = 20.0;
        public double MaxLabelGap = 3000.0;
        public double JoinTol = 10.0;
        public double FrameArea = 100000000.0;
        public object LayoutPianFeatures;
        public string CleanLayer;
        public List<string> HorizontalResultLayers = new List<string>();
        public KeyValueMap LabelFilter = new KeyValueMap();

        public double MarginX = 3000.0;
        public double? MarginY;
        public double? LabelHeight;
        public double? LabelGap;
        public double? RowGap;
        public double? LabelColGap;
        public double? DestX;
        public double? DestY;
        public double? OffsetX;
        public double? AlignBottomOffset;
        public double? AlignTopOffset;
        public double? AlignRightOffset;
        public double? AlignLeftOffset;
        public bool ExpandLabelQuantity = true;
        public int? MaxLabelQuantity;
        public object AlignQuantityUnits;
        public string AlignUnlabeledMode;
        public object AlignAutoLabelColor;
        public string AlignAutoLabelPrefix;
        public List<string> ExtraExistingLabels;
    }

    public partial class AlignGroup
    {
        public bool Unlabeled;
        public bool AutoLabel;
        public int? AutoLabelColor;
        public string AutoLabelLayer;
    }

    public partial class AlignLayoutItem
    {
        public double? LabelDx;
        public double? LabelDy;
        public double? Pitch;
    }

    public enum AlignLayoutKind
    {
        Horizontal,
        Vertical
    }

    public partial class AlignLayout
    {
        public double FinalBottom;
        public AlignLayoutKind Kind;
    }

    public class AlignShapeReason
    {
        public ScanContour Shape;
        public string Reason;
    }

    public class AlignTextReason
    {
        public ScanText Text;
        public string Reason;
    }

    public class UnlabeledOrderKey : IComparable<UnlabeledOrderKey>, IEquatable<UnlabeledOrderKey>
    {
        public double Left;
        public double NegTop;
        public string Handle;

        public UnlabeledOrderKey(double left, double negTop, string handle)
        {
            Left = left;
            NegTop = negTop;
            Handle = handle;
        }

        public int CompareTo(UnlabeledOrderKey other)
        {
            if (other == null)
            {
                return 1;
            }
            int compare = Left.CompareTo(other.Left);
            if (compare != 0)
            {
                return compare;
            }
            compare = NegTop.CompareTo(other.NegTop);
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(Handle, other.Handle);
        }

        public bool Equals(UnlabeledOrderKey other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as UnlabeledOrderKey);
        }

        public override int GetHashCode()
        {
            int hash = Left.GetHashCode();
            hash = hash * 397 ^ NegTop.GetHashCode();
            hash = hash * 397 ^ (Handle == null ? 0 : Handle.GetHashCode());
            return hash;
        }
    }

    internal static class AlignOrderKeys
    {
        internal static int Compare(object first, object second)
        {
            LabelOrderKey firstLabel = first as LabelOrderKey;
            LabelOrderKey secondLabel = second as LabelOrderKey;
            if (firstLabel != null && secondLabel != null)
            {
                return firstLabel.CompareTo(secondLabel);
            }
            UnlabeledOrderKey firstUnlabeled = first as UnlabeledOrderKey;
            UnlabeledOrderKey secondUnlabeled = second as UnlabeledOrderKey;
            if (firstUnlabeled != null && secondUnlabeled != null)
            {
                return firstUnlabeled.CompareTo(secondUnlabeled);
            }
            if (first == null && second == null)
            {
                return 0;
            }
            if (first == null)
            {
                return -1;
            }
            if (second == null)
            {
                return 1;
            }
            return firstLabel != null ? -1 : 1;
        }
    }
}
