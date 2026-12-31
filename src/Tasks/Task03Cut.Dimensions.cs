using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Core.Common;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        // V2 Source: src/autobh_lisp.py:576-604 (self-contained DIMDISASSOCIATE + DIMTMOVE=2 protection)
        private static void DisassociateVisibleDimensions(
            Database database,
            string cleanLayer,
            Bounds2D? scopeBounds,
            out int dimLocked,
            out int dimDisassoc)
        {
            DimAssocProtector.DisassociateVisibleDimensions(
                database,
                cleanLayer,
                "Task03Cut",
                false,
                scopeBounds,
                out dimLocked,
                out dimDisassoc);
        }
    }
}
