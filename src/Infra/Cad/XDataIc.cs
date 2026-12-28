using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;

namespace PureCS.Infra.Cad
{
    public sealed class XDataIcInfo
    {
        public string Version;
        public string OriginalLayer;
        public int Aci;
        public int TrueColor;
        public string Timestamp;
        public string OriginalBlock;
    }

    /// <summary>
    /// CADPLUGIN_IC XData read/write helpers mirrored from V2 impurity cleanup.
    /// </summary>
    public static class XDataIc
    {
        public const string AppName = "CADPLUGIN_IC";

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:21-42 (ic:get-xdata-info)
        public static XDataIcInfo GetInfo(DBObject target)
        {
            if (target == null)
            {
                return null;
            }

            ResultBuffer buffer = target.GetXDataForApplication(AppName);
            if (buffer == null)
            {
                return null;
            }

            List<string> strings = new List<string>();
            int aci = -1;
            int trueColor = -1;
            try
            {
                foreach (TypedValue value in buffer.AsArray())
                {
                    if (value.TypeCode == 1000)
                    {
                        strings.Add(
                            value.Value == null
                                ? ""
                                : Convert.ToString(
                                    value.Value,
                                    CultureInfo.InvariantCulture));
                    }
                    else if (value.TypeCode == 1070 && value.Value != null)
                    {
                        aci = Convert.ToInt32(
                            value.Value,
                            CultureInfo.InvariantCulture);
                    }
                    else if (value.TypeCode == 1071 && value.Value != null)
                    {
                        trueColor = Convert.ToInt32(
                            value.Value,
                            CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CADPLUGIN_IC XData decode failed on handle " +
                    SafeHandle(target) + ": " + ex.Message);
                return null;
            }
            finally
            {
                buffer.Dispose();
            }

            if (strings.Count >= 2 &&
                string.Equals(strings[0], "V2", StringComparison.Ordinal))
            {
                XDataIcInfo info = new XDataIcInfo();
                info.Version = "V2";
                info.OriginalLayer = strings[1];
                info.Aci = aci;
                info.TrueColor = trueColor;
                info.Timestamp = strings.Count >= 3 ? strings[2] : "";
                info.OriginalBlock = strings.Count >= 4 ? strings[3] : "";
                return info;
            }

            if (strings.Count > 0 &&
                strings[0].StartsWith("V1|", StringComparison.Ordinal))
            {
                string[] parts = strings[0].Split('|');
                if (parts.Length >= 4)
                {
                    XDataIcInfo info = new XDataIcInfo();
                    info.Version = "V1";
                    info.OriginalLayer = parts[1];
                    info.Aci = Atoi(parts[2]);
                    info.TrueColor = Atoi(parts[3]);
                    info.Timestamp = "";
                    info.OriginalBlock = "";
                    return info;
                }
            }

            return null;
        }

        // V2 Source: src/cad_runtime.py:489-512 (lisp_ic_xdata_defun)
        public static bool IsIsolated(DBObject target)
        {
            if (target == null)
            {
                return false;
            }

            ResultBuffer buffer = target.GetXDataForApplication(AppName);
            if (buffer == null)
            {
                return false;
            }
            buffer.Dispose();
            return true;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:43-67 (ic:attach-xdata)
        public static bool Attach(
            Transaction transaction,
            Database database,
            DBObject target,
            string timestamp)
        {
            if (transaction == null)
            {
                throw new ArgumentNullException("transaction");
            }
            if (database == null)
            {
                throw new ArgumentNullException("database");
            }
            if (target == null)
            {
                throw new ArgumentNullException("target");
            }
            if (GetInfo(target) != null)
            {
                return false;
            }

            Entity entity = target as Entity;
            string originalLayer =
                entity == null ? "0" : (entity.Layer ?? "0");
            int originalAci = -1;
            int originalTrueColor = -1;
            string originalBlock = "";

            if (entity != null)
            {
                originalAci = entity.ColorIndex;
                EntityColor entityColor = entity.EntityColor;
                if (entityColor.IsByColor)
                {
                    originalTrueColor = entityColor.TrueColor & 0xFFFFFF;
                }
                else
                {
                    originalTrueColor = -1;
                }

                BlockReference block = entity as BlockReference;
                if (block != null)
                {
                    try
                    {
                        ObjectId blockId = block.BlockTableRecord;
                        if (!blockId.IsNull && !blockId.IsErased)
                        {
                            BlockTableRecord blockRecord =
                                (BlockTableRecord)transaction.GetObject(
                                    blockId,
                                    OpenMode.ForRead);
                            originalBlock = blockRecord.Name ?? "";
                        }
                    }
                    catch (Exception blockError)
                    {
                        PluginLog.Warn(
                            "Unable to inspect block reference '" +
                            SafeHandle(target) + "': " +
                            blockError.Message);
                    }
                }
            }

            EnsureAppRegistered(transaction, database);

            List<TypedValue> entries = new List<TypedValue>();
            ResultBuffer oldBuffer = target.XData;
            if (oldBuffer != null)
            {
                try
                {
                    TypedValue[] oldValues = oldBuffer.AsArray();
                    bool skippingOurs = false;
                    for (int index = 0; index < oldValues.Length; index++)
                    {
                        TypedValue value = oldValues[index];
                        if (value.TypeCode == 1001)
                        {
                            string appName = value.Value == null
                                ? ""
                                : Convert.ToString(
                                    value.Value,
                                    CultureInfo.InvariantCulture);
                            skippingOurs = string.Equals(
                                appName,
                                AppName,
                                StringComparison.OrdinalIgnoreCase);
                        }
                        if (!skippingOurs)
                        {
                            entries.Add(value);
                        }
                    }
                }
                finally
                {
                    oldBuffer.Dispose();
                }
            }

            entries.Add(new TypedValue(1001, AppName));
            entries.Add(new TypedValue(1000, "V2"));
            entries.Add(new TypedValue(1000, originalLayer));
            entries.Add(new TypedValue(1070, (short)originalAci));
            entries.Add(new TypedValue(1071, originalTrueColor));
            entries.Add(new TypedValue(1000, timestamp ?? ""));
            if (!string.IsNullOrEmpty(originalBlock))
            {
                entries.Add(new TypedValue(1000, originalBlock));
            }

            target.XData = new ResultBuffer(entries.ToArray());
            return true;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:12-13 (_XDATA_HELPERS_LISP)
        private static void EnsureAppRegistered(
            Transaction transaction,
            Database database)
        {
            RegAppTable table = (RegAppTable)transaction.GetObject(
                database.RegAppTableId,
                OpenMode.ForRead);
            if (!table.Has(AppName))
            {
                table.UpgradeOpen();
                RegAppTableRecord record = new RegAppTableRecord();
                record.Name = AppName;
                table.Add(record);
                transaction.AddNewlyCreatedDBObject(record, true);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:41 (ic:get-xdata-info)
        private static int Atoi(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return 0;
            }
            int parsed;
            if (int.TryParse(
                value.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out parsed))
            {
                return parsed;
            }
            return 0;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:21-42 (ic:get-xdata-info)
        private static string SafeHandle(DBObject target)
        {
            try
            {
                return target.Handle.ToString();
            }
            catch (Exception ex)
            {
                return "<unknown:" + ex.Message + ">";
            }
        }
    }
}
