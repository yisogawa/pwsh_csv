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

    // All parser state is encoded in this enum (no auxiliary flags)
    internal enum ParseState
    {
        RowStart,         // Expecting the start of a new row
        FieldStart,       // Expecting the start of a field (after delimiter)
        InUnquotedField,  // Inside an unquoted field
        InQuotedField,    // Inside a quoted field (CR/LF are literal content)
        AfterClosingQuote, // Saw closing quote, expecting delimiter/newline/quote
        AfterCR           // CR seen outside quoted field, waiting for possible LF
    }

    public class CsvDeserializerEngine
    {
        public char Delimiter;
        public string[] ExplicitHeader;

        // Parser state persisted across ProcessRecord calls
        private ParseState _state;
        private StringBuilder _field;       // Current field being built
        private List<string> _rowFields;    // Fields accumulated for current row
        private string[] _header;
        private bool _headerResolved;
        private bool _firstFragment;        // Suppresses newline injection before first fragment
        private int _line;                  // 1-based line number for error messages
        private int _col;                   // 1-based column number for error messages

        // Temporary output buffer, set during ProcessRecord/Flush
        private List<OrderedDictionary> _results;

        public CsvDeserializerEngine()
        {
            Delimiter = ',';
            _state = ParseState.RowStart;
            _field = new StringBuilder();
            _rowFields = new List<string>();
            _headerResolved = false;
            _firstFragment = true;
            _line = 1;
            _col = 1;
        }

        public List<OrderedDictionary> ProcessRecord(string fragment)
        {
            if (fragment == null)
            {
                return new List<OrderedDictionary>();
            }

            _results = new List<OrderedDictionary>();

            // Join fragments with Environment.NewLine (except the first)
            if (_firstFragment)
            {
                _firstFragment = false;
            }
            else
            {
                string nl = Environment.NewLine;
                for (int i = 0; i < nl.Length; i++)
                {
                    FeedChar(nl[i]);
                }
            }

            for (int i = 0; i < fragment.Length; i++)
            {
                FeedChar(fragment[i]);
            }

            List<OrderedDictionary> ret = _results;
            _results = null;
            return ret;
        }

        public List<OrderedDictionary> Flush()
        {
            _results = new List<OrderedDictionary>();

            // AfterCR at end of input means the CR was a line ending
            if (_state == ParseState.AfterCR)
            {
                CompleteNewLine();
            }

            switch (_state)
            {
                case ParseState.RowStart:
                    break;

                case ParseState.FieldStart:
                    _rowFields.Add("");
                    EmitRow();
                    break;

                case ParseState.InUnquotedField:
                case ParseState.AfterClosingQuote:
                    PushField();
                    EmitRow();
                    break;

                case ParseState.InQuotedField:
                    throw new FormatException("Malformed CSV: unterminated quoted field at end of input.");
            }

            List<OrderedDictionary> ret = _results;
            _results = null;
            return ret;
        }

        private void FeedChar(char c)
        {
            switch (_state)
            {
                case ParseState.AfterCR:
                    CompleteNewLine();
                    if (c == '\n')
                    {
                        // CRLF: newline already completed, consume LF
                        return;
                    }
                    // Bare CR was a line ending, reprocess in new state
                    FeedChar(c);
                    return;

                case ParseState.RowStart:
                    if (c == '\r')
                    {
                        _state = ParseState.AfterCR;
                    }
                    else if (c == '\n')
                    {
                        CompleteNewLine();
                    }
                    else
                    {
                        ProcessFieldStart(c);
                    }
                    break;

                case ParseState.FieldStart:
                    ProcessFieldStart(c);
                    break;

                case ParseState.InUnquotedField:
                    if (c == Delimiter)
                    {
                        PushField();
                        _state = ParseState.FieldStart;
                    }
                    else if (c == '\r')
                    {
                        PushField();
                        _state = ParseState.AfterCR;
                    }
                    else if (c == '\n')
                    {
                        PushField();
                        CompleteNewLine();
                    }
                    else if (c == '"')
                    {
                        throw new FormatException(
                            string.Format(
                                "Malformed CSV at line {0}, column {1}: unexpected quote in unquoted field.",
                                _line, _col));
                    }
                    else
                    {
                        _field.Append(c);
                    }
                    break;

                case ParseState.InQuotedField:
                    if (c == '"')
                    {
                        _state = ParseState.AfterClosingQuote;
                    }
                    else
                    {
                        _field.Append(c);
                    }
                    break;

                case ParseState.AfterClosingQuote:
                    if (c == '"')
                    {
                        _field.Append('"');
                        _state = ParseState.InQuotedField;
                    }
                    else if (c == Delimiter)
                    {
                        PushField();
                        _state = ParseState.FieldStart;
                    }
                    else if (c == '\r')
                    {
                        PushField();
                        _state = ParseState.AfterCR;
                    }
                    else if (c == '\n')
                    {
                        PushField();
                        CompleteNewLine();
                    }
                    else
                    {
                        throw new FormatException(
                            string.Format(
                                "Malformed CSV at line {0}, column {1}: unexpected character '{2}' after closing quote.",
                                _line, _col, c));
                    }
                    break;
            }

            _col++;
        }

        private void ProcessFieldStart(char c)
        {
            if (c == '"')
            {
                _state = ParseState.InQuotedField;
            }
            else if (c == Delimiter)
            {
                _rowFields.Add("");
                _state = ParseState.FieldStart;
            }
            else if (c == '\r')
            {
                _rowFields.Add("");
                _state = ParseState.AfterCR;
            }
            else if (c == '\n')
            {
                _rowFields.Add("");
                CompleteNewLine();
            }
            else
            {
                _field.Append(c);
                _state = ParseState.InUnquotedField;
            }
        }

        // Push current field to _rowFields and reset the field buffer
        private void PushField()
        {
            _rowFields.Add(_field.ToString());
            _field.Clear();
        }

        // Called when a complete newline (LF, CR, or CRLF) has been recognized
        private void CompleteNewLine()
        {
            if (_rowFields.Count > 0)
            {
                EmitRow();
            }
            _line++;
            _col = 1;
            _state = ParseState.RowStart;
        }

        private void EmitRow()
        {
            string[] fields = _rowFields.ToArray();
            _rowFields.Clear();

            if (!_headerResolved)
            {
                if (ExplicitHeader != null)
                {
                    _header = ExplicitHeader;
                    CsvUtil.ValidateNoDuplicateHeaders(_header);
                    _headerResolved = true;
                    _results.Add(BuildDictionary(fields));
                }
                else
                {
                    _header = fields;
                    CsvUtil.ValidateNoDuplicateHeaders(_header);
                    _headerResolved = true;
                }
            }
            else
            {
                _results.Add(BuildDictionary(fields));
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
    }
}
