using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PureCS.Infra.Storage
{
    /// <summary>
    /// Dependency-free JSON reader/writer compatible with C# 2.0 / .NET Framework 2.0.
    /// Integers are exposed as <see cref="long"/>, floating-point values as
    /// <see cref="double"/>, objects as Dictionary&lt;string, object&gt;, and arrays as
    /// List&lt;object&gt;.
    /// </summary>
    public static class MiniJson
    {
        public const int MaxDepth = 256;

        // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
        public static object Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }
            JsonParser parser = new JsonParser(text);
            return parser.ParseDocument();
        }

        // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
        public static object Parse(byte[] utf8Bytes)
        {
            if (utf8Bytes == null)
            {
                throw new ArgumentNullException("utf8Bytes");
            }
            UTF8Encoding encoding = new UTF8Encoding(false, true);
            string text;
            try
            {
                text = encoding.GetString(utf8Bytes);
            }
            catch (Exception ex)
            {
                throw new FormatException("UTF-8 decode failed: " + ex.Message, ex);
            }
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text.Substring(1);
            }
            return Parse(text);
        }

        // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
        public static string Serialize(object value)
        {
            return Serialize(value, false, true, -1);
        }

        // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
        public static string Serialize(object value, bool ensureAscii, bool sortKeys, int indent)
        {
            JsonWriter writer = new JsonWriter(ensureAscii, sortKeys, indent);
            return writer.WriteDocument(value);
        }

        // V2 Source: src/infra/storage/atomic_json.py:144-166 (migrate_gui_settings_payload)
        public static Dictionary<string, object> AsDictionary(object value)
        {
            return value as Dictionary<string, object>;
        }

        // V2 Source: src/infra/storage/atomic_json.py:144-166 (migrate_gui_settings_payload)
        public static List<object> AsList(object value)
        {
            return value as List<object>;
        }

        // V2 Source: src/infra/storage/atomic_json.py:144-166 (migrate_gui_settings_payload)
        public static string GetString(Dictionary<string, object> values, string key, string defaultValue)
        {
            if (values == null)
            {
                return defaultValue;
            }
            object value;
            if (!values.TryGetValue(key, out value) || value == null)
            {
                return defaultValue;
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private sealed class JsonParser
        {
            private readonly string _text;
            private int _index;

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            public JsonParser(string text)
            {
                _text = text;
                _index = 0;
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            public object ParseDocument()
            {
                SkipWhitespace();
                if (_index >= _text.Length)
                {
                    throw Error("empty JSON document");
                }
                object value = ParseValue(0);
                SkipWhitespace();
                if (_index != _text.Length)
                {
                    throw Error("unexpected trailing content");
                }
                return value;
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private object ParseValue(int depth)
            {
                if (depth > MaxDepth)
                {
                    throw Error("JSON nesting is too deep");
                }
                SkipWhitespace();
                if (_index >= _text.Length)
                {
                    throw Error("unexpected end of JSON");
                }
                char ch = _text[_index];
                if (ch == '{')
                {
                    return ParseObject(depth + 1);
                }
                if (ch == '[')
                {
                    return ParseArray(depth + 1);
                }
                if (ch == '"')
                {
                    return ParseString();
                }
                if (ch == 't')
                {
                    ExpectLiteral("true");
                    return true;
                }
                if (ch == 'f')
                {
                    ExpectLiteral("false");
                    return false;
                }
                if (ch == 'n')
                {
                    ExpectLiteral("null");
                    return null;
                }
                if (ch == 'N')
                {
                    ExpectLiteral("NaN");
                    return double.NaN;
                }
                if (ch == 'I')
                {
                    ExpectLiteral("Infinity");
                    return double.PositiveInfinity;
                }
                if (ch == '-' && _index + 1 < _text.Length && _text[_index + 1] == 'I')
                {
                    _index++;
                    ExpectLiteral("Infinity");
                    return double.NegativeInfinity;
                }
                if (ch == '-' || (ch >= '0' && ch <= '9'))
                {
                    return ParseNumber();
                }
                throw Error("unexpected character '" + ch + "'");
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private Dictionary<string, object> ParseObject(int depth)
            {
                Dictionary<string, object> result = new Dictionary<string, object>();
                _index++;
                SkipWhitespace();
                if (_index < _text.Length && _text[_index] == '}')
                {
                    _index++;
                    return result;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _text.Length || _text[_index] != '"')
                    {
                        throw Error("expected object key string");
                    }
                    string key = ParseString();
                    SkipWhitespace();
                    if (_index >= _text.Length || _text[_index] != ':')
                    {
                        throw Error("expected ':' after object key");
                    }
                    _index++;
                    object value = ParseValue(depth);
                    result[key] = value;
                    SkipWhitespace();
                    if (_index >= _text.Length)
                    {
                        throw Error("unterminated object");
                    }
                    if (_text[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_text[_index] == '}')
                    {
                        _index++;
                        return result;
                    }
                    throw Error("expected ',' or '}' in object");
                }
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private List<object> ParseArray(int depth)
            {
                List<object> result = new List<object>();
                _index++;
                SkipWhitespace();
                if (_index < _text.Length && _text[_index] == ']')
                {
                    _index++;
                    return result;
                }
                while (true)
                {
                    result.Add(ParseValue(depth));
                    SkipWhitespace();
                    if (_index >= _text.Length)
                    {
                        throw Error("unterminated array");
                    }
                    if (_text[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_text[_index] == ']')
                    {
                        _index++;
                        return result;
                    }
                    throw Error("expected ',' or ']' in array");
                }
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private string ParseString()
            {
                _index++;
                StringBuilder builder = new StringBuilder();
                while (_index < _text.Length)
                {
                    char ch = _text[_index++];
                    if (ch == '"')
                    {
                        return builder.ToString();
                    }
                    if (ch == '\\')
                    {
                        if (_index >= _text.Length)
                        {
                            throw Error("unterminated escape sequence");
                        }
                        char escaped = _text[_index++];
                        switch (escaped)
                        {
                            case '"': builder.Append('"'); break;
                            case '\\': builder.Append('\\'); break;
                            case '/': builder.Append('/'); break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_index + 4 > _text.Length)
                                {
                                    throw Error("incomplete unicode escape");
                                }
                                int code = 0;
                                for (int i = 0; i < 4; i++)
                                {
                                    char hex = _text[_index++];
                                    int digit = HexValue(hex);
                                    if (digit < 0)
                                    {
                                        throw Error("invalid unicode escape");
                                    }
                                    code = (code << 4) | digit;
                                }
                                builder.Append((char)code);
                                break;
                            default:
                                throw Error("invalid escape '\\" + escaped + "'");
                        }
                    }
                    else
                    {
                        if (ch < 0x20)
                        {
                            throw Error("unescaped control character in string");
                        }
                        builder.Append(ch);
                    }
                }
                throw Error("unterminated string");
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private object ParseNumber()
            {
                int start = _index;
                bool hasFractionOrExponent = false;
                if (_text[_index] == '-')
                {
                    _index++;
                }
                if (_index >= _text.Length || _text[_index] < '0' || _text[_index] > '9')
                {
                    throw Error("invalid number");
                }
                if (_text[_index] == '0')
                {
                    _index++;
                    if (_index < _text.Length && _text[_index] >= '0' && _text[_index] <= '9')
                    {
                        throw Error("leading zero in number");
                    }
                }
                else
                {
                    while (_index < _text.Length && _text[_index] >= '0' && _text[_index] <= '9')
                    {
                        _index++;
                    }
                }
                if (_index < _text.Length && _text[_index] == '.')
                {
                    hasFractionOrExponent = true;
                    _index++;
                    if (_index >= _text.Length || _text[_index] < '0' || _text[_index] > '9')
                    {
                        throw Error("invalid fraction in number");
                    }
                    while (_index < _text.Length && _text[_index] >= '0' && _text[_index] <= '9')
                    {
                        _index++;
                    }
                }
                if (_index < _text.Length && (_text[_index] == 'e' || _text[_index] == 'E'))
                {
                    hasFractionOrExponent = true;
                    _index++;
                    if (_index < _text.Length && (_text[_index] == '+' || _text[_index] == '-'))
                    {
                        _index++;
                    }
                    if (_index >= _text.Length || _text[_index] < '0' || _text[_index] > '9')
                    {
                        throw Error("invalid exponent in number");
                    }
                    while (_index < _text.Length && _text[_index] >= '0' && _text[_index] <= '9')
                    {
                        _index++;
                    }
                }
                string token = _text.Substring(start, _index - start);
                if (!hasFractionOrExponent)
                {
                    long integerValue;
                    if (long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out integerValue))
                    {
                        return integerValue;
                    }
                }
                double doubleValue;
                try
                {
                    doubleValue = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
                catch (OverflowException)
                {
                    doubleValue = token[0] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
                }
                if (double.IsNaN(doubleValue) || double.IsInfinity(doubleValue))
                {
                    if (!hasFractionOrExponent && token[0] == '-')
                    {
                        return double.NegativeInfinity;
                    }
                }
                return doubleValue;
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private void ExpectLiteral(string literal)
            {
                if (_index + literal.Length > _text.Length ||
                    String.CompareOrdinal(_text, _index, literal, 0, literal.Length) != 0)
                {
                    throw Error("expected '" + literal + "'");
                }
                _index += literal.Length;
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private void SkipWhitespace()
            {
                while (_index < _text.Length)
                {
                    char ch = _text[_index];
                    if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    {
                        _index++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private FormatException Error(string message)
            {
                return new FormatException("Invalid JSON at character " + _index + ": " + message);
            }

            // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
            private static int HexValue(char ch)
            {
                if (ch >= '0' && ch <= '9') return ch - '0';
                if (ch >= 'a' && ch <= 'f') return ch - 'a' + 10;
                if (ch >= 'A' && ch <= 'F') return ch - 'A' + 10;
                return -1;
            }
        }

        private sealed class JsonWriter
        {
            private readonly bool _ensureAscii;
            private readonly bool _sortKeys;
            private readonly int _indent;
            private readonly StringBuilder _builder;

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            public JsonWriter(bool ensureAscii, bool sortKeys, int indent)
            {
                _ensureAscii = ensureAscii;
                _sortKeys = sortKeys;
                _indent = indent;
                _builder = new StringBuilder();
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            public string WriteDocument(object value)
            {
                WriteValue(value, 0);
                return _builder.ToString();
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void WriteValue(object value, int depth)
            {
                if (depth > MaxDepth)
                {
                    throw new ArgumentException("JSON nesting is too deep");
                }
                if (value == null)
                {
                    _builder.Append("null");
                    return;
                }
                if (value is bool)
                {
                    _builder.Append(((bool)value) ? "true" : "false");
                    return;
                }
                if (value is string)
                {
                    WriteString((string)value);
                    return;
                }
                if (value is char)
                {
                    WriteString(new string(new char[] { (char)value }));
                    return;
                }
                if (value is sbyte || value is byte || value is short || value is ushort ||
                    value is int || value is uint || value is long)
                {
                    _builder.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture)
                        .ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (value is ulong)
                {
                    _builder.Append(((ulong)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (value is float)
                {
                    WriteDouble((double)(float)value);
                    return;
                }
                if (value is double)
                {
                    WriteDouble((double)value);
                    return;
                }
                if (value is decimal)
                {
                    _builder.Append(((decimal)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                IDictionary dictionary = value as IDictionary;
                if (dictionary != null)
                {
                    WriteObject(dictionary, depth + 1);
                    return;
                }
                IList list = value as IList;
                if (list != null)
                {
                    WriteArray(list, depth + 1);
                    return;
                }
                throw new ArgumentException("Unsupported JSON value type: " + value.GetType().FullName);
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private static int CompareEntryKeys(
                KeyValuePair<string, object> left,
                KeyValuePair<string, object> right)
            {
                return StringComparer.Ordinal.Compare(left.Key, right.Key);
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void WriteObject(IDictionary dictionary, int depth)
            {
                List<KeyValuePair<string, object>> entries =
                    new List<KeyValuePair<string, object>>();
                foreach (DictionaryEntry entry in dictionary)
                {
                    string key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture);
                    entries.Add(new KeyValuePair<string, object>(key, entry.Value));
                }
                if (_sortKeys)
                {
                    entries.Sort(CompareEntryKeys);
                }
                _builder.Append('{');
                if (entries.Count == 0)
                {
                    _builder.Append('}');
                    return;
                }
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i > 0)
                    {
                        _builder.Append(',');
                    }
                    if (_indent >= 0)
                    {
                        _builder.Append('\n');
                        AppendIndent(depth);
                    }
                    else if (i > 0)
                    {
                        _builder.Append(' ');
                    }
                    WriteString(entries[i].Key);
                    _builder.Append(_indent >= 0 ? ": " : ": ");
                    WriteValue(entries[i].Value, depth);
                }
                if (_indent >= 0)
                {
                    _builder.Append('\n');
                    AppendIndent(depth - 1);
                }
                _builder.Append('}');
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void WriteArray(IList list, int depth)
            {
                _builder.Append('[');
                if (list.Count == 0)
                {
                    _builder.Append(']');
                    return;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0)
                    {
                        _builder.Append(',');
                    }
                    if (_indent >= 0)
                    {
                        _builder.Append('\n');
                        AppendIndent(depth);
                    }
                    else if (i > 0)
                    {
                        _builder.Append(' ');
                    }
                    WriteValue(list[i], depth);
                }
                if (_indent >= 0)
                {
                    _builder.Append('\n');
                    AppendIndent(depth - 1);
                }
                _builder.Append(']');
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void WriteString(string value)
            {
                _builder.Append('"');
                for (int i = 0; i < value.Length; i++)
                {
                    char ch = value[i];
                    switch (ch)
                    {
                        case '"': _builder.Append("\\\""); break;
                        case '\\': _builder.Append("\\\\"); break;
                        case '\b': _builder.Append("\\b"); break;
                        case '\f': _builder.Append("\\f"); break;
                        case '\n': _builder.Append("\\n"); break;
                        case '\r': _builder.Append("\\r"); break;
                        case '\t': _builder.Append("\\t"); break;
                        default:
                            if (ch < 0x20)
                            {
                                _builder.Append("\\u");
                                _builder.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else if (_ensureAscii && ch > 0x7F)
                            {
                                _builder.Append("\\u");
                                _builder.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                _builder.Append(ch);
                            }
                            break;
                    }
                }
                _builder.Append('"');
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void WriteDouble(double value)
            {
                if (double.IsNaN(value))
                {
                    _builder.Append("NaN");
                    return;
                }
                if (double.IsPositiveInfinity(value))
                {
                    _builder.Append("Infinity");
                    return;
                }
                if (double.IsNegativeInfinity(value))
                {
                    _builder.Append("-Infinity");
                    return;
                }
                if (value == 0.0 && BitConverter.DoubleToInt64Bits(value) < 0)
                {
                    _builder.Append("-0.0");
                    return;
                }
                string text = value.ToString("R", CultureInfo.InvariantCulture);
                if (text.IndexOf('.') < 0 && text.IndexOf('e') < 0 && text.IndexOf('E') < 0)
                {
                    text += ".0";
                }
                text = text.Replace('E', 'e');
                _builder.Append(text);
            }

            // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
            private void AppendIndent(int depth)
            {
                int count = Math.Max(0, _indent) * depth;
                for (int i = 0; i < count; i++)
                {
                    _builder.Append(' ');
                }
            }
        }
    }
}
