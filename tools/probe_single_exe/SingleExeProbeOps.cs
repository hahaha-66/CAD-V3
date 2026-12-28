using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

[assembly: ExtensionApplication(typeof(SingleExeProbeOps.OpsEntry))]
[assembly: CommandClass(typeof(SingleExeProbeOps.OpsEntry))]

namespace SingleExeProbeOps
{
    public class OpsEntry : IExtensionApplication
    {
        [DllImport("acad.exe", CallingConvention = CallingConvention.Cdecl, EntryPoint = "acedCmd")]
        private static extern int acedCmd(IntPtr resbuf);

        private static string MarkerPath
        {
            get
            {
                string dir = Path.GetDirectoryName(typeof(OpsEntry).Assembly.Location);
                return Path.Combine(dir, "ops_result.txt");
            }
        }

        private static void Log(string text)
        {
            File.AppendAllText(MarkerPath, text + "\r\n");
        }

        private static ResultBuffer Rb(params TypedValue[] values)
        {
            ResultBuffer rb = new ResultBuffer();
            for (int i = 0; i < values.Length; i++)
            {
                rb.Add(values[i]);
            }
            return rb;
        }

        private static TypedValue Str(string value)
        {
            return new TypedValue(5005, value);
        }

        private static TypedValue Pt(double x, double y, double z)
        {
            return new TypedValue(5009, new Point3d(x, y, z));
        }

        public void Initialize()
        {
            try
            {
                File.AppendAllText(MarkerPath, "OPS_INIT_OK " + DateTime.Now.ToString("HH:mm:ss.fff") + "\r\n");
            }
            catch
            {
            }
        }

        public void Terminate()
        {
        }

        [CommandMethod("PURECS_OPS")]
        public void RunOps()
        {
            Document doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                return;
            }

            try
            {
                Log("OPS_START doc=" + doc.Name + " " + DateTime.Now.ToString("HH:mm:ss.fff"));

                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    BlockTable bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    Line line1 = new Line(new Point3d(1, 1, 0), new Point3d(2, 1, 0));
                    Line line2 = new Line(new Point3d(2, 1, 0), new Point3d(2, 2, 0));
                    ms.AppendEntity(line1);
                    tr.AddNewlyCreatedDBObject(line1, true);
                    ms.AppendEntity(line2);
                    tr.AddNewlyCreatedDBObject(line2, true);
                    tr.Commit();
                }
                Log("LINES_ADDED=2");

                using (ResultBuffer zoomRb = Rb(Str("_.ZOOM"), Str("_E")))
                {
                    int zoomRc = acedCmd(zoomRb.UnmanagedObject);
                    Log("ACEDCMD_ZOOM rc=" + zoomRc);
                }

                using (ResultBuffer peditRb = Rb(
                    Str("_.PEDIT"),
                    Str("_M"),
                    Str("_C"),
                    Pt(0, 0, 0),
                    Pt(3, 3, 0),
                    Str(""),
                    Str("_Y"),
                    Str("_J"),
                    Str("_C"),
                    Pt(0, 0, 0),
                    Pt(3, 3, 0),
                    Str("")
                ))
                {
                    int peditRc = acedCmd(peditRb.UnmanagedObject);
                    Log("ACEDCMD_PEDIT rc=" + peditRc);
                }

                Log("MS_TYPES_AFTER_PEDIT=" + ListModelSpaceTypes(doc));

                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    BlockTable bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    RotatedDimension dim = new RotatedDimension();
                    dim.XLine1Point = new Point3d(1, 3, 0);
                    dim.XLine2Point = new Point3d(2, 3, 0);
                    dim.DimLinePoint = new Point3d(1, 4, 0);
                    dim.Rotation = 0.0;
                    ms.AppendEntity(dim);
                    tr.AddNewlyCreatedDBObject(dim, true);
                    tr.Commit();
                }
                Log("DIMENSION_ADDED=1");

                using (ResultBuffer dimRb = Rb(
                    Str("_.DIMDISASSOCIATE"),
                    Str("_C"),
                    Pt(0.5, 2.5, 0),
                    Pt(2.5, 4.5, 0),
                    Str("")
                ))
                {
                    int dimRc = acedCmd(dimRb.UnmanagedObject);
                    Log("ACEDCMD_DIMDISASSOCIATE rc=" + dimRc);
                }

                Log("MS_TYPES_FINAL=" + ListModelSpaceTypes(doc));
            }
            catch (System.Exception ex)
            {
                Log("OPS_ERR=" + ex.ToString());
            }

            Editor ed = doc.Editor;
            if (ed != null)
            {
                ed.WriteMessage("\n[PURECS_OPS] done\n");
            }
        }

        private static string ListModelSpaceTypes(Document doc)
        {
            StringBuilder sb = new StringBuilder();
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                BlockTable bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId id in ms)
                {
                    if (count > 0)
                    {
                        sb.Append(",");
                    }
                    DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                    sb.Append(obj.GetType().Name);
                    count++;
                }
                tr.Commit();
            }
            return sb.ToString();
        }
    }
}
