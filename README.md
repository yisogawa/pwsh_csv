# PwshCsv

PowerShell CSV Serializer / Deserializer.

Standard `ConvertTo-Csv` / `ConvertFrom-Csv` cannot distinguish case-sensitive header names. This module provides `ConvertTo-CsCsv` and `ConvertFrom-CsCsv` as alternatives with full control over quoting and delimiters.

## Requirements

- Windows PowerShell 5.1 or PowerShell 7.x

## Installation

```powershell
Import-Module .\PwshCsv\PwshCsv.psd1
```

## ConvertTo-CsCsv

Converts `IDictionary` objects (e.g. `[ordered]@{}`) to CSV strings via pipeline.

```powershell
@(
    [ordered]@{ Name = 'Alice'; Age = '30' }
    [ordered]@{ Name = 'Bob'; Age = '25' }
) | ConvertTo-CsCsv
```

Output:

```
"Name","Age"
"Alice","30"
"Bob","25"
```

### Parameters

| Parameter | Type | Default | Description |
|---|---|---|---|
| `-NoHeader` | switch | `$false` | Skip header row |
| `-Delimiter` | char | `,` | Field delimiter |
| `-QuoteFields` | enum | `Always` | `Never` / `AsNeeded` / `Always` |

## ConvertFrom-CsCsv

Converts CSV strings to `OrderedDictionary` objects via pipeline.

```powershell
@('"Name","Age"', '"Alice","30"', '"Bob","25"') | ConvertFrom-CsCsv
```

### Parameters

| Parameter | Type | Default | Description |
|---|---|---|---|
| `-Header` | string[] | (none) | Column names. If omitted, the first CSV row is used as header |
| `-Delimiter` | char | `,` | Field delimiter |

## Features

- Case-sensitive header names
- RFC 4180 compliant CSV parsing
- Embedded newlines, quotes, and delimiters within quoted fields
- Pipeline streaming support
- Malformed CSV detection (e.g. `aaa,"bbb"ccc,`)
- Duplicate header name detection
- Automatic recognition of CRLF, LF, and CR line endings

## Known Limitations

- **`QuoteFields Never` can produce malformed CSV.**
  Values containing delimiters, quotes, or newlines are output as-is without escaping. Use `Never` only when you are certain the data does not contain special characters.

- **Extra fields in data rows are silently dropped.**
  If a data row contains more fields than the header defines, the extra fields are ignored. Missing fields are padded with empty strings.

- **Newlines in quoted fields during pipeline streaming.**
  PowerShell splits pipeline strings at line boundaries, losing the original line ending. The module joins fragments with `Environment.NewLine`. If a quoted field contains a newline, the restored value uses `Environment.NewLine` (CRLF on Windows) regardless of the original line ending.

## Testing

Requires [Pester](https://pester.dev/) v5.

```powershell
Invoke-Pester -Path ./Tests
```
