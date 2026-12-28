using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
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
            out int dimLocked,
            out int dimDisassoc)
        {
            DimAssocProtector.DisassociateVisibleDimensions(
                database,
                cleanLayer,
                "Task01Bh",
                true,
                out dimLocked,
                out dimDisassoc);
        }
    }
}
