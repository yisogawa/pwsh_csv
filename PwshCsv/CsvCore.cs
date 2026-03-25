using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;

namespace PwshCsv
{
    // ========== Enums ==========

    public enum QuoteFieldsMode
    {
        Never,
        AsNeeded,
        Always
    }

    // ========== Utilities ==========

    public static class CsvUtil
    {
        public static string QuoteField(string value, char delimiter, QuoteFieldsMode mode)
        {
            if (value == null)
            {
                value = "";
            }

            switch (mode)
            {
                case QuoteFieldsMode.Always:
                    return "\"" + value.Replace("\"", "\"\"") + "\"";

                case QuoteFieldsMode.Never:
                    return value;

                case QuoteFieldsMode.AsNeeded:
                    if (value.Length == 0)
                    {
                        return value;
                    }
                    bool needsQuoting = value.IndexOf(delimiter) >= 0
                        || value.IndexOf('"') >= 0
                        || value.IndexOf('\r') >= 0
                        || value.IndexOf('\n') >= 0;
                    if (needsQuoting)
                    {
                        return "\"" + value.Replace("\"", "\"\"") + "\"";
                    }
                    return value;

                default:
                    return value;
            }
        }

        // Match any newline sequence (CRLF, LF, CR) at pos.
        // Returns the length of the matched newline (2 for CRLF, 1 for LF/CR), or 0 if no match.
        // When atStreamBoundary is true, a bare CR at the very end of the string
        // returns 0 because the next fragment might supply a LF to form CRLF.
        public static int MatchAnyNewLine(string bufStr, int pos, bool atStreamBoundary)
        {
            if (pos >= bufStr.Length)
            {
                return 0;
            }
            if (bufStr[pos] == '\r')
            {
                if (pos + 1 < bufStr.Length)
                {
                    return (bufStr[pos + 1] == '\n') ? 2 : 1;
                }
                // CR at end of string: ambiguous during streaming, definite CR at final
                return atStreamBoundary ? 0 : 1;
            }
            if (bufStr[pos] == '\n')
            {
                return 1;
            }
            return 0;
        }

        public static void ValidateNoDuplicateHeaders(string[] headers)
        {
            Dictionary<string, int> seen = new Dictionary<string, int>();
            for (int i = 0; i < headers.Length; i++)
            {
                if (seen.ContainsKey(headers[i]))
                {
                    throw new FormatException(
                        string.Format(
                            "Duplicate header name '{0}' at column {1} (first seen at column {2}).",
                            headers[i], i, seen[headers[i]]));
                }
                seen[headers[i]] = i;
            }
        }
    }

    // ========== Serializer ==========

    public class CsvSerializerEngine
    {
        public bool NoHeader;
        public char Delimiter;
        public QuoteFieldsMode QuoteFields;

        private string[] _headerKeys;

        public CsvSerializerEngine()
        {
            Delimiter = ',';
            QuoteFields = QuoteFieldsMode.Always;
        }

        public List<string> ProcessRecord(IDictionary input)
        {
            if (input == null)
            {
                return new List<string>();
            }

            List<string> result = new List<string>();

            if (_headerKeys == null)
            {
                _headerKeys = new string[input.Keys.Count];
                int i = 0;
                foreach (object key in input.Keys)
                {
                    _headerKeys[i] = key == null ? "" : key.ToString();
                    i++;
                }

                if (!NoHeader)
                {
                    result.Add(BuildLine(_headerKeys));
                }
            }

            string[] values = new string[_headerKeys.Length];
            for (int i = 0; i < _headerKeys.Length; i++)
            {
                object val = input.Contains(_headerKeys[i]) ? input[_headerKeys[i]] : null;
                values[i] = val == null ? "" : val.ToString();
            }
            result.Add(BuildLine(values));

            return result;
        }

        private string BuildLine(string[] fields)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(Delimiter);
                }
                sb.Append(CsvUtil.QuoteField(fields[i], Delimiter, QuoteFields));
            }
            return sb.ToString();
        }
    }

    // ========== Deserializer ==========

    public class CsvDeserializerEngine
    {
        public char Delimiter;
        public string[] ExplicitHeader;

        private StringBuilder _buffer;
        private int _pos;
        private string[] _header;
        private bool _headerResolved;
        private bool _firstFragment;

        public CsvDeserializerEngine()
        {
            Delimiter = ',';
            _buffer = new StringBuilder();
            _pos = 0;
            _headerResolved = false;
            _firstFragment = true;
        }

        public List<OrderedDictionary> ProcessRecord(string fragment)
        {
            if (fragment == null)
            {
                return new List<OrderedDictionary>();
            }

            if (_firstFragment)
            {
                _buffer.Append(fragment);
                _firstFragment = false;
            }
            else
            {
                _buffer.Append(Environment.NewLine);
                _buffer.Append(fragment);
            }

            return ConsumeRows(false);
        }

        public List<OrderedDictionary> Flush()
        {
            List<OrderedDictionary> results = ConsumeRows(true);

            string remaining = _buffer.ToString(_pos, _buffer.Length - _pos);
            if (remaining.Length > 0)
            {
                string[] fields = ParseRow(remaining, 0, true);
                if (fields != null)
                {
                    if (!_headerResolved)
                    {
                        if (ResolveHeader(fields))
                        {
                            results.Add(BuildDictionary(fields));
                        }
                    }
                    else
                    {
                        results.Add(BuildDictionary(fields));
                    }
                }
            }

            return results;
        }

        private List<OrderedDictionary> ConsumeRows(bool isFinal)
        {
            List<OrderedDictionary> results = new List<OrderedDictionary>();
            string bufStr = _buffer.ToString();

            while (true)
            {
                int savedPos = _pos;
                string[] fields = ParseRow(bufStr, _pos, false);
                if (fields == null)
                {
                    _pos = savedPos;
                    break;
                }

                if (!_headerResolved)
                {
                    if (ResolveHeader(fields))
                    {
                        results.Add(BuildDictionary(fields));
                    }
                }
                else
                {
                    results.Add(BuildDictionary(fields));
                }
            }

            CompactBuffer();
            return results;
        }

        // Returns true if fields is a data row (ExplicitHeader was used),
        // false if fields was consumed as the header row.
        private bool ResolveHeader(string[] fields)
        {
            if (ExplicitHeader != null)
            {
                _header = ExplicitHeader;
            }
            else
            {
                _header = fields;
            }
            CsvUtil.ValidateNoDuplicateHeaders(_header);
            _headerResolved = true;
            return ExplicitHeader != null;
        }

        private OrderedDictionary BuildDictionary(string[] fields)
        {
            OrderedDictionary dict = new OrderedDictionary();
            for (int i = 0; i < _header.Length; i++)
            {
                string value = (i < fields.Length) ? fields[i] : "";
                dict[_header[i]] = value;
            }
            return dict;
        }

        // Parse one complete logical row from bufStr starting at startPos.
        // When isFinal is false (streaming), requires a trailing newline to consider a row complete.
        // When isFinal is true (flush), end-of-string also completes a row.
        // Returns null if more data is needed.
        // On success, advances _pos (when !isFinal) past the consumed row.
        private string[] ParseRow(string bufStr, int startPos, bool isFinal)
        {
            List<string> fields = new List<string>();
            int len = bufStr.Length;
            int cur = startPos;

            while (true)
            {
                if (cur >= len)
                {
                    if (isFinal && fields.Count > 0)
                    {
                        return fields.ToArray();
                    }
                    return null;
                }

                bool needsMore;
                string field = ParseField(bufStr, ref cur, isFinal, out needsMore);
                if (needsMore)
                {
                    return null;
                }
                fields.Add(field);

                if (cur >= len)
                {
                    if (isFinal)
                    {
                        return fields.ToArray();
                    }
                    return null;
                }

                int nlLen = CsvUtil.MatchAnyNewLine(bufStr, cur, !isFinal);
                if (nlLen > 0)
                {
                    cur += nlLen;
                    if (!isFinal)
                    {
                        _pos = cur;
                    }
                    return fields.ToArray();
                }

                if (bufStr[cur] == Delimiter)
                {
                    cur++;
                    // Trailing delimiter at end of input in final mode means empty last field
                    if (isFinal && cur >= len)
                    {
                        fields.Add("");
                        return fields.ToArray();
                    }
                    continue;
                }

                throw new FormatException(
                    string.Format(
                        "Malformed CSV at position {0}: unexpected character '{1}' after field value.",
                        cur, bufStr[cur]));
            }
        }

        private string ParseField(string bufStr, ref int cur, bool isFinal, out bool needsMore)
        {
            needsMore = false;

            if (cur < bufStr.Length && bufStr[cur] == '"')
            {
                return ParseQuotedField(bufStr, ref cur, isFinal, out needsMore);
            }
            else
            {
                return ParseUnquotedField(bufStr, ref cur, !isFinal);
            }
        }

        private string ParseQuotedField(string bufStr, ref int cur, bool isFinal, out bool needsMore)
        {
            needsMore = false;
            int len = bufStr.Length;
            cur++; // skip opening quote
            StringBuilder field = new StringBuilder();

            while (cur < len)
            {
                char c = bufStr[cur];
                if (c == '"')
                {
                    cur++;
                    if (cur >= len)
                    {
                        if (isFinal)
                        {
                            return field.ToString();
                        }
                        // Might be an escaped quote with more data coming
                        return field.ToString();
                    }

                    if (bufStr[cur] == '"')
                    {
                        // Escaped quote
                        field.Append('"');
                        cur++;
                        continue;
                    }

                    // End of quoted field: next must be delimiter, newline, or EOF
                    if (bufStr[cur] == Delimiter || CsvUtil.MatchAnyNewLine(bufStr, cur, false) > 0)
                    {
                        return field.ToString();
                    }

                    throw new FormatException(
                        string.Format(
                            "Malformed CSV at position {0}: unexpected character '{1}' after closing quote.",
                            cur, bufStr[cur]));
                }
                else
                {
                    field.Append(c);
                    cur++;
                }
            }

            if (isFinal)
            {
                throw new FormatException("Malformed CSV: unterminated quoted field at end of input.");
            }
            needsMore = true;
            return null;
        }

        private string ParseUnquotedField(string bufStr, ref int cur, bool atStreamBoundary)
        {
            int len = bufStr.Length;
            int start = cur;

            while (cur < len)
            {
                char c = bufStr[cur];

                if (c == '"')
                {
                    throw new FormatException(
                        string.Format(
                            "Malformed CSV at position {0}: unexpected quote in unquoted field.",
                            cur));
                }

                if (c == Delimiter || CsvUtil.MatchAnyNewLine(bufStr, cur, atStreamBoundary) > 0)
                {
                    break;
                }

                cur++;
            }

            return bufStr.Substring(start, cur - start);
        }

        private void CompactBuffer()
        {
            if (_pos > 0 && _pos > _buffer.Length / 2)
            {
                string remaining = _buffer.ToString(_pos, _buffer.Length - _pos);
                _buffer.Clear();
                _buffer.Append(remaining);
                _pos = 0;
            }
        }
    }
}
