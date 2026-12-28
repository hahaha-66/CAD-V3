using System;
using System.Collections;
using System.Globalization;

namespace PureCS.Core.Align
{
    internal static class AlignValueHelpers
    {
        internal static bool PyTruthy(object value)
        {
            if (value == null)
            {
                return false;
            }
            if (value is bool)
            {
                return (bool)value;
            }
            string text = value as string;
            if (text != null)
            {
                return text.Length > 0;
            }
            if (value is long)
            {
                return (long)value != 0L;
            }
            if (value is int)
            {
                return (int)value != 0;
            }
            if (value is double)
            {
                return (double)value != 0.0;
            }
            if (value is float)
            {
                return (float)value != 0.0f;
            }
            if (value is decimal)
            {
                return (decimal)value != 0m;
            }
            IDictionary dictionary = value as IDictionary;
            if (dictionary != null)
            {
                return dictionary.Count > 0;
            }
            IList list = value as IList;
            if (list != null)
            {
                return list.Count > 0;
            }
            return true;
        }

        internal static string PyOrEmptyString(object value)
        {
            if (!PyTruthy(value))
            {
                return "";
            }
            return PyString(value);
        }

        internal static string PyString(object value)
        {
            if (value == null)
            {
                return "None";
            }
            if (value is bool)
            {
                return (bool)value ? "True" : "False";
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        internal static string UpperNoTrim(string value)
        {
            return (value ?? "").ToUpperInvariant();
        }

        internal static string StripUpper(string value)
        {
            return (value ?? "").Trim().ToUpperInvariant();
        }

        internal static string StripLower(string value)
        {
            return (value ?? "").Trim().ToLowerInvariant();
        }

        internal static double NonZeroOr(double? value, double fallback)
        {
            if (!value.HasValue || value.Value == 0.0)
            {
                return fallback;
            }
            return value.Value;
        }

        internal static double NumberOrZero(double? value)
        {
            return value.HasValue ? value.Value : 0.0;
        }

        internal static bool TryPyInt(object value, out int result)
        {
            result = 0;
            if (value == null)
            {
                return false;
            }
            if (value is int)
            {
                result = (int)value;
                return true;
            }
            if (value is long)
            {
                long longValue = (long)value;
                if (longValue < int.MinValue || longValue > int.MaxValue)
                {
                    return false;
                }
                result = (int)longValue;
                return true;
            }
            if (value is bool)
            {
                result = (bool)value ? 1 : 0;
                return true;
            }
            if (value is double || value is float || value is decimal)
            {
                double numeric = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(numeric) || double.IsInfinity(numeric) ||
                    numeric < int.MinValue || numeric > int.MaxValue)
                {
                    return false;
                }
                result = (int)Math.Truncate(numeric);
                return true;
            }
            string text = value as string;
            if (text == null)
            {
                text = Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            if (text == null)
            {
                return false;
            }
            return int.TryParse(
                text.Trim(),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out result);
        }
    }
}
