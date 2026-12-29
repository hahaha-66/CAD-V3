using System;
using System.Drawing;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Base Form providing DPI scaling helpers, double-buffering, automatic
    /// ThemePalette subscription/unsubscription, flicker-free redraw freeze,
    /// and best-effort Win10/11 titlebar theme synchronization.
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public class ThemedForm : Form
    {
        private float _dpiScale;
        private string _lastFontScale;
        private ThemePalette _activePalette;
        private bool _themeSubscribed;
        private bool _themeDirty;

        public ThemedForm()
        {
            AppIconHelper.Apply(this);
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;

            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _lastFontScale = ThemePalette.ActiveFontScale;
            _activePalette = ThemePalette.Current;
        }

        protected float DpiScale
        {
            get { return _dpiScale; }
        }

        protected ThemePalette ActivePalette
        {
            get { return _activePalette; }
        }

        protected int S(int px)
        {
            return Win32WindowHelper.ScalePx(px, _dpiScale);
        }

        protected float Sf(float px)
        {
            float s = _dpiScale < 1.0f ? 1.0f : _dpiScale;
            return px * s;
        }

        private void EnsureThemeSubscribed()
        {
            if (_themeSubscribed)
            {
                return;
            }
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
            _themeSubscribed = true;
        }

        private void UnsubscribeTheme()
        {
            if (!_themeSubscribed)
            {
                return;
            }
            ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            _themeSubscribed = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _dpiScale = Win32WindowHelper.GetDpiScale(this);
            _activePalette = ThemePalette.Current;
            _lastFontScale = ThemePalette.ActiveFontScale;
            EnsureThemeSubscribed();
            Win32WindowHelper.ApplyTitleBarTheme(this, _activePalette.IsDark);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnsubscribeTheme();
            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _themeDirty && !IsDisposed)
            {
                _themeDirty = false;
                ApplyThemeDirect(false);
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }
            if (!IsHandleCreated)
            {
                _themeDirty = true;
                return;
            }
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                if (!Visible || !IsHandleCreated)
                {
                    _themeDirty = true;
                    return;
                }
                ApplyThemeDirect(false);
            });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            DispatchThemeUpdate(true);
        }

        private void DispatchThemeUpdate(bool fontChanged)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }
            if (!IsHandleCreated)
            {
                ApplyThemeDirect(fontChanged);
                return;
            }
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                ApplyThemeDirect(fontChanged);
            });
        }

        protected void ApplyThemeNow(bool fontChanged)
        {
            ApplyThemeDirect(fontChanged);
        }

        private void ApplyThemeDirect(bool fontChanged)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }
            _themeDirty = false;

            ThemePalette pal = ThemePalette.Current;
            string currentFontScale = ThemePalette.ActiveFontScale;
            bool effectiveFontChanged = fontChanged ||
                !string.Equals(_lastFontScale, currentFontScale, StringComparison.Ordinal);

            _activePalette = pal;
            _lastFontScale = currentFontScale;

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    OnApplyTheme(pal, effectiveFontChanged);
                }
                finally
                {
                    ResumeLayout(true);
                }
            }

            if (IsHandleCreated)
            {
                Win32WindowHelper.ApplyTitleBarTheme(this, pal.IsDark);
            }
        }

        protected virtual void OnApplyTheme(ThemePalette pal, bool fontChanged)
        {
            if (pal == null)
            {
                return;
            }
            BackColor = pal.Bg;
            ForeColor = pal.Text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnsubscribeTheme();
            }
            base.Dispose(disposing);
        }
    }
}
