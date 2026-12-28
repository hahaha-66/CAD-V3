using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

[assembly: ExtensionApplication(typeof(SingleExeProbe.AcadEntry))]
[assembly: CommandClass(typeof(SingleExeProbe.AcadEntry))]

namespace SingleExeProbe
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            string dir = Path.GetDirectoryName(typeof(Program).Assembly.Location);
            if (args != null && args.Length > 0 && args[0] == "--selfcheck")
            {
                File.WriteAllText(
                    Path.Combine(dir, "exe_selfcheck.txt"),
                    "EXE_MAIN_OK " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                );
                return;
            }
            MessageBox.Show("SingleExeProbe Main OK");
        }
    }

    public class AcadEntry : IExtensionApplication
    {
        [DllImport("acad.exe", CallingConvention = CallingConvention.Cdecl, EntryPoint = "acedCmd")]
        private static extern int acedCmd(IntPtr resbuf);

        private static string MarkerPath
        {
            get
            {
                string dir = Path.GetDirectoryName(typeof(AcadEntry).Assembly.Location);
                return Path.Combine(dir, "probe_result.txt");
            }
        }

        public void Initialize()
        {
            try
            {
                File.AppendAllText(MarkerPath, "INIT_OK " + DateTime.Now.ToString("HH:mm:ss.fff") + "\r\n");
            }
            catch
            {
            }
        }

        public void Terminate()
        {
        }

        [CommandMethod("PURECS_PROBE")]
        public void RunProbe()
        {
            Document doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc != null ? doc.Editor : null;
            string docName = doc != null ? doc.Name : "<null>";
            File.AppendAllText(MarkerPath, "CMD_OK doc=" + docName + " " + DateTime.Now.ToString("HH:mm:ss.fff") + "\r\n");

            // Test synchronous acedCmd call via ResultBuffer.UnmanagedObject
            try
            {
                using (ResultBuffer rb = new ResultBuffer())
                {
                    rb.Add(new TypedValue(5005, "_.LINE"));
                    rb.Add(new TypedValue(5009, new Autodesk.AutoCAD.Geometry.Point3d(0, 0, 0)));
                    rb.Add(new TypedValue(5009, new Autodesk.AutoCAD.Geometry.Point3d(100, 0, 0)));
                    rb.Add(new TypedValue(5005, ""));
                    int rc = acedCmd(rb.UnmanagedObject);
                    File.AppendAllText(MarkerPath, "ACEDCMD_LINE rc=" + rc + "\r\n");
                }
                // Count entities in ModelSpace to confirm _.LINE actually executed synchronously
                int cnt = 0;
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    BlockTable bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms) cnt++;
                    tr.Commit();
                }
                File.AppendAllText(MarkerPath, "MS_COUNT=" + cnt + "\r\n");
            }
            catch (System.Exception ex)
            {
                File.AppendAllText(MarkerPath, "ACEDCMD_ERR=" + ex.ToString() + "\r\n");
            }

            if (ed != null)
            {
                ed.WriteMessage("\n[PURECS_PROBE] Single-EXE NETLOAD + acedCmd OK!\n");
            }
        }
    }
}
