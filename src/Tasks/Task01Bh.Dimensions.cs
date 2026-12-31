using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Core.Common;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public static partial class Task01Bh
    {
        // V2 Source: src/autobh_lisp.py:576-604 (bh:protect-assoc-dims)
        private static void DisassociateVisibleDimensions(
            Document document,
            Database database,
            string cleanLayer,
            Bounds2D? scopeBounds,
            out int dimLocked,
            out int dimDisassoc)
        {
            DimAssocProtector.DisassociateVisibleDimensions(
                database,
                cleanLayer,
                "Task01Bh",
                true,
                scopeBounds,
                out dimLocked,
                out dimDisassoc);
        }
    }
}
