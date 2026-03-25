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

    // Parser states for the state machine
    internal enum ParseState
    {
        RowStart,        // Expecting the start of a new row
        FieldStart,      // Expecting the start of a field
        InUnquotedField, // Inside an unquoted field
        InQuotedField,   // Inside a quoted field
        AfterClosingQuote // Saw closing quote, expecting delimiter/newline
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
        private bool _pendingCR;            // CR seen, waiting to see if LF follows
        private bool _firstFragment;
        private int _charPos;               // Character position for error messages

        public CsvDeserializerEngine()
        {
            Delimiter = ',';
            _state = ParseState.RowStart;
            _field = new StringBuilder();
            _rowFields = new List<string>();
            _headerResolved = false;
            _pendingCR = false;
            _firstFragment = true;
            _charPos = 0;
        }

        public List<OrderedDictionary> ProcessRecord(string fragment)
        {
            if (fragment == null)
            {
                return new List<OrderedDictionary>();
            }

            List<OrderedDictionary> results = new List<OrderedDictionary>();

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
                    FeedChar(nl[i], false, results);
                }
            }

            for (int i = 0; i < fragment.Length; i++)
            {
                FeedChar(fragment[i], false, results);
            }

            return results;
        }

        public List<OrderedDictionary> Flush()
        {
            List<OrderedDictionary> results = new List<OrderedDictionary>();

            // If we have a pending CR, it was a bare CR line ending
            if (_pendingCR)
            {
                _pendingCR = false;
                CompleteNewLine(results);
            }

            // Finalize based on current state
            switch (_state)
            {
                case ParseState.RowStart:
                    // No partial data, nothing to do
                    break;

                case ParseState.FieldStart:
                    // We saw a delimiter but no field content yet (trailing delimiter)
                    _rowFields.Add("");
                    EmitRow(results);
                    break;

                case ParseState.InUnquotedField:
                    // Complete the current field and row
                    _rowFields.Add(_field.ToString());
                    _field.Clear();
                    EmitRow(results);
                    break;

                case ParseState.InQuotedField:
                    throw new FormatException("Malformed CSV: unterminated quoted field at end of input.");

                case ParseState.AfterClosingQuote:
                    // Field was completed by closing quote, row ends at EOF
                    _rowFields.Add(_field.ToString());
                    _field.Clear();
                    EmitRow(results);
                    break;
            }

            return results;
        }

        private void FeedChar(char c, bool isFinalizing, List<OrderedDictionary> results)
        {
            // Handle pending CR: check if this char is LF (forming CRLF)
            if (_pendingCR)
            {
                _pendingCR = false;
                if (c == '\n')
                {
                    // CRLF: complete the newline
                    CompleteNewLine(results);
                    _charPos++;
                    return;
                }
                else
                {
                    // Bare CR was a line ending, now process this char normally
                    CompleteNewLine(results);
                    // Fall through to process c
                }
            }

            switch (_state)
            {
                case ParseState.RowStart:
                    ProcessRowStart(c, results);
                    break;

                case ParseState.FieldStart:
                    ProcessFieldStart(c, results);
                    break;

                case ParseState.InUnquotedField:
                    ProcessInUnquotedField(c, results);
                    break;

                case ParseState.InQuotedField:
                    ProcessInQuotedField(c, results);
                    break;

                case ParseState.AfterClosingQuote:
                    ProcessAfterClosingQuote(c, results);
                    break;
            }

            _charPos++;
        }

        private void ProcessRowStart(char c, List<OrderedDictionary> results)
        {
            // At the start of a row, treat same as field start
            if (c == '\r')
            {
                // Empty row: CR (possible CRLF)
                _pendingCR = true;
                return;
            }
            if (c == '\n')
            {
                // Empty row: LF
                // Skip empty rows (don't emit phantom rows)
                return;
            }

            ProcessFieldStart(c, results);
        }

        private void ProcessFieldStart(char c, List<OrderedDictionary> results)
        {
            if (c == '"')
            {
                _state = ParseState.InQuotedField;
                _field.Clear();
            }
            else if (c == Delimiter)
            {
                // Empty field, then another delimiter
                _rowFields.Add("");
                _state = ParseState.FieldStart;
            }
            else if (c == '\r')
            {
                // Empty field at end of row
                _rowFields.Add("");
                _pendingCR = true;
            }
            else if (c == '\n')
            {
                // Empty field at end of row
                _rowFields.Add("");
                CompleteNewLine(results);
            }
            else
            {
                _field.Clear();
                _field.Append(c);
                _state = ParseState.InUnquotedField;
            }
        }

        private void ProcessInUnquotedField(char c, List<OrderedDictionary> results)
        {
            if (c == Delimiter)
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                _state = ParseState.FieldStart;
            }
            else if (c == '\r')
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                _pendingCR = true;
            }
            else if (c == '\n')
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                CompleteNewLine(results);
            }
            else if (c == '"')
            {
                throw new FormatException(
                    string.Format(
                        "Malformed CSV at position {0}: unexpected quote in unquoted field.",
                        _charPos));
            }
            else
            {
                _field.Append(c);
            }
        }

        private void ProcessInQuotedField(char c, List<OrderedDictionary> results)
        {
            if (c == '"')
            {
                // Could be closing quote or escaped quote -- need to peek
                // We transition to AfterClosingQuote to handle this
                _state = ParseState.AfterClosingQuote;
            }
            else
            {
                _field.Append(c);
            }
        }

        private void ProcessAfterClosingQuote(char c, List<OrderedDictionary> results)
        {
            if (c == '"')
            {
                // Escaped quote: "" inside quoted field
                _field.Append('"');
                _state = ParseState.InQuotedField;
            }
            else if (c == Delimiter)
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                _state = ParseState.FieldStart;
            }
            else if (c == '\r')
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                _pendingCR = true;
            }
            else if (c == '\n')
            {
                _rowFields.Add(_field.ToString());
                _field.Clear();
                CompleteNewLine(results);
            }
            else
            {
                throw new FormatException(
                    string.Format(
                        "Malformed CSV at position {0}: unexpected character '{1}' after closing quote.",
                        _charPos, c));
            }
        }

        // Called when a complete newline sequence (LF, CR, or CRLF) has been recognized
        private void CompleteNewLine(List<OrderedDictionary> results)
        {
            if (_rowFields.Count > 0)
            {
                EmitRow(results);
            }
            // else: skip empty lines (no fields accumulated)
            _state = ParseState.RowStart;
        }

        private void EmitRow(List<OrderedDictionary> results)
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
                    // fields is a data row
                    results.Add(BuildDictionary(fields));
                }
                else
                {
                    _header = fields;
                    CsvUtil.ValidateNoDuplicateHeaders(_header);
                    _headerResolved = true;
                    // fields was consumed as header, not emitted
                }
            }
            else
            {
                results.Add(BuildDictionary(fields));
            }

            _state = ParseState.RowStart;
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
