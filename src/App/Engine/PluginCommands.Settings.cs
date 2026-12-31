using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Common;
using PureCS.Core.Dimension;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks;

namespace PureCS.App.Engine
{
    public static partial class PluginCommands
    {
        private static string GetSettingsFilePath()
        {
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData))
            {
                localAppData = Path.GetTempPath();
            }
            return Path.Combine(
                Path.Combine(localAppData, "AutoCutCADPlugin"),
                "settings.json");
        }

        private static Dictionary<string, object> LoadGuiSettingsSafe()
        {
            Dictionary<string, object> merged = SettingsSchema.DefaultGuiSettings();
            string path = GetSettingsFilePath();
            string backupPath = AtomicJson.ResolveBackupPath(path, null);
            if (!File.Exists(path) && (string.IsNullOrEmpty(backupPath) || !File.Exists(backupPath)))
            {
                PluginLog.Info(
                    "PluginCommands.Settings: settings.json not found, using defaults: " +
                    path);
                return merged;
            }
            try
            {
                List<string> warnings = new List<string>();
                Dictionary<string, object> loaded = AtomicJson.LoadJsonWithBackup(
                    path, backupPath, warnings, true, true);
                for (int i = 0; i < warnings.Count; i++)
                {
                    PluginLog.Warn("PluginCommands.Settings: " + warnings[i].Trim());
                }
                if (loaded != null)
                {
                    foreach (KeyValuePair<string, object> kv in loaded)
                    {
                        if (kv.Value != null)
                        {
                            merged[kv.Key] = kv.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: failed to read settings.json, using defaults: " +
                    ex.Message);
            }
            return merged;
        }

        private static TaskLayerConfig BuildTaskLayerConfig(
            Dictionary<string, object> s)
        {
            TaskLayerConfig cfg = new TaskLayerConfig();
            cfg.CleanLayer = GetSettingLayer(s, "clean_layer", Defaults.CLEAN_DEFAULT_LAYER);
            cfg.CleanOutputLayer = GetSettingLayer(s, "clean_output_layer", Defaults.CLEAN_OUTPUT_DEFAULT_LAYER);
            cfg.InsetLayer = GetSettingLayer(s, "inset_layer", Defaults.INSET_DEFAULT_LAYER);
            cfg.CutLayer = GetSettingLayer(s, "cut_layer", Defaults.CUT_DEFAULT_LAYER);
            cfg.AlignLayer = GetSettingLayer(s, "align_layer", Defaults.ALIGN_DEFAULT_LAYER);
            cfg.LayoutLayer = GetSettingLayer(s, "layout_layer", Defaults.LAYOUT_DEFAULT_LAYER);
            cfg.FrameLayer = GetSettingLayer(s, "frame_layer", Defaults.FRAME_DEFAULT_LAYER);
            cfg.DimensionLayer = GetSettingLayer(s, "dimension_layer", Defaults.DIMENSION_DEFAULT_LAYER);
            return cfg;
        }

        private static BhRunOptions BuildBhInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            BhRunOptions options = new BhRunOptions();
            options.ClosedColor = GetSettingColor(
                s,
                "bh_closed_color",
                SettingsSchema.BH_COLOR_BY_LABEL,
                0,
                255,
                Defaults.BH_DEFAULT_COLOR);
            options.CleanLayer = cfg.CleanLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "BH", cfg, options.ExcludedLayers);
            return options;
        }

        private static NsRunOptions BuildNsInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            NsRunOptions options = new NsRunOptions();
            options.Interactive = true;
            options.Scope = SettingsSchema.INSET_SCOPE_SELECTED;
            options.InsetMm = GetSettingInsetMm(s, "inset_dist", 3.0);
            options.ToColor = GetSettingColor(
                s,
                "inset_color",
                SettingsSchema.DIMENSION_COLOR_BY_LABEL,
                1,
                255,
                Defaults.INSET_DEFAULT_COLOR);
            options.InsetLayer = cfg.InsetLayer;
            options.CleanLayer = cfg.CleanLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "NS", cfg, options.ExcludedLayers);
            return options;
        }

        private static QgRunOptions BuildQgInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            QgRunOptions options = new QgRunOptions();
            options.Interactive = true;
            options.OverMm = GetSettingCutOverMm(s, "cut_over_mm", 3.0);
            options.CutLayer = cfg.CutLayer;
            options.CleanLayer = cfg.CleanLayer;
            options.DeleteSource = true;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "QG", cfg, options.ExcludedLayers);
            return options;
        }

        private static DqRunOptions BuildDqInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            DqRunOptions options = new DqRunOptions();
            options.Interactive = true;
            options.AlignLayer = cfg.AlignLayer;
            options.CleanLayer = cfg.CleanLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "DQ", cfg, options.ExcludedLayers);

            AlignOptions alignOpts = new AlignOptions();
            alignOpts.AlignLayer = options.AlignLayer;
            alignOpts.CleanLayer = options.CleanLayer;
            try
            {
                Dictionary<string, object> normAlign = SettingsSchema.NormalizeAlignOptions(s);
                alignOpts.AlignTopOffset = Convert.ToDouble(
                    normAlign["align_top_offset"], CultureInfo.InvariantCulture);
                alignOpts.AlignBottomOffset = Convert.ToDouble(
                    normAlign["align_bottom_offset"], CultureInfo.InvariantCulture);
                alignOpts.AlignLeftOffset = Convert.ToDouble(
                    normAlign["align_left_offset"], CultureInfo.InvariantCulture);
                alignOpts.AlignRightOffset = Convert.ToDouble(
                    normAlign["align_right_offset"], CultureInfo.InvariantCulture);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid align options, using defaults: " +
                    ex.Message);
                alignOpts.AlignTopOffset = 0.0;
                alignOpts.AlignBottomOffset = 1500.0;
                alignOpts.AlignLeftOffset = 0.0;
                alignOpts.AlignRightOffset = 0.0;
            }
            alignOpts.AlignUnlabeledMode = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetSettingRaw(s, "align_unlabeled_mode"));
            alignOpts.AlignAutoLabelColor = GetSettingColor(
                s,
                "align_auto_label_color",
                SettingsSchema.ALIGN_AUTO_LABEL_COLOR_BY_LABEL,
                1,
                255,
                Defaults.ALIGN_AUTO_LABEL_DEFAULT_COLOR);
            alignOpts.AlignAutoLabelPrefix = SettingsSchema.NormalizeAlignAutoLabelPrefix(
                GetSettingRaw(s, "align_auto_label_prefix"));
            alignOpts.ExpandLabelQuantity = GetSettingBool(s, "align_expand_quantity", false);
            alignOpts.AlignQuantityUnits = SettingsSchema.NormalizeAlignQuantityUnits(
                GetSettingRaw(s, "align_quantity_units"));
            alignOpts.LayoutPianFeatures = ParseFeatureTokenList(
                GetSettingRaw(s, "layout_pian_features"));
            options.AlignOptions = alignOpts;
            return options;
        }

        private static PbRunOptions BuildPbInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            PbRunOptions options = new PbRunOptions();
            options.Interactive = true;
            options.PromptOversizedInteractive = true;
            options.CleanLayer = cfg.CleanLayer;
            options.AlignLayer = cfg.AlignLayer;
            options.LayoutLayer = cfg.LayoutLayer;
            options.FrameLayer = cfg.FrameLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "PB", cfg, options.ExcludedLayers);
            options.PackMode = SettingsSchema.NormalizeLayoutPackMode(
                GetSettingRaw(s, "layout_pack_mode"));
            options.BoardW = GetSettingDouble(s, "board_w", OptionsAndPieces.BOARD_W);
            options.BoardH = GetSettingDouble(s, "board_h", OptionsAndPieces.BOARD_H);
            options.LeftMargin = GetSettingDouble(s, "left_margin", OptionsAndPieces.LEFT_MARGIN);
            options.RightMargin = GetSettingDouble(s, "right_margin", OptionsAndPieces.RIGHT_MARGIN);
            options.TopMargin = GetSettingDouble(s, "top_margin", OptionsAndPieces.TOP_MARGIN);
            options.BottomMargin = GetSettingDouble(s, "bottom_margin", OptionsAndPieces.BOTTOM_MARGIN);
            options.PieceGap = GetSettingDouble(s, "piece_gap", OptionsAndPieces.PIECE_GAP);
            options.LabelGap = GetSettingDouble(s, "label_gap", OptionsAndPieces.LABEL_GAP);
            options.LabelColGap = GetSettingDouble(s, "label_col_gap", OptionsAndPieces.LABEL_COL_GAP);
            options.LabelRowGap = GetSettingDouble(s, "label_row_gap", OptionsAndPieces.LABEL_ROW_GAP);
            options.BoardGap = GetSettingDouble(s, "board_gap", OptionsAndPieces.BOARD_GAP);
            options.BoardOffsetX = GetSettingDouble(s, "board_offset_x", OptionsAndPieces.BOARD_OFFSET_X);
            options.Customer = SettingsSchema.NormalizeLayoutMetaValue(
                GetSettingRaw(s, "layout_customer"));
            options.Material = SettingsSchema.NormalizeLayoutMetaValue(
                GetSettingRaw(s, "layout_material"));
            options.Quantity = SettingsSchema.NormalizeLayoutMetaValue(
                GetSettingRaw(s, "layout_quantity"));
            options.LayoutPianFeatures = ParseFeatureTokenList(
                GetSettingRaw(s, "layout_pian_features"));
            return options;
        }

        private static BzRunOptions BuildBzInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            BzRunOptions options = new BzRunOptions();
            options.Interactive = true;
            options.Mode = SettingsSchema.NormalizeDimensionMode(
                GetSettingRaw(s, "dimension_mode"));
            options.CleanLayer = cfg.CleanLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "BZ", cfg, options.ExcludedLayers);

            DimensionOptions dimOpts = new DimensionOptions();
            try
            {
                Dictionary<string, object> normDim = SettingsSchema.NormalizeDimensionOptions(
                    GetSettingRaw(s, "dimension_color"),
                    GetSettingRaw(s, "dimension_text_height"),
                    GetSettingRaw(s, "dimension_mode"),
                    GetSettingRaw(s, "dimension_decimals"),
                    GetSettingRaw(s, "dimension_offset"));
                options.Mode = Convert.ToString(normDim["mode"], CultureInfo.InvariantCulture);
                dimOpts.Color = Convert.ToInt32(normDim["color"], CultureInfo.InvariantCulture);
                dimOpts.TextHeight = Convert.ToDouble(normDim["text_height"], CultureInfo.InvariantCulture);
                dimOpts.Decimals = Convert.ToInt32(normDim["decimals"], CultureInfo.InvariantCulture);
                dimOpts.Offset = Convert.ToDouble(normDim["offset"], CultureInfo.InvariantCulture);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid dimension options, falling back per field: " +
                    ex.Message);
                options.Mode = SettingsSchema.NormalizeDimensionMode(
                    GetSettingRaw(s, "dimension_mode"));
                dimOpts.Color = GetSettingColor(
                    s,
                    "dimension_color",
                    SettingsSchema.DIMENSION_COLOR_BY_LABEL,
                    1,
                    255,
                    Defaults.DIMENSION_DEFAULT_COLOR);
                double th = GetSettingDouble(s, "dimension_text_height", 100.0);
                if (th < SettingsSchema.DIMENSION_TEXT_HEIGHT_MIN ||
                    th > SettingsSchema.DIMENSION_TEXT_HEIGHT_MAX)
                {
                    PluginLog.Warn(
                        "PluginCommands.Settings: dimension_text_height out of range, using default 100.0.");
                    th = 100.0;
                }
                dimOpts.TextHeight = th;
                dimOpts.Decimals = GetSettingDimensionDecimals(s, "dimension_decimals", 0);
                dimOpts.Offset = GetSettingDimensionOffsetMm(s, "dimension_offset", 10.0);
            }
            dimOpts.DimensionLayer = GetSettingLayer(
                s, "dimension_layer", Defaults.DIMENSION_DEFAULT_LAYER);
            options.DimensionOptions = dimOpts;
            return options;
        }

        private static QcRunOptions BuildQcInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            QcRunOptions options = new QcRunOptions();
            options.Interactive = true;
            options.RemoveSubsumed = true;
            options.OverlapConfirm = GetSettingBool(s, "overlap_confirm", true);
            options.CleanLayer = cfg.CleanLayer;
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "QC", cfg, options.ExcludedLayers);
            return options;
        }

        private static JtRunOptions BuildJtInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            TaskLayerConfig cfg = BuildTaskLayerConfig(s);
            JtRunOptions options = new JtRunOptions();
            options.Interactive = true;
            options.ManualKeep = true;
            options.Mode = SettingsSchema.NormalizeCleanMode(
                GetSettingRaw(s, "clean_mode"));
            options.Scope = SettingsSchema.NormalizeCleanScope(
                GetSettingRaw(s, "clean_scope"));
            options.CleanLayer = cfg.CleanLayer;
            options.UseCleanOutputLayer = GetSettingBool(s, "use_clean_output_layer", false);
            options.CleanOutputLayer = cfg.CleanOutputLayer;
            options.CleanColor = GetSettingColor(
                s,
                "clean_color",
                SettingsSchema.CLEAN_COLOR_BY_LABEL,
                1,
                255,
                Defaults.CLEAN_DEFAULT_COLOR);
            options.PromptDelete = SettingsSchema.NormalizeCleanPromptDelete(
                GetSettingRaw(s, "clean_prompt_delete"));
            options.ExcludedLayers = TaskBatchIsolation.BuildCrossTaskExcludedLayers(
                "JT", cfg, options.ExcludedLayers);
            return options;
        }

        private static JthRunOptions BuildJthInteractiveOptions()
        {
            Dictionary<string, object> s = LoadGuiSettingsSafe();
            JthRunOptions options = new JthRunOptions();
            options.Interactive = true;
            options.CleanLayer = GetSettingLayer(
                s, "clean_layer", Defaults.CLEAN_DEFAULT_LAYER);
            return options;
        }

        private static object GetSettingRaw(Dictionary<string, object> dict, string key)
        {
            if (dict == null || key == null)
            {
                return null;
            }
            object val;
            if (dict.TryGetValue(key, out val))
            {
                return val;
            }
            return null;
        }

        private static string GetSettingLayer(
            Dictionary<string, object> dict,
            string key,
            string defaultLayer)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return defaultLayer;
            }
            try
            {
                return SettingsSchema.NormalizeLayerName(raw, defaultLayer, key);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid layer setting '" + key +
                    "', using default '" + defaultLayer + "': " + ex.Message);
                return defaultLayer;
            }
        }

        private static double GetSettingDouble(
            Dictionary<string, object> dict,
            string key,
            double fallback)
        {
            double value;
            if (TryGetDouble(dict, key, out value))
            {
                return value;
            }
            return fallback;
        }

        private static bool GetSettingBool(
            Dictionary<string, object> dict,
            string key,
            bool fallback)
        {
            bool value;
            if (TryGetBool(dict, key, out value))
            {
                return value;
            }
            return fallback;
        }

        private static double GetSettingInsetMm(
            Dictionary<string, object> dict,
            string key,
            double fallback)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return fallback;
            }
            try
            {
                return SettingsSchema.NormalizeInsetMm(raw);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid inset_dist, using default: " +
                    ex.Message);
                return fallback;
            }
        }

        private static double GetSettingCutOverMm(
            Dictionary<string, object> dict,
            string key,
            double fallback)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return fallback;
            }
            try
            {
                return SettingsSchema.NormalizeCutOverMm(raw);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid cut_over_mm, using default: " +
                    ex.Message);
                return fallback;
            }
        }

        private static int GetSettingDimensionDecimals(
            Dictionary<string, object> dict,
            string key,
            int fallback)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return fallback;
            }
            try
            {
                return SettingsSchema.NormalizeDimensionDecimals(raw);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid dimension_decimals, using default: " +
                    ex.Message);
                return fallback;
            }
        }

        private static double GetSettingDimensionOffsetMm(
            Dictionary<string, object> dict,
            string key,
            double fallback)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return fallback;
            }
            try
            {
                return SettingsSchema.NormalizeDimensionOffsetMm(raw);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn(
                    "PluginCommands.Settings: invalid dimension_offset, using default: " +
                    ex.Message);
                return fallback;
            }
        }

        private static int GetSettingColor(
            Dictionary<string, object> dict,
            string key,
            Dictionary<string, int> labelMap,
            int minValue,
            int maxValue,
            int fallback)
        {
            object raw = GetSettingRaw(dict, key);
            if (raw == null)
            {
                return fallback;
            }
            string text = Convert.ToString(raw, CultureInfo.InvariantCulture);
            if (text != null)
            {
                string trimmed = text.Trim();
                int mapped;
                if (labelMap != null && labelMap.TryGetValue(trimmed, out mapped))
                {
                    if (mapped >= minValue && mapped <= maxValue)
                    {
                        return mapped;
                    }
                }
            }
            int parsed;
            if (TryConvertInt(raw, out parsed) && parsed >= minValue && parsed <= maxValue)
            {
                return parsed;
            }
            return fallback;
        }

        private static List<string> ParseFeatureTokenList(object raw)
        {
            string normalized = SettingsSchema.NormalizeLayoutPianFeatures(raw);
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(normalized))
            {
                return tokens;
            }
            string[] parts = normalized.Split(
                new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (token.Length > 0)
                {
                    tokens.Add(token);
                }
            }
            return tokens;
        }

        private static SelectionFilter BuildExcludeLayerSelectionFilter(
            string cleanLayer,
            IList<string> extraExcluded)
        {
            List<string> excluded = LayerFilter.ExcludedLayers(cleanLayer, extraExcluded);
            if (excluded.Count == 0)
            {
                return null;
            }
            List<TypedValue> values = new List<TypedValue>();
            values.Add(new TypedValue((int)DxfCode.Operator, "<NOT"));
            values.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", excluded.ToArray())));
            values.Add(new TypedValue((int)DxfCode.Operator, "NOT>"));
            return new SelectionFilter(values.ToArray());
        }

        // V2 Source: src/autobh_lisp.py:25-28 (BH_PICK_LSP)
        private static void HandleCanceledPrompt(PromptStatus status)
        {
            if (status == PromptStatus.Cancel)
            {
                PluginLog.Info("  已取消。");
                PluginLog.Info("BH_STATUS=CANCELED");
            }
            else
            {
                PluginLog.Info(
                    "  已取消或未点中有效基准图形。");
                PluginLog.Info("BH_STATUS=CANCELED");
            }
        }

        // V2 Source: src/autobh_lisp.py:63-81 (BH_PICK_LSP)
        private static List<string> CollectRegionHandles(
            Database database,
            string cleanLayer,
            IList<string> extraExcluded,
            ObjectId[] objectIds)
        {
            List<string> handles = new List<string>();
            if (objectIds == null || objectIds.Length == 0)
            {
                return handles;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    extraExcluded);
                for (int index = 0;
                    index < objectIds.Length;
                    index++)
                {
                    ObjectId objectId = objectIds[index];
                    if (objectId.IsNull || objectId.IsErased)
                    {
                        continue;
                    }
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    string handle = entity.Handle
                        .ToString()
                        .ToUpperInvariant();
                    if (handle.Length == 0 ||
                        seen.ContainsKey(handle))
                    {
                        continue;
                    }
                    seen[handle] = true;
                    handles.Add(handle);
                }
                transaction.Commit();
            }
            return handles;
        }
    }
}
