using System.Text.RegularExpressions;

namespace PureCS.Core.Common
{
    /// <summary>
    /// Shared MTEXT / AutoCAD control-code normalization without RegexOptions.Compiled
    /// (avoids Reflection.Emit cold-start overhead on .NET Framework 2.0).
    /// </summary>
    public static class MTextNormalizer
    {
        // Shared lowercase paragraph format pattern (\pt200;, \pxi...;, \pql;).
        public static readonly Regex ParaFormatRegex = new Regex(@"\\p[^;{}]*;");
        public static readonly Regex StackRegex = new Regex(@"\\S([^;]*);");
        public static readonly Regex TypedCtrlRegex = new Regex(@"\\[fFcCHWQTApt][^;]*;");
        public static readonly Regex GeneralCtrlRegex = new Regex(@"\\[A-Za-z][^;]*;");
        public static readonly Regex FormatRegex = new Regex(@"\\[^;{}]*;");
        public static readonly Regex StyleFlagStripRegex = new Regex(@"\\[LlOoKk]");
        public static readonly Regex StyleFlagSpaceRegex = new Regex(@"\\[OoLlKk~]");
        public static readonly Regex AcadUnderlineRegex = new Regex(@"%%[uUoO]");
        public static readonly Regex MultiSpaceRegex = new Regex(@"\s+");

        // V2 Source: src/core/align/labels_and_probe.py:60-77 (clean_label)
        public static string CleanLabel(string raw)
        {
            string value = raw ?? "";
            // Strip lowercase MTEXT paragraph formatting codes (\pt200;, \pxi...;, \pql;)
            // BEFORE replacing uppercase \P (paragraph break), otherwise \pt200; turns
            // into " t200;" and destroys real labels like W2 / Q6.
            value = ParaFormatRegex.Replace(value, " ");
            // Replace uppercase MTEXT paragraph breaks (\P) BEFORE stripping \...;
            // control codes so A1\P{\fSimSun;note} cannot be swallowed as one code.
            value = value.Replace("\\P", " ");
            value = value.Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ");
            value = value.Replace("\\~", " ");
            value = AcadUnderlineRegex.Replace(value, "");
            value = StyleFlagStripRegex.Replace(value, "");
            value = FormatRegex.Replace(value, "");
            value = value.Replace("{", "").Replace("}", "");
            value = GeneralCtrlRegex.Replace(value, "");
            value = MultiSpaceRegex.Replace(value, " ");
            return value.Trim();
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
            txt = ParaFormatRegex.Replace(txt, " ");
            txt = txt.Replace("\\P", "\n");
            txt = StackRegex.Replace(txt, "$1");
            txt = TypedCtrlRegex.Replace(txt, "");
            txt = StyleFlagSpaceRegex.Replace(txt, " ");
            txt = txt.Replace("{", "").Replace("}", "");
            txt = txt.Replace("%%c", "Ø").Replace("%%C", "Ø");
            txt = txt.Replace("%%d", "°").Replace("%%D", "°");
            txt = txt.Replace("%%p", "±").Replace("%%P", "±");
            return txt.Trim();
        }
    }
}
