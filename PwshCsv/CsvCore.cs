using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Management.Automation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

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

    // ========== Peekable Character Iterator ==========

    internal class PeekableCharIterator
    {
        private readonly BlockingCollection<string> _inputQueue;
        private readonly CancellationToken _ct;
        private string _buffer;
        private int _pos;
        private bool _exhausted;
        private bool _firstFragment;

        public PeekableCharIterator(BlockingCollection<string> inputQueue, CancellationToken ct)
        {
            _inputQueue = inputQueue;
            _ct = ct;
            _buffer = "";
            _pos = 0;
            _exhausted = false;
            _firstFragment = true;
        }

        public bool IsExhausted
        {
            get
            {
                if (_exhausted) return true;
                if (_pos < _buffer.Length) return false;
                return !TryLoadNextChunk();
            }
        }

        public bool TryPeek(out char c)
        {
            if (_pos < _buffer.Length)
            {
                c = _buffer[_pos];
                return true;
            }
            if (TryLoadNextChunk())
            {
                c = _buffer[_pos];
                return true;
            }
            c = default(char);
            return false;
        }

        public char Peek()
        {
            char c;
            if (!TryPeek(out c))
            {
                throw new InvalidOperationException("No more input.");
            }
            return c;
        }

        public char Read()
        {
            char c = Peek();
            _pos++;
            return c;
        }

        private bool TryLoadNextChunk()
        {
            while (!_exhausted)
            {
                string fragment;
                try
                {
                    if (!_inputQueue.TryTake(out fragment, -1, _ct))
                    {
                        _exhausted = true;
                        return false;
                    }
                }
                catch (OperationCanceledException)
                {
                    _exhausted = true;
                    return false;
                }
                catch (InvalidOperationException)
                {
                    // BlockingCollection completed
                    _exhausted = true;
                    return false;
                }

                if (_firstFragment)
                {
                    _firstFragment = false;
                    _buffer = fragment ?? "";
                }
                else
                {
                    _buffer = Environment.NewLine + (fragment ?? "");
                }
                _pos = 0;

                if (_buffer.Length > 0)
                {
                    return true;
                }
                // Empty first fragment; try next
            }
            return false;
        }
    }

    // ========== Recursive Descent CSV Parser ==========

    internal class CsvRecordParser
    {
        private readonly PeekableCharIterator _iter;
        private readonly char _delimiter;
        private readonly string[] _explicitHeader;

        private string[] _header;
        private int _line;
        private int _col;

        public CsvRecordParser(PeekableCharIterator iter, char delimiter, string[] explicitHeader)
        {
            _iter = iter;
            _delimiter = delimiter;
            _explicitHeader = explicitHeader;
            _line = 1;
            _col = 1;
        }

        // csv = record (newline record)* newline?
        public IEnumerable<OrderedDictionary> ParseCsv()
        {
            SkipEmptyLines();
            if (_iter.IsExhausted)
            {
                yield break;
            }

            // First record: header or data
            string[] firstRow = ParseRecord();

            if (_explicitHeader != null)
            {
                _header = _explicitHeader;
                CsvUtil.ValidateNoDuplicateHeaders(_header);
                yield return BuildDictionary(firstRow);
            }
            else
            {
                _header = firstRow;
                CsvUtil.ValidateNoDuplicateHeaders(_header);
            }

            // Remaining records
            while (!_iter.IsExhausted)
            {
                ConsumeNewline();
                SkipEmptyLines();
                if (_iter.IsExhausted)
                {
                    break;
                }
                string[] row = ParseRecord();
                yield return BuildDictionary(row);
            }
        }

        // record = field (delimiter field)*
        private string[] ParseRecord()
        {
            List<string> fields = new List<string>();
            fields.Add(ParseField());

            char c;
            while (_iter.TryPeek(out c) && c == _delimiter)
            {
                _iter.Read();
                _col++;
                fields.Add(ParseField());
            }

            return fields.ToArray();
        }

        // field = quoted_field | unquoted_field
        private string ParseField()
        {
            char c;
            if (_iter.TryPeek(out c) && c == '"')
            {
                return ParseQuotedField();
            }
            return ParseUnquotedField();
        }

        // DQUOTE (textdata | delimiter | newline | DQUOTE DQUOTE)* DQUOTE
        private string ParseQuotedField()
        {
            int startLine = _line;
            int startCol = _col;

            _iter.Read(); // consume opening quote
            _col++;

            StringBuilder sb = new StringBuilder();

            while (true)
            {
                if (_iter.IsExhausted)
                {
                    throw new FormatException(
                        "Malformed CSV: unterminated quoted field at end of input.");
                }

                char c = _iter.Read();
                _col++;

                if (c == '"')
                {
                    char next;
                    if (_iter.TryPeek(out next) && next == '"')
                    {
                        // Escaped quote ""
                        _iter.Read();
                        _col++;
                        sb.Append('"');
                    }
                    else
                    {
                        // Closing quote
                        break;
                    }
                }
                else if (c == '\r')
                {
                    sb.Append(c);
                    char next;
                    if (_iter.TryPeek(out next) && next == '\n')
                    {
                        _iter.Read();
                        sb.Append('\n');
                    }
                    _line++;
                    _col = 1;
                }
                else if (c == '\n')
                {
                    sb.Append(c);
                    _line++;
                    _col = 1;
                }
                else
                {
                    sb.Append(c);
                }
            }

            // After closing quote: validate next char
            char afterQuote;
            if (_iter.TryPeek(out afterQuote))
            {
                if (afterQuote != _delimiter && afterQuote != '\r' && afterQuote != '\n')
                {
                    throw new FormatException(
                        string.Format(
                            "Malformed CSV at line {0}, column {1}: unexpected character '{2}' after closing quote.",
                            _line, _col, afterQuote));
                }
            }

            return sb.ToString();
        }

        // textdata* (until delimiter, newline, or EOF)
        private string ParseUnquotedField()
        {
            StringBuilder sb = new StringBuilder();

            char c;
            while (_iter.TryPeek(out c))
            {
                if (c == _delimiter || c == '\r' || c == '\n')
                {
                    break;
                }
                if (c == '"')
                {
                    throw new FormatException(
                        string.Format(
                            "Malformed CSV at line {0}, column {1}: unexpected quote in unquoted field.",
                            _line, _col));
                }
                _iter.Read();
                _col++;
                sb.Append(c);
            }

            return sb.ToString();
        }

        private bool IsAtNewline()
        {
            char c;
            return _iter.TryPeek(out c) && (c == '\r' || c == '\n');
        }

        private void SkipEmptyLines()
        {
            while (IsAtNewline())
            {
                ConsumeNewline();
            }
        }

        // Consume LF, CR, or CRLF
        private void ConsumeNewline()
        {
            char c = _iter.Read();
            if (c != '\r' && c != '\n')
            {
                throw new InvalidOperationException(
                    string.Format("Expected newline but got '{0}' at line {1}, column {2}.", c, _line, _col));
            }
            if (c == '\r')
            {
                char next;
                if (_iter.TryPeek(out next) && next == '\n')
                {
                    _iter.Read();
                }
            }
            _line++;
            _col = 1;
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

    // ========== PSCmdlet: ConvertFrom-CsCsv ==========

    [Cmdlet(VerbsData.ConvertFrom, "CsCsv")]
    public class ConvertFromCsCsvCommand : PSCmdlet, IDisposable
    {
        [Parameter(ValueFromPipeline = true)]
        public string InputObject { get; set; }

        [Parameter]
        public string[] Header { get; set; }

        [Parameter]
        public char Delimiter { get; set; }

        private BlockingCollection<string> _inputQueue;
        private BlockingCollection<OrderedDictionary> _outputQueue;
        private Task _parserTask;
        private CancellationTokenSource _cts;
        private volatile Exception _parserException;

        public ConvertFromCsCsvCommand()
        {
            Delimiter = ',';
        }

        protected override void BeginProcessing()
        {
            _cts = new CancellationTokenSource();
            // Unbounded capacity is intentional: bounded queues risk deadlock
            // because ProcessRecord adds to _inputQueue then drains _outputQueue,
            // while the parser reads from _inputQueue and adds to _outputQueue.
            _inputQueue = new BlockingCollection<string>();
            _outputQueue = new BlockingCollection<OrderedDictionary>();

            var ct = _cts.Token;

            _parserTask = Task.Run(() =>
            {
                try
                {
                    var iter = new PeekableCharIterator(_inputQueue, ct);
                    var parser = new CsvRecordParser(iter, Delimiter, Header);
                    foreach (var record in parser.ParseCsv())
                    {
                        ct.ThrowIfCancellationRequested();
                        _outputQueue.Add(record, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Cancelled via StopProcessing; exit silently
                }
                catch (Exception ex)
                {
                    _parserException = ex;
                    _cts.Cancel();
                }
                finally
                {
                    _outputQueue.CompleteAdding();
                }
            });
        }

        protected override void ProcessRecord()
        {
            if (InputObject == null)
            {
                return;
            }

            try
            {
                _inputQueue.Add(InputObject, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                ThrowIfParserFailed();
                return;
            }

            DrainOutput();
            ThrowIfParserFailed();
        }

        protected override void EndProcessing()
        {
            _inputQueue.CompleteAdding();

            try
            {
                foreach (var record in _outputQueue.GetConsumingEnumerable(_cts.Token))
                {
                    WriteObject(record);
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled
            }

            _parserTask.Wait();
            ThrowIfParserFailed();
        }

        protected override void StopProcessing()
        {
            _cts.Cancel();
            try { _inputQueue.CompleteAdding(); }
            catch (InvalidOperationException) { }
        }

        private void DrainOutput()
        {
            OrderedDictionary record;
            while (_outputQueue.TryTake(out record))
            {
                WriteObject(record);
            }
        }

        private void ThrowIfParserFailed()
        {
            if (_parserException != null)
            {
                ThrowTerminatingError(new ErrorRecord(
                    _parserException,
                    "CsvFormatError",
                    ErrorCategory.InvalidData,
                    null));
            }
        }

        public void Dispose()
        {
            if (_parserTask != null)
            {
                _cts.Cancel();
                try { _inputQueue.CompleteAdding(); }
                catch (InvalidOperationException) { }
                _parserTask.Wait();
            }
            if (_cts != null) { _cts.Dispose(); }
            if (_inputQueue != null) { _inputQueue.Dispose(); }
            if (_outputQueue != null) { _outputQueue.Dispose(); }
        }
    }

    // ========== PSCmdlet: ConvertTo-CsCsv ==========

    [Cmdlet(VerbsData.ConvertTo, "CsCsv")]
    public class ConvertToCsCsvCommand : PSCmdlet
    {
        [Parameter(ValueFromPipeline = true)]
        public IDictionary InputObject { get; set; }

        [Parameter]
        public SwitchParameter NoHeader { get; set; }

        [Parameter]
        public char Delimiter { get; set; }

        [Parameter]
        public QuoteFieldsMode QuoteFields { get; set; }

        private CsvSerializerEngine _engine;

        public ConvertToCsCsvCommand()
        {
            Delimiter = ',';
            QuoteFields = QuoteFieldsMode.Always;
        }

        protected override void BeginProcessing()
        {
            _engine = new CsvSerializerEngine
            {
                NoHeader = NoHeader.IsPresent,
                Delimiter = Delimiter,
                QuoteFields = QuoteFields
            };
        }

        protected override void ProcessRecord()
        {
            if (InputObject == null)
            {
                return;
            }
            foreach (var line in _engine.ProcessRecord(InputObject))
            {
                WriteObject(line);
            }
        }
    }
}
