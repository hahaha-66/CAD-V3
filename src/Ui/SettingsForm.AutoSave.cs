using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class SettingsForm
    {
        private const int AUTOSAVE_DEBOUNCE_MS = 180;

        private sealed class PillPanel : Panel
        {
            public Color FillColorOverride = Color.Empty;
            public Color BorderColorOverride = Color.Empty;
            public int CornerRadius = 11;
            public ThemePalette Palette;

            public PillPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette pal = Palette != null ? Palette : ThemePalette.Current;
                Color outer = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : pal.HeadBg;
                using (SolidBrush br = new SolidBrush(outer)) { e.Graphics.FillRectangle(br, ClientRectangle); }
                if (Width <= 2 || Height <= 2) return;
                UiDrawHelper.ConfigureHighQuality(e.Graphics);
                Color fill = FillColorOverride.IsEmpty ? BackColor : FillColorOverride;
                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                UiDrawHelper.FillRoundedRect(e.Graphics, fill, rect, CornerRadius);
                if (!BorderColorOverride.IsEmpty && BorderColorOverride.A > 0)
                {
                    UiDrawHelper.DrawRoundedRect(e.Graphics, BorderColorOverride, rect, CornerRadius, 1.0f);
                }
            }
        }

        private void PositionAutosavePill()
        {
            if (_autosaveWrap == null || _autosavePill == null || _autosavePill.IsDisposed) return;
            int pillH = S(26);
            int pillW = Math.Max(S(94), _autosaveWrap.Width - S(4));
            _autosavePill.SetBounds(Math.Max(0, _autosaveWrap.Width - pillW), (_autosaveWrap.Height - pillH) / 2, pillW, pillH);
        }

        private Timer _autoSaveTimer;
        private bool _autoSavePending = false;
        private string _autosaveBadgeState = "saved";

        private void InitAutoSaveTimer()
        {
            _autoSaveTimer = new Timer();
            _autoSaveTimer.Interval = AUTOSAVE_DEBOUNCE_MS;
            _autoSaveTimer.Tick += OnAutoSaveTimerTick;
        }

        private void DisposeAutoSaveTimer()
        {
            if (_autoSaveTimer != null)
            {
                _autoSaveTimer.Stop();
                _autoSaveTimer.Tick -= OnAutoSaveTimerTick;
                _autoSaveTimer.Dispose();
                _autoSaveTimer = null;
            }
            _autoSavePending = false;
        }

        private void OnAutoSaveTimerTick(object sender, EventArgs e)
        {
            if (_autoSaveTimer != null)
            {
                _autoSaveTimer.Stop();
            }
            if (!_autoSavePending) return;
            _autoSavePending = false;
            if (IsDisposed || _suppressDirtyEvents) return;
            TryAutoSaveNow(false);
        }

        private void SetAutoSaveBadge(string text, string state)
        {
            _autosaveBadgeState = string.IsNullOrEmpty(state) ? "saved" : state;
            if (_autosaveLabel == null || _autosaveLabel.IsDisposed) return;
            _autosaveLabel.Text = text ?? "";
            RefreshAutoSaveBadgeColor();
            UpdateAutosaveLabelWidth();
        }

        private void RefreshAutoSaveBadgeColor()
        {
            if (_autosaveLabel == null || _autosaveLabel.IsDisposed) return;
            System.Drawing.Color fg;
            System.Drawing.Color bg;
            System.Drawing.Color bd;
            if (_autosaveBadgeState == "warning")
            {
                fg = _pal.Warning;
                bg = _pal.WarningSoft;
                bd = _pal.WarningBorder;
            }
            else if (_autosaveBadgeState == "danger")
            {
                fg = _pal.Danger;
                bg = _pal.DangerSoft;
                bd = _pal.DangerBorder;
            }
            else
            {
                fg = _pal.Success;
                bg = _pal.SuccessSoft;
                bd = _pal.SuccessBorder;
            }
            _autosaveLabel.ForeColor = fg;
            _autosaveLabel.BackColor = bg;
            if (_autosavePill != null && !_autosavePill.IsDisposed)
            {
                _autosavePill.BackColor = bg;
                _autosavePill.BorderColorOverride = bd;
                _autosavePill.FillColorOverride = bg;
                _autosavePill.Invalidate();
            }
        }

        private void MarkDirty()
        {
            ScheduleAutoSave(true);
        }

        private void ScheduleAutoSave(bool immediate)
        {
            if (_suppressDirtyEvents || IsDisposed) return;
            if (immediate)
            {
                if (_autoSaveTimer != null)
                {
                    _autoSaveTimer.Stop();
                }
                _autoSavePending = false;
                TryAutoSaveNow(false);
                return;
            }

            _autoSavePending = true;
            SetAutoSaveBadge("等待输入完成…", "warning");
            SetCurrentPageDirtyDot(true);
            if (_autoSaveTimer == null)
            {
                InitAutoSaveTimer();
            }
            _autoSaveTimer.Stop();
            _autoSaveTimer.Start();
        }

        private void FlushPendingAutoSave()
        {
            if (_autoSaveTimer != null && _autoSaveTimer.Enabled)
            {
                _autoSaveTimer.Stop();
            }
            if (_autoSavePending)
            {
                _autoSavePending = false;
                if (!IsDisposed && !_suppressDirtyEvents)
                {
                    TryAutoSaveNow(false);
                }
            }
        }

        private bool TryAutoSaveNow(bool switchPageOnError)
        {
            string errMsg;
            return ApplyAndSaveInternal(switchPageOnError, false, out errMsg);
        }

        private void SetCurrentPageDirtyDot(bool visible)
        {
            SetPageDirtyDotByIndex(_currentPageIndex, visible);
        }

        private void SetPageDirtyDotByKey(string tabKey, bool visible)
        {
            if (string.IsNullOrEmpty(tabKey))
            {
                SetCurrentPageDirtyDot(visible);
                return;
            }
            for (int i = 0; i < _pageKeys.Count; i++)
            {
                if (string.Equals(_pageKeys[i], tabKey, StringComparison.OrdinalIgnoreCase))
                {
                    SetPageDirtyDotByIndex(i, visible);
                    return;
                }
            }
            SetCurrentPageDirtyDot(visible);
        }

        private void SetPageDirtyDotByIndex(int pageIndex, bool visible)
        {
            for (int i = 0; i < _navEntries.Count; i++)
            {
                if (_navEntries[i].PageIndex == pageIndex && _navEntries[i].PageIndex >= 0)
                {
                    _navEntries[i].DirtyDot.Visible = visible;
                }
            }
        }

        private void ClearDirtyDots()
        {
            for (int i = 0; i < _navEntries.Count; i++)
            {
                _navEntries[i].DirtyDot.Visible = false;
            }
        }

        private void UpdateValidationBarHeight()
        {
            if (_validationBar == null || _validationBar.IsDisposed || _validationLabel == null || _validationLabel.IsDisposed) return;
            if (!_validationBar.Visible || string.IsNullOrEmpty(_validationLabel.Text)) return;
            int barW = _validationBar.Width > S(100) ? _validationBar.Width : (ClientSize.Width > S(120) ? ClientSize.Width : S(800));
            int availW = Math.Max(S(200), barW - _validationBar.Padding.Horizontal - S(4));
            Size measured = TextRenderer.MeasureText(
                _validationLabel.Text,
                _validationLabel.Font,
                new Size(availW, int.MaxValue),
                TextFormatFlags.WordBreak);
            _validationBar.Height = Math.Max(S(30), measured.Height + _validationBar.Padding.Vertical + S(8));
        }

        private void SetValidationError(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                _validationBar.Visible = false;
                _validationLabel.Text = "";
            }
            else
            {
                _validationLabel.AutoEllipsis = false;
                _validationLabel.Text = ChineseErrorFormatter.FormatMessage("", message);
                _validationBar.Visible = true;
                UpdateValidationBarHeight();
            }
        }

        public bool ValidateSettings(Dictionary<string, object> values, out string errorTabKey, out string errorMessage)
        {
            string errCtrlKey;
            return ValidateSettingsInternal(values, out errorTabKey, out errCtrlKey, out errorMessage);
        }

        private bool ValidateSettingsInternal(Dictionary<string, object> values, out string errorTabKey, out string errorControlKey, out string errorMessage)
        {
            errorTabKey = "";
            errorControlKey = "";
            errorMessage = "";
            try
            {
                SettingsSchema.NormalizeInsetMm(values["inset_dist"]);
            }
            catch (ArgumentException ex)
            {
                errorTabKey = "inset";
                errorControlKey = "inset_dist";
                errorMessage = ChineseErrorFormatter.Format("", ex);
                return false;
            }
            try
            {
                double cutVal = SettingsSchema.NormalizeCutOverMm(values["cut_over_mm"]);
                values["cut_over_mm"] = cutVal.ToString("G", CultureInfo.InvariantCulture);
            }
            catch (ArgumentException ex)
            {
                errorTabKey = "cut";
                errorControlKey = "cut_over_mm";
                errorMessage = ChineseErrorFormatter.Format("", ex);
                return false;
            }
            for (int i = 0; i < SettingsSchema.LAYER_SETTING_SPECS.Length; i++)
            {
                SettingSpecTriple spec = SettingsSchema.LAYER_SETTING_SPECS[i];
                if (spec.Key == "clean_output_layer") continue;
                try
                {
                    object raw = values.ContainsKey(spec.Key) ? values[spec.Key] : spec.DefaultValue;
                    values[spec.Key] = SettingsSchema.NormalizeLayerName(raw, spec.DefaultValue, spec.Label);
                }
                catch (ArgumentException ex)
                {
                    errorTabKey = LayerTabForKey(spec.Key);
                    errorControlKey = spec.Key;
                    errorMessage = ChineseErrorFormatter.Format("", ex);
                    return false;
                }
            }
            try
            {
                Dictionary<string, object> dimOpt = SettingsSchema.NormalizeDimensionOptions(
                    values["dimension_color"],
                    values["dimension_text_height"],
                    values["dimension_mode"],
                    values["dimension_decimals"],
                    values["dimension_offset"]);
                values["dimension_decimals"] = Convert.ToString(dimOpt["decimals"], CultureInfo.InvariantCulture);
                values["dimension_mode"] = Convert.ToString(dimOpt["mode"], CultureInfo.InvariantCulture);
            }
            catch (ArgumentException ex)
            {
                errorTabKey = "dimension";
                string msg = ex.Message ?? "";
                if (msg.IndexOf("字高", StringComparison.Ordinal) >= 0 || msg.IndexOf("高度", StringComparison.Ordinal) >= 0)
                {
                    errorControlKey = "dimension_text_height";
                }
                else if (msg.IndexOf("距离", StringComparison.Ordinal) >= 0 || msg.IndexOf("偏移", StringComparison.Ordinal) >= 0)
                {
                    errorControlKey = "dimension_offset";
                }
                errorMessage = ChineseErrorFormatter.Format("", ex);
                return false;
            }
            if (!ValidateAlignAndLayoutNumbers(values, out errorTabKey, out errorControlKey, out errorMessage))
            {
                return false;
            }
            values["inset_scope"] = SettingsSchema.NormalizeInsetScope(values["inset_scope"]);
            values["bh_scope"] = SettingsSchema.NormalizeBhScope(values["bh_scope"]);
            values["clean_scope"] = SettingsSchema.NormalizeCleanScope(values["clean_scope"]);
            values["clean_color"] = SettingsSchema.NormalizeCleanColorLabel(values["clean_color"]);
            values["clean_prompt_delete"] = SettingsSchema.NormalizeCleanPromptDelete(values["clean_prompt_delete"]);
            values["clean_impurity_hotkey"] = SettingsSchema.NormalizeCleanImpurityHotkey(values["clean_impurity_hotkey"]);
            values["pick_highlight_mode"] = SettingsSchema.NormalizePickHighlightMode(values["pick_highlight_mode"]);
            values["pick_highlight_color"] = SettingsSchema.NormalizePickHighlightColorLabel(values["pick_highlight_color"]);
            values["align_unlabeled_mode"] = SettingsSchema.NormalizeAlignUnlabeledMode(values["align_unlabeled_mode"]);
            values["align_auto_label_color"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel(values["align_auto_label_color"]);
            values["align_auto_label_prefix"] = SettingsSchema.NormalizeAlignAutoLabelPrefix(values["align_auto_label_prefix"]);
            values["align_quantity_units"] = SettingsSchema.NormalizeAlignQuantityUnits(values["align_quantity_units"]);
            values["layout_pack_mode"] = SettingsSchema.NormalizeLayoutPackMode(values["layout_pack_mode"]);
            values["layout_pian_features"] = SettingsSchema.NormalizeLayoutPianFeatures(values["layout_pian_features"]);
            return true;
        }

        private static bool ValidateAlignAndLayoutNumbers(Dictionary<string, object> values, out string errorTabKey, out string errorControlKey, out string errorMessage)
        {
            errorTabKey = "";
            errorControlKey = "";
            errorMessage = "";
            for (int i = 0; i < SettingsSchema.ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.ALIGN_PARAMS[i];
                double v;
                if (!double.TryParse(Convert.ToString(values[sp.Key], CultureInfo.InvariantCulture).Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                    || double.IsNaN(v) || double.IsInfinity(v) || v < 0.0)
                {
                    errorTabKey = "align";
                    errorControlKey = sp.Key;
                    errorMessage = sp.Label + "必须是大于等于 0 的数字。";
                    return false;
                }
            }
            for (int i = 0; i < SettingsSchema.LAYOUT_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.LAYOUT_PARAMS[i];
                double v;
                if (!double.TryParse(Convert.ToString(values[sp.Key], CultureInfo.InvariantCulture).Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                    || double.IsNaN(v) || double.IsInfinity(v))
                {
                    errorTabKey = "layout";
                    errorControlKey = sp.Key;
                    errorMessage = sp.Label + "必须是有效数字。";
                    return false;
                }
                if ((sp.Key == "board_w" || sp.Key == "board_h") && v <= 0.0)
                {
                    errorTabKey = "layout";
                    errorControlKey = sp.Key;
                    errorMessage = sp.Label + "必须大于 0。";
                    return false;
                }
                if (v < 0.0)
                {
                    errorTabKey = "layout";
                    errorControlKey = sp.Key;
                    errorMessage = sp.Label + "不能为负数。";
                    return false;
                }
            }
            return true;
        }

        private static string LayerTabForKey(string key)
        {
            if (key == "inset_layer") return "inset";
            if (key == "cut_layer") return "cut";
            if (key == "align_layer") return "align";
            if (key == "layout_layer" || key == "frame_layer") return "layout";
            if (key == "dimension_layer") return "dimension";
            return "clean_impurity";
        }

        public bool ApplyAndSave(out string errorMessage)
        {
            if (_autoSaveTimer != null)
            {
                _autoSaveTimer.Stop();
            }
            _autoSavePending = false;
            return ApplyAndSaveInternal(true, false, out errorMessage);
        }

        private bool ApplyAndSaveInternal(bool switchPageOnError, bool isClosing, out string errorMessage)
        {
            Dictionary<string, object> collected = CollectSettings();
            string errTab;
            string errCtrlKey;
            if (!ValidateSettingsInternal(collected, out errTab, out errCtrlKey, out errorMessage))
            {
                ClearAllInputErrors();
                SetValidationError(errorMessage);
                SetAutoSaveBadge("待输入有效值", "warning");
                ClearDirtyDots();
                SetPageDirtyDotByKey(errTab, true);
                if (switchPageOnError && !string.IsNullOrEmpty(errTab))
                {
                    SelectPageByKey(errTab);
                }
                HighlightErrorInput(errCtrlKey, switchPageOnError);
                return false;
            }
            ClearAllInputErrors();
            SetValidationError("");
            _workingSettings = CloneSettingsDict(collected);
            _snapshotSettings = CloneSettingsDict(collected);
            SetAutoSaveBadge("已自动保存", "saved");
            ClearDirtyDots();

            EventHandler<SettingsSavedEventArgs> handler = SettingsSaved;
            if (handler != null)
            {
                handler(this, new SettingsSavedEventArgs(_workingSettings, isClosing));
            }
            return true;
        }

        private void SaveAndClose()
        {
            if (_autoSaveTimer != null)
            {
                _autoSaveTimer.Stop();
            }
            _autoSavePending = false;
            string err;
            if (!ApplyAndSaveInternal(true, true, out err)) return;
            Hide();
        }
    }
}
