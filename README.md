# PwshCsv

PowerShell CSV Serializer / Deserializer.

Standard `ConvertTo-Csv` / `ConvertFrom-Csv` cannot distinguish case-sensitive header names. This module provides `Csv-Serialize` and `Csv-Deserialize` as alternatives with full control over quoting, delimiters, and newlines.

## Requirements

- Windows PowerShell 5.1 or PowerShell 7.x

## Installation

```powershell
Import-Module .\PwshCsv\PwshCsv.psd1
```

## Csv-Serialize

Converts `IDictionary` objects (e.g. `[ordered]@{}`) to CSV strings via pipeline.

```powershell
@(
    [ordered]@{ Name = 'Alice'; Age = '30' }
    [ordered]@{ Name = 'Bob'; Age = '25' }
) | Csv-Serialize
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
| `-NewLine` | enum | System default | `CR` / `LF` / `CRLF` |

## Csv-Deserialize

Converts CSV strings to `OrderedDictionary` objects via pipeline.

```powershell
@('"Name","Age"', '"Alice","30"', '"Bob","25"') | Csv-Deserialize
```

### Parameters

| Parameter | Type | Default | Description |
|---|---|---|---|
| `-Header` | string[] | (none) | Column names. If omitted, the first CSV row is used as header |
| `-Delimiter` | char | `,` | Field delimiter |
| `-NewLine` | enum | System default | `CR` / `LF` / `CRLF` - how to interpret newlines in streamed input |

## Features

- Case-sensitive header names
- RFC 4180 compliant CSV parsing
- Embedded newlines, quotes, and delimiters within quoted fields
- Pipeline streaming support
- Malformed CSV detection (e.g. `aaa,"bbb"ccc,`)

## Testing

Requires [Pester](https://pester.dev/) v5.

```powershell
Invoke-Pester -Path ./Tests
```
