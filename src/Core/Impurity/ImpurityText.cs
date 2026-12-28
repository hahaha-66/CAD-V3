using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// 1:1 port of src/impurity_cleanup_core_text.py.
    /// Text cleanup, protection checks, feature keys, and manual-keep planning.
    /// </summary>
    public static class ImpurityText
    {
        // V2 Source: src/impurity_cleanup_core_text.py:26-30 (normalize_clean_mode)
        public static string NormalizeCleanMode(string mode)
        {
            string raw = string.IsNullOrEmpty(mode) ? ImpurityConsts.CLEAN_MODE_HIDE : mode;
            string key = raw.Trim().ToLowerInvariant();
            for (int i = 0; i < ImpurityConsts.VALID_CLEAN_MODES.Length; i++)
            {
                if (string.Equals(key, ImpurityConsts.VALID_CLEAN_MODES[i], StringComparison.Ordinal))
                {
                    return key;
                }
            }
            return ImpurityConsts.CLEAN_MODE_HIDE;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:33-37 (normalize_clean_scope)
        public static string NormalizeCleanScope(string scope)
        {
            string raw = string.IsNullOrEmpty(scope) ? ImpurityConsts.CLEAN_SCOPE_REGION : scope;
            string key = raw.Trim().ToLowerInvariant();
            for (int i = 0; i < ImpurityConsts.VALID_CLEAN_SCOPES.Length; i++)
            {
                if (string.Equals(key, ImpurityConsts.VALID_CLEAN_SCOPES[i], StringComparison.Ordinal))
                {
                    return key;
                }
            }
            return ImpurityConsts.CLEAN_SCOPE_REGION;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:40-45 (_is_dim_numeric_text)
        public static bool IsDimNumericText(string cleanT)
        {
            if (string.IsNullOrEmpty(cleanT) || cleanT.Length > 20)
            {
                return false;
            }
            if (ImpurityConsts.DATE_LIKE_RE.IsMatch(cleanT))
            {
                return false;
            }
            return ImpurityConsts.PURE_MEASUREMENT_RE.IsMatch(cleanT)
                || ImpurityConsts.DIM_NUMERIC_RE.IsMatch(cleanT);
        }

        // V2 Source: src/impurity_cleanup_core_text.py:48-72 (_is_protected_dim_or_label_raw)
        public static bool IsProtectedDimOrLabelRaw(ImpurityRawEntity raw)
        {
            if (raw == null)
            {
                return false;
            }
            string etype = (raw.Etype ?? "").Trim().ToUpperInvariant();
            if (ImpurityConsts.PROTECTED_DIMENSION_TYPES.ContainsKey(etype)
                || etype.IndexOf("DIMENSION", StringComparison.Ordinal) >= 0)
            {
                return true;
            }
            if (etype == "TEXT" || etype == "MTEXT" || etype == "ATTDEF")
            {
                string cleanT = StripCadText(raw.Text ?? "");
                return cleanT.Length > 0;
            }
            else if (etype == "INSERT")
            {
                int nonEmptyCount = 0;
                if (raw.AttrTexts != null)
                {
                    for (int i = 0; i < raw.AttrTexts.Count; i++)
                    {
                        string ct = StripCadText(raw.AttrTexts[i] ?? "");
                        if (ct.Length > 0)
                        {
                            nonEmptyCount++;
                        }
                    }
                }
                if (nonEmptyCount > 0 && nonEmptyCount <= 8)
                {
                    if (raw.HasBbox)
                    {
                        double maxDim = Math.Max(
                            Math.Abs(raw.Bbox.MaxX - raw.Bbox.MinX),
                            Math.Abs(raw.Bbox.MaxY - raw.Bbox.MinY));
                        if (maxDim > 800.0)
                        {
                            return false;
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:75-104 (entity_feature_key)
        public static string EntityFeatureKey(ImpurityRawEntity raw)
        {
            if (raw == null)
            {
                return "0|ACI:7|";
            }
            string layerUpper = (raw.Layer ?? "0").Trim().ToUpperInvariant();
            if (layerUpper.Length == 0)
            {
                layerUpper = "0";
            }

            int tcVal = 0;
            if (raw.HasTc && !raw.TcRawInvalid)
            {
                tcVal = raw.Tc;
            }

            string colorKey;
            if (tcVal > 0)
            {
                colorKey = "TC:" + tcVal.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                if (!raw.HasEff || raw.EffRawInvalid)
                {
                    colorKey = "ACI:7";
                }
                else
                {
                    int effVal = raw.Eff;
                    if (effVal == 0)
                    {
                        colorKey = "BYBLOCK";
                    }
                    else
                    {
                        int absEff = Math.Abs(effVal);
                        if (absEff >= 1 && absEff <= 255)
                        {
                            colorKey = "ACI:" + absEff.ToString(CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            colorKey = "ACI:7";
                        }
                    }
                }
            }

            string etypeUpper = (raw.Etype ?? "").Trim().ToUpperInvariant();
            return layerUpper + "|" + colorKey + "|" + etypeUpper;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:107-146 (match_entities_by_feature)
        public static ImpurityFeatureMatchResult MatchEntitiesByFeature(
            IList<ImpurityRawEntity> entities,
            ICollection<string> sampleHandles,
            string cleanLayer)
        {
            ImpurityFeatureMatchResult res = new ImpurityFeatureMatchResult();
            Dictionary<string, bool> sampleSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (sampleHandles != null)
            {
                foreach (string rawH in sampleHandles)
                {
                    string h = CleanHandle(rawH);
                    if (h.Length > 0)
                    {
                        sampleSet[h] = true;
                    }
                }
            }

            List<ImpurityRawEntity> entList = new List<ImpurityRawEntity>();
            if (entities != null)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    if (entities[i] != null)
                    {
                        entList.Add(entities[i]);
                    }
                }
            }

            Dictionary<string, bool> featureSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < entList.Count; i++)
            {
                ImpurityRawEntity raw = entList[i];
                string h = CleanHandle(raw.Handle);
                if (h.Length > 0 && sampleSet.ContainsKey(h))
                {
                    string fk = EntityFeatureKey(raw);
                    if (!featureSeen.ContainsKey(fk))
                    {
                        featureSeen[fk] = true;
                        res.FeatureKeys.Add(fk);
                    }
                }
            }

            if (res.FeatureKeys.Count == 0)
            {
                return res;
            }

            string cleanUp = (cleanLayer ?? "").Trim().ToUpperInvariant();
            Dictionary<string, bool> matchedSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < entList.Count; i++)
            {
                ImpurityRawEntity raw = entList[i];
                string h = CleanHandle(raw.Handle);
                if (h.Length == 0 || matchedSeen.ContainsKey(h))
                {
                    continue;
                }
                string laUp = (raw.Layer ?? "0").Trim().ToUpperInvariant();
                if (laUp.Length == 0)
                {
                    laUp = "0";
                }
                if (cleanUp.Length > 0 && string.Equals(laUp, cleanUp, StringComparison.Ordinal))
                {
                    continue;
                }
                if (featureSeen.ContainsKey(EntityFeatureKey(raw)))
                {
                    matchedSeen[h] = true;
                    res.MatchedHandles.Add(h);
                }
            }

            return res;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:149-282 (build_manual_keep_plan)
        public static ImpurityManualKeepPlan BuildManualKeepPlan(
            IList<ImpurityRawEntity> entities,
            ICollection<string> pickedHandles,
            ImpurityCleanupOptions options)
        {
            ImpurityCleanupOptions opts = options ?? new ImpurityCleanupOptions();
            string cleanLayer = string.IsNullOrEmpty(opts.CleanLayer)
                ? ImpurityConsts.DEFAULT_CLEAN_LAYER
                : opts.CleanLayer.Trim();
            if (cleanLayer.Length == 0)
            {
                cleanLayer = ImpurityConsts.DEFAULT_CLEAN_LAYER;
            }
            bool useCleanOutputLayer = opts.UseCleanOutputLayer;
            string cleanOutputLayer = string.IsNullOrEmpty(opts.CleanOutputLayer)
                ? ImpurityConsts.DEFAULT_CLEAN_OUTPUT_LAYER
                : opts.CleanOutputLayer.Trim();
            if (cleanOutputLayer.Length == 0)
            {
                cleanOutputLayer = ImpurityConsts.DEFAULT_CLEAN_OUTPUT_LAYER;
            }
            string cleanMode = NormalizeCleanMode(opts.CleanMode);
            string cleanLayerUpper = cleanLayer.ToUpperInvariant();

            List<string> pickedOrdered = new List<string>();
            Dictionary<string, bool> pickedSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (pickedHandles != null)
            {
                foreach (string rawH in pickedHandles)
                {
                    string h = CleanHandle(rawH);
                    if (h.Length > 0 && !pickedSet.ContainsKey(h))
                    {
                        pickedSet[h] = true;
                        pickedOrdered.Add(h);
                    }
                }
            }

            ImpurityManualKeepPlan plan = new ImpurityManualKeepPlan();
            plan.CleanLayer = cleanLayer;
            plan.UseCleanOutputLayer = useCleanOutputLayer;
            plan.CleanOutputLayer = useCleanOutputLayer ? cleanOutputLayer : "";
            plan.CleanMode = cleanMode;

            Dictionary<string, bool> keepSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            Dictionary<string, bool> moveSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            Dictionary<string, bool> preservedSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            int alreadyIsolated = 0;

            if (entities != null)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    ImpurityRawEntity raw = entities[i];
                    if (raw == null)
                    {
                        continue;
                    }
                    string h = CleanHandle(raw.Handle);
                    if (h.Length == 0)
                    {
                        continue;
                    }
                    string la = (raw.Layer ?? "0").Trim();
                    if (la.Length == 0)
                    {
                        la = "0";
                    }
                    if (pickedSet.ContainsKey(h))
                    {
                        if (!keepSeen.ContainsKey(h))
                        {
                            keepSeen[h] = true;
                            plan.KeepHandles.Add(h);
                        }
                        if (!moveSeen.ContainsKey(h))
                        {
                            moveSeen[h] = true;
                            plan.MoveToOutputHandles.Add(h);
                        }
                        continue;
                    }
                    if (string.Equals(la.ToUpperInvariant(), cleanLayerUpper, StringComparison.Ordinal))
                    {
                        alreadyIsolated++;
                        continue;
                    }
                    if (IsProtectedDimOrLabelRaw(raw))
                    {
                        if (!keepSeen.ContainsKey(h))
                        {
                            keepSeen[h] = true;
                            plan.KeepHandles.Add(h);
                        }
                        if (!preservedSeen.ContainsKey(h))
                        {
                            preservedSeen[h] = true;
                            plan.PreservedHandles.Add(h);
                        }
                        continue;
                    }
                    if (!plan.IsolateReasons.ContainsKey(h))
                    {
                        plan.IsolateHandles.Add(h);
                        plan.IsolateReasons[h] = "not_picked";
                    }
                }
            }

            for (int i = 0; i < pickedOrdered.Count; i++)
            {
                string h = pickedOrdered[i];
                if (!keepSeen.ContainsKey(h))
                {
                    keepSeen[h] = true;
                    plan.KeepHandles.Add(h);
                }
                if (!moveSeen.ContainsKey(h))
                {
                    moveSeen[h] = true;
                    plan.MoveToOutputHandles.Add(h);
                }
            }

            if (!useCleanOutputLayer)
            {
                plan.MoveToOutputHandles.Clear();
            }

            List<string> sampleOpt = new List<string>();
            Dictionary<string, bool> sampleOptSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (opts.SampleHandles != null)
            {
                for (int i = 0; i < opts.SampleHandles.Count; i++)
                {
                    string h = CleanHandle(opts.SampleHandles[i]);
                    if (h.Length > 0 && !sampleOptSeen.ContainsKey(h))
                    {
                        sampleOptSeen[h] = true;
                        sampleOpt.Add(h);
                    }
                }
            }

            List<string> autoOpt = new List<string>();
            Dictionary<string, bool> autoOptSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (opts.AutoMatchedHandles != null)
            {
                for (int i = 0; i < opts.AutoMatchedHandles.Count; i++)
                {
                    string h = CleanHandle(opts.AutoMatchedHandles[i]);
                    if (h.Length > 0 && !autoOptSeen.ContainsKey(h))
                    {
                        autoOptSeen[h] = true;
                        autoOpt.Add(h);
                    }
                }
            }

            List<string> fkOpt = new List<string>();
            Dictionary<string, bool> fkOptSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (opts.FeatureKeys != null)
            {
                for (int i = 0; i < opts.FeatureKeys.Count; i++)
                {
                    string fk = (opts.FeatureKeys[i] ?? "").Trim();
                    if (fk.Length > 0 && !fkOptSeen.ContainsKey(fk))
                    {
                        fkOptSeen[fk] = true;
                        fkOpt.Add(fk);
                    }
                }
            }

            if (plan.IsolateHandles.Count > 0)
            {
                plan.ReasonCounts["not_picked"] = plan.IsolateHandles.Count;
            }
            plan.AlreadyIsolated = alreadyIsolated;
            plan.SampleSummary.PickedCount = pickedOrdered.Count;
            plan.SampleSummary.PreservedCount = plan.PreservedHandles.Count;
            plan.SampleSummary.ManualKeepOnly = true;
            plan.SampleSummary.UseCleanOutputLayer = useCleanOutputLayer;
            plan.SampleSummary.SampleCount = sampleOpt.Count;
            plan.SampleSummary.AutoMatchedCount = autoOpt.Count;
            plan.SampleSummary.FeatureKeys = fkOpt;
            plan.SampleSummary.MatchMode = "layer_color_type";
            return plan;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:285-296 (_is_compact_label_text)
        public static bool IsCompactLabelText(string cleanT)
        {
            if (string.IsNullOrEmpty(cleanT) || cleanT.Length > 18)
            {
                return false;
            }
            if (ImpurityConsts.DATE_LIKE_RE.IsMatch(cleanT))
            {
                return false;
            }
            if (!ImpurityConsts.COMPACT_CODE_RE.IsMatch(cleanT))
            {
                return false;
            }
            if (ImpurityConsts.MULTI_DIM_SPEC_RE.IsMatch(cleanT))
            {
                return false;
            }
            for (int i = 0; i < ImpurityConsts.NON_LABEL_SPEC_TERMS.Length; i++)
            {
                if (cleanT.IndexOf(ImpurityConsts.NON_LABEL_SPEC_TERMS[i], StringComparison.Ordinal) >= 0)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:299-303 (_effective_text_height)
        public static double EffectiveTextHeight(ImpurityEntity ent)
        {
            if (ent == null)
            {
                return 0.0;
            }
            double th = ent.TextHeight;
            if (th > 0.1)
            {
                return th;
            }
            return ent.HDim;
        }

        // V2 Source: src/impurity_cleanup_core_text.py:306-320 (strip_cad_text)
        public static string StripCadText(string rawText)
        {
            if (rawText == null)
            {
                return "";
            }
            string txt = rawText;
            // Strip lowercase paragraph formatting codes BEFORE replacing uppercase \P.
            txt = ImpurityConsts.MTEXT_PARA_RE.Replace(txt, " ");
            txt = txt.Replace("\\P", "\n");
            txt = ImpurityConsts.MTEXT_STACK_RE.Replace(txt, "$1");
            txt = ImpurityConsts.MTEXT_CTRL_RE.Replace(txt, "");
            txt = ImpurityConsts.MTEXT_FLAG_RE.Replace(txt, " ");
            txt = txt.Replace("{", "").Replace("}", "");
            txt = txt.Replace("%%c", "Ø").Replace("%%C", "Ø");
            txt = txt.Replace("%%d", "°").Replace("%%D", "°");
            txt = txt.Replace("%%p", "±").Replace("%%P", "±");
            return txt.Trim();
        }

        // V2 Source: src/impurity_cleanup_core_text.py:323-324 (_clean_handle)
        public static string CleanHandle(string val)
        {
            return (val ?? "").Trim().ToUpperInvariant();
        }
    }
}
