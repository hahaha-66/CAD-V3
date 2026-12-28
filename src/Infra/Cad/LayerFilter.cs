using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;

namespace PureCS.Infra.Cad
{
    public sealed class LayerInfo
    {
        public bool Blocked;
        public int Aci;
        public int TrueColor;
    }

    /// <summary>
    /// Mirrors V2 excluded_layers/is_excluded_layer and CAD 2007 layer
    /// ON/THAWED/UNLOCKED checks. Every task skips off, frozen, locked,
    /// clean-isolation and CADPLUGIN_IC isolated layers/entities.
    /// </summary>
    public sealed class LayerFilter
    {
        public const string DefaultCleanLayer =
            Defaults.CLEAN_DEFAULT_LAYER;

        private readonly Transaction _transaction;
        private readonly LayerTable _layerTable;
        private readonly List<string> _excluded;
        private readonly Dictionary<string, LayerInfo> _cache =
            new Dictionary<string, LayerInfo>(
                StringComparer.OrdinalIgnoreCase);

        // V2 Source: src/cad_runtime.py:373-405 (excluded_layers)
        public LayerFilter(
            Transaction transaction,
            Database database,
            string cleanLayer,
            IEnumerable<string> extraLayers)
        {
            if (transaction == null)
            {
                throw new ArgumentNullException("transaction");
            }
            if (database == null)
            {
                throw new ArgumentNullException("database");
            }

            _transaction = transaction;
            _layerTable = (LayerTable)transaction.GetObject(
                database.LayerTableId,
                OpenMode.ForRead);
            _excluded = ExcludedLayers(cleanLayer, extraLayers);
        }

        // V2 Source: src/cad_runtime.py:373-394 (excluded_layers)
        public static List<string> ExcludedLayers(
            string cleanLayer,
            IEnumerable<string> extraLayers)
        {
            List<string> result = new List<string>();
            string clean = NormalizeUpper(cleanLayer);
            if (clean.Length == 0)
            {
                clean = NormalizeUpper(DefaultCleanLayer);
            }
            if (clean.Length > 0)
            {
                result.Add(clean);
            }
            if (extraLayers != null)
            {
                foreach (string layer in extraLayers)
                {
                    string normalized = NormalizeUpper(layer);
                    if (normalized.Length > 0 &&
                        !result.Contains(normalized))
                    {
                        result.Add(normalized);
                    }
                }
            }
            return result;
        }

        // V2 Source: src/cad_runtime.py:397-405 (is_excluded_layer)
        public static bool IsExcludedLayer(
            string layerName,
            string cleanLayer,
            IEnumerable<string> extraLayers)
        {
            string normalized = NormalizeUpper(layerName);
            if (normalized.Length == 0)
            {
                return false;
            }
            return ExcludedLayers(cleanLayer, extraLayers).Contains(
                normalized);
        }

        // Escape AutoCAD wcmatch special characters with backtick.
        public static string EscapeWcmatchLayer(string layerName)
        {
            if (string.IsNullOrEmpty(layerName))
            {
                return "";
            }
            StringBuilder sb = new StringBuilder(layerName.Length + 8);
            for (int i = 0; i < layerName.Length; i++)
            {
                char ch = layerName[i];
                if (ch == '`' || ch == '#' || ch == '@' || ch == '.' ||
                    ch == '*' || ch == '?' || ch == '~' || ch == '[' ||
                    ch == ']' || ch == ',')
                {
                    sb.Append('`');
                }
                sb.Append(ch);
            }
            return sb.ToString();
        }

        public static SelectionFilter CreateExcludeSelectionFilter(
            string cleanLayer)
        {
            return CreateExcludeSelectionFilter(cleanLayer, null);
        }

        public static SelectionFilter CreateExcludeSelectionFilter(
            string cleanLayer,
            IList<string> extraExcluded)
        {
            List<string> excluded = ExcludedLayers(cleanLayer, extraExcluded);
            if (excluded.Count == 0)
            {
                return null;
            }
            StringBuilder csv = new StringBuilder();
            for (int i = 0; i < excluded.Count; i++)
            {
                if (i > 0)
                {
                    csv.Append(',');
                }
                csv.Append(EscapeWcmatchLayer(excluded[i]));
            }
            TypedValue[] values = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<NOT"),
                new TypedValue((int)DxfCode.LayerName, csv.ToString()),
                new TypedValue((int)DxfCode.Operator, "NOT>")
            };
            return new SelectionFilter(values);
        }

        // V2 Source: src/autobh_lisp.py:107-123 (bh:layer-info)
        public LayerInfo GetLayerInfo(string layerName)
        {
            string lookup = (layerName ?? "").Trim();
            string normalized = lookup.ToUpperInvariant();
            if (normalized.Length == 0)
            {
                return CreateInfo(false, 7, 0);
            }

            LayerInfo cached;
            if (_cache.TryGetValue(normalized, out cached))
            {
                return cached;
            }

            bool blocked = _excluded.Contains(normalized);
            int aci = 7;
            int trueColor = 0;
            try
            {
                if (_layerTable != null && _layerTable.Has(lookup))
                {
                    ObjectId recordId = _layerTable[lookup];
                    LayerTableRecord record =
                        (LayerTableRecord)_transaction.GetObject(
                            recordId,
                            OpenMode.ForRead);
                    blocked = blocked ||
                        record.IsLocked ||
                        record.IsFrozen ||
                        record.IsOff;
                    int colorIndex = record.Color.ColorIndex;
                    aci = colorIndex != 0
                        ? Math.Abs(colorIndex)
                        : 7;
                    EntityColor layerColor = record.EntityColor;
                    if (layerColor.IsByColor)
                    {
                        trueColor = layerColor.TrueColor & 0xFFFFFF;
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Unable to inspect layer '" + lookup +
                    "': " + ex.Message);
            }

            LayerInfo info = CreateInfo(blocked, aci, trueColor);
            _cache[normalized] = info;
            return info;
        }

        // V2 Source: src/autobh_lisp.py:530-542 (bh:layer-blocked)
        public bool IsLayerBlocked(string layerName)
        {
            return GetLayerInfo(layerName).Blocked;
        }

        // V2 Source: src/autobh_lisp.py:142 (BH_SCAN_LSP)
        public bool IsEntityBlocked(Entity entity)
        {
            if (entity == null)
            {
                return true;
            }
            return IsLayerBlocked(entity.Layer) ||
                XDataIc.IsIsolated(entity);
        }

        // V2 Source: src/cad_runtime.py:399-405 (is_excluded_layer)
        private static string NormalizeUpper(string value)
        {
            return (value ?? "").Trim().ToUpperInvariant();
        }

        // V2 Source: src/autobh_lisp.py:107-123 (bh:layer-info)
        private static LayerInfo CreateInfo(
            bool blocked,
            int aci,
            int trueColor)
        {
            LayerInfo info = new LayerInfo();
            info.Blocked = blocked;
            info.Aci = aci;
            info.TrueColor = trueColor;
            return info;
        }
    }
}
