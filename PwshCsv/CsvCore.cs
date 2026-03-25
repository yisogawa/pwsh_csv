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

    public enum NewLineType
    {
        CR,
        LF,
        CRLF
    }

    // ========== Utilities ==========

    public static class CsvUtil
    {
        public static string ResolveNewLine(NewLineType nlt)
        {
            switch (nlt)
            {
                case NewLineType.CR:
                    return "\r";
                case NewLineType.LF:
                    return "\n";
                case NewLineType.CRLF:
                    return "\r\n";
                default:
                    return Environment.NewLine;
            }
        }

        public static NewLineType GetDefaultNewLineType()
        {
            if (Environment.NewLine == "\r\n")
            {
                return NewLineType.CRLF;
            }
            if (Environment.NewLine == "\n")
            {
                return NewLineType.LF;
            }
            return NewLineType.CR;
        }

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
    }

    // ========== Serializer ==========

    public class CsvSerializerEngine
    {
        public bool NoHeader;
        public char Delimiter;
        public QuoteFieldsMode QuoteFields;
        public string NewLine;

        private string[] _headerKeys;
        private bool _headerEmitted;

        public CsvSerializerEngine()
        {
            Delimiter = ',';
            QuoteFields = QuoteFieldsMode.Always;
            NewLine = Environment.NewLine;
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

                if (!NoHeader && !_headerEmitted)
                {
                    result.Add(BuildLine(_headerKeys));
                    _headerEmitted = true;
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
        public string NewLine;
        public string[] ExplicitHeader;

        private StringBuilder _buffer;
        private int _pos;
        private string[] _header;
        private bool _headerResolved;
        private bool _firstFragment;

        public CsvDeserializerEngine()
        {
            Delimiter = ',';
            NewLine = Environment.NewLine;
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
                _buffer.Append(NewLine);
                _buffer.Append(fragment);
            }

            return ConsumeRows();
        }

        public List<OrderedDictionary> Flush()
        {
            List<OrderedDictionary> results = ConsumeRows();

            string remaining = _buffer.ToString(_pos, _buffer.Length - _pos);
            if (remaining.Length > 0)
            {
                string[] fields = ParseFinalRow(remaining);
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

        private List<OrderedDictionary> ConsumeRows()
        {
            List<OrderedDictionary> results = new List<OrderedDictionary>();

            while (true)
            {
                int savedPos = _pos;
                string[] fields = TryParseRow();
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
                _headerResolved = true;
                return true;
            }
            else
            {
                _header = fields;
                _headerResolved = true;
                return false;
            }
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

        private string[] TryParseRow()
        {
            List<string> fields = new List<string>();
            string bufStr = _buffer.ToString();
            int len = bufStr.Length;
            int cur = _pos;

            while (true)
            {
                if (cur >= len)
                {
                    return null;
                }

                bool needsMore;
                string field = TryParseField(bufStr, ref cur, out needsMore);
                if (needsMore)
                {
                    return null;
                }
                fields.Add(field);

                if (cur >= len)
                {
                    return null;
                }

                int nlLen = MatchAnyNewLine(bufStr, cur);
                if (nlLen > 0)
                {
                    cur += nlLen;
                    _pos = cur;
                    return fields.ToArray();
                }

                if (bufStr[cur] == Delimiter)
                {
                    cur++;
                    continue;
                }

                throw new FormatException(
                    string.Format(
                        "Malformed CSV at position {0}: unexpected character '{1}' after field value.",
                        cur, bufStr[cur]));
            }
        }

        private string TryParseField(string bufStr, ref int cur, out bool needsMore)
        {
            needsMore = false;

            if (cur < bufStr.Length && bufStr[cur] == '"')
            {
                return ParseQuotedField(bufStr, ref cur, out needsMore);
            }
            else
            {
                return ParseUnquotedField(bufStr, ref cur);
            }
        }

        private string ParseQuotedField(string bufStr, ref int cur, out bool needsMore)
        {
            needsMore = false;
            int len = bufStr.Length;
            cur++;
            StringBuilder field = new StringBuilder();

            while (cur < len)
            {
                char c = bufStr[cur];
                if (c == '"')
                {
                    cur++;
                    if (cur >= len)
                    {
                        return field.ToString();
                    }

                    if (bufStr[cur] == '"')
                    {
                        field.Append('"');
                        cur++;
                        continue;
                    }

                    if (bufStr[cur] == Delimiter || MatchAnyNewLine(bufStr, cur) > 0)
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

            needsMore = true;
            return null;
        }

        private string ParseUnquotedField(string bufStr, ref int cur)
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

                if (c == Delimiter || MatchAnyNewLine(bufStr, cur) > 0)
                {
                    break;
                }

                cur++;
            }

            return bufStr.Substring(start, cur - start);
        }

        // Match any newline sequence (CRLF, LF, CR) at pos.
        // Returns the length of the matched newline (2 for CRLF, 1 for LF/CR), or 0 if no match.
        private int MatchAnyNewLine(string bufStr, int pos)
        {
            if (pos >= bufStr.Length)
            {
                return 0;
            }
            if (bufStr[pos] == '\r')
            {
                if (pos + 1 < bufStr.Length && bufStr[pos + 1] == '\n')
                {
                    return 2; // CRLF
                }
                return 1; // CR
            }
            if (bufStr[pos] == '\n')
            {
                return 1; // LF
            }
            return 0;
        }

        private string[] ParseFinalRow(string content)
        {
            if (content.Length == 0)
            {
                return null;
            }

            List<string> fields = new List<string>();
            int cur = 0;
            int len = content.Length;

            while (true)
            {
                if (cur >= len)
                {
                    break;
                }

                bool needsMore;
                string field = TryParseFinalField(content, ref cur, out needsMore);
                if (needsMore)
                {
                    throw new FormatException("Malformed CSV: unterminated quoted field at end of input.");
                }
                fields.Add(field);

                if (cur >= len)
                {
                    break;
                }

                if (MatchAnyNewLine(content, cur) > 0)
                {
                    break;
                }

                if (content[cur] == Delimiter)
                {
                    cur++;
                    if (cur >= len)
                    {
                        fields.Add("");
                        break;
                    }
                    continue;
                }

                throw new FormatException(
                    string.Format(
                        "Malformed CSV at position {0}: unexpected character '{1}' after field value.",
                        _pos + cur, content[cur]));
            }

            if (fields.Count == 0)
            {
                return null;
            }
            return fields.ToArray();
        }

        private string TryParseFinalField(string bufStr, ref int cur, out bool needsMore)
        {
            needsMore = false;

            if (cur < bufStr.Length && bufStr[cur] == '"')
            {
                return ParseFinalQuotedField(bufStr, ref cur, out needsMore);
            }
            else
            {
                return ParseFinalUnquotedField(bufStr, ref cur);
            }
        }

        private string ParseFinalQuotedField(string bufStr, ref int cur, out bool needsMore)
        {
            needsMore = false;
            int len = bufStr.Length;
            cur++;
            StringBuilder field = new StringBuilder();

            while (cur < len)
            {
                char c = bufStr[cur];
                if (c == '"')
                {
                    cur++;
                    if (cur >= len)
                    {
                        return field.ToString();
                    }
                    if (bufStr[cur] == '"')
                    {
                        field.Append('"');
                        cur++;
                        continue;
                    }
                    return field.ToString();
                }
                else
                {
                    field.Append(c);
                    cur++;
                }
            }

            needsMore = true;
            return null;
        }

        private string ParseFinalUnquotedField(string bufStr, ref int cur)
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
                            _pos + cur));
                }

                if (c == Delimiter || MatchAnyNewLine(bufStr, cur) > 0)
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
