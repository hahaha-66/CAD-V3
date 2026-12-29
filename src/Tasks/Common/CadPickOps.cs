using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    public delegate bool CadReferenceEntityReader(
        Transaction tr,
        LayerFilter layerFilter,
        Entity entity,
        ObjectId[] containers,
        out bool geomOk,
        out object payload);

    public sealed class CadPickReferenceOptions
    {
        public string CleanLayer;
        public IEnumerable<string> ExcludedLayers;
        public string InitialPrompt;
        public string SelectedPrompt;
        public string NoneBeforePickMessage;
        public string BlockedMessage;
        public string InvalidGeometryMessage;
        public string LogTag;

        public CadPickReferenceOptions()
        {
            InitialPrompt = "\n请点选一条参考切割线（直线或开放多段线），选完按【回车/空格】确认下一步（Esc 取消）: ";
            SelectedPrompt = "\n已选中参考切割线（继续点选可更换），按【回车/空格】确认进入框选区域（Esc 取消）: ";
            NoneBeforePickMessage = "尚未选择参考切割线，请先点选一条参考切割线（按 Esc 取消）。";
            BlockedMessage = "选中的对象位于锁定/关闭/隔离层或无法读取，请重新点选。";
            InvalidGeometryMessage = "选中的对象不是有效的参考切割线，请重新点选。";
            LogTag = "CadPickOps";
        }
    }

    public sealed class CadPickReferenceResult
    {
        public bool Success;
        public bool Canceled;
        public ObjectId ObjectId;
        public ObjectId[] Containers;
        public object Payload;
    }

    /// <summary>
    /// Shared interactive nested-entity pick loop for reference/cut lines
    /// consolidated from Task03Cut.Select and Task06Dimension.Part2.
    /// </summary>
    public static class CadPickOps
    {
        public static CadPickReferenceResult PickReferenceEntity(
            Editor editor,
            Database database,
            CadPickReferenceOptions options,
            CadReferenceEntityReader reader)
        {
            CadPickReferenceResult result = new CadPickReferenceResult();
            if (editor == null || database == null)
            {
                result.Canceled = true;
                return result;
            }

            CadPickReferenceOptions opts = options ?? new CadPickReferenceOptions();
            string logTag = string.IsNullOrEmpty(opts.LogTag)
                ? "CadPickOps"
                : opts.LogTag;
            string initialPrompt = string.IsNullOrEmpty(opts.InitialPrompt)
                ? "\n请点选一条参考切割线，选完按【回车/空格】确认下一步（Esc 取消）: "
                : opts.InitialPrompt;
            string selectedPrompt = string.IsNullOrEmpty(opts.SelectedPrompt)
                ? "\n已选中参考切割线（继续点选可更换），按【回车/空格】确认进入框选区域（Esc 取消）: "
                : opts.SelectedPrompt;
            string noneMsg = string.IsNullOrEmpty(opts.NoneBeforePickMessage)
                ? "尚未选择参考切割线，请先点选一条参考切割线（按 Esc 取消）。"
                : opts.NoneBeforePickMessage;
            string blockedMsg = string.IsNullOrEmpty(opts.BlockedMessage)
                ? "选中的对象位于锁定/关闭/隔离层或无法读取，请重新点选。"
                : opts.BlockedMessage;
            string invalidGeomMsg = string.IsNullOrEmpty(opts.InvalidGeometryMessage)
                ? "选中的对象不是有效的参考切割线，请重新点选。"
                : opts.InvalidGeometryMessage;

            bool hasPicked = false;
            ObjectId hlId = ObjectId.Null;
            try
            {
                while (true)
                {
                    CadSelectionGuard.ClearImpliedSelection(editor);
                    PromptNestedEntityOptions pneo = new PromptNestedEntityOptions(
                        hasPicked ? selectedPrompt : initialPrompt);
                    pneo.AllowNone = true;
                    PromptNestedEntityResult res = editor.GetNestedEntity(pneo);
                    if (res.Status == PromptStatus.Cancel)
                    {
                        result.Canceled = true;
                        result.Success = false;
                        return result;
                    }
                    if (res.Status == PromptStatus.None)
                    {
                        if (hasPicked)
                        {
                            break;
                        }
                        PluginLog.CadMessage(noneMsg);
                        continue;
                    }
                    if (res.Status != PromptStatus.OK ||
                        res.ObjectId.IsNull ||
                        res.ObjectId.IsErased)
                    {
                        continue;
                    }

                    ObjectId[] containers = res.GetContainers();
                    bool layerBlocked;
                    bool geomOk;
                    object payload;
                    ReadAndValidatePickedEntity(
                        database,
                        opts,
                        res.ObjectId,
                        containers,
                        reader,
                        out layerBlocked,
                        out geomOk,
                        out payload);

                    if (layerBlocked)
                    {
                        PluginLog.CadMessage(blockedMsg);
                        continue;
                    }
                    if (!geomOk)
                    {
                        PluginLog.CadMessage(invalidGeomMsg);
                        continue;
                    }

                    ObjectId nextHl = (containers != null && containers.Length > 0)
                        ? containers[containers.Length - 1]
                        : res.ObjectId;
                    if (!hlId.IsNull && hlId != nextHl)
                    {
                        SetHighlight(database, hlId, false, logTag);
                    }
                    hlId = nextHl;
                    SetHighlight(database, hlId, true, logTag);

                    result.ObjectId = res.ObjectId;
                    result.Containers = containers;
                    result.Payload = payload;
                    hasPicked = true;
                }
            }
            finally
            {
                if (!hlId.IsNull)
                {
                    SetHighlight(database, hlId, false, logTag);
                }
            }

            result.Success = hasPicked;
            return result;
        }

        private static void ReadAndValidatePickedEntity(
            Database database,
            CadPickReferenceOptions opts,
            ObjectId targetId,
            ObjectId[] containers,
            CadReferenceEntityReader reader,
            out bool layerBlocked,
            out bool geomOk,
            out object payload)
        {
            layerBlocked = false;
            geomOk = false;
            payload = null;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr,
                    database,
                    opts.CleanLayer,
                    opts.ExcludedLayers);
                Entity ent = tr.GetObject(targetId, OpenMode.ForRead) as Entity;
                if (ent == null || layerFilter.IsEntityBlocked(ent))
                {
                    layerBlocked = true;
                }
                else if (containers != null && containers.Length > 0)
                {
                    for (int ci = 0; ci < containers.Length; ci++)
                    {
                        ObjectId cid = containers[ci];
                        if (cid.IsNull || cid.IsErased)
                        {
                            continue;
                        }
                        Entity container = tr.GetObject(cid, OpenMode.ForRead) as Entity;
                        if (container != null && layerFilter.IsEntityBlocked(container))
                        {
                            layerBlocked = true;
                            break;
                        }
                    }
                }

                if (!layerBlocked && ent != null)
                {
                    if (reader != null)
                    {
                        if (!reader(tr, layerFilter, ent, containers, out geomOk, out payload))
                        {
                            layerBlocked = true;
                        }
                    }
                    else
                    {
                        geomOk = true;
                    }
                }
                tr.Commit();
            }
        }

        public static void SetHighlight(
            Database db,
            ObjectId id,
            bool on,
            string logTag)
        {
            if (db == null || id.IsNull || id.IsErased)
            {
                return;
            }
            string tag = string.IsNullOrEmpty(logTag) ? "CadPickOps" : logTag;
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity != null)
                    {
                        if (on)
                        {
                            entity.Highlight();
                        }
                        else
                        {
                            entity.Unhighlight();
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(tag + ": ref highlight failed: " + ex.Message);
            }
        }
    }
}
