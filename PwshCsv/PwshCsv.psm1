if (-not ([System.Management.Automation.PSTypeName]'PwshCsv.CsvUtil').Type) {
    $source = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CsvCore.cs'))
    Add-Type -TypeDefinition $source -Language CSharp
}

function Csv-Serialize {
    [CmdletBinding()]
    param(
        [Parameter(ValueFromPipeline=$true)]
        [System.Collections.IDictionary]$InputObject,

        [switch]$NoHeader,

        [char]$Delimiter = ',',

        [PwshCsv.QuoteFieldsMode]$QuoteFields = [PwshCsv.QuoteFieldsMode]::Always,

        [PwshCsv.NewLineType]$NewLine
    )
    begin {
        $engine = New-Object PwshCsv.CsvSerializerEngine
        $engine.NoHeader = $NoHeader.IsPresent
        $engine.Delimiter = $Delimiter
        $engine.QuoteFields = $QuoteFields
        if ($PSBoundParameters.ContainsKey('NewLine')) {
            $engine.NewLine = [PwshCsv.CsvUtil]::ResolveNewLine($NewLine)
        } else {
            $engine.NewLine = [System.Environment]::NewLine
        }
    }
    process {
        if ($null -eq $InputObject) { return }
        foreach ($line in $engine.ProcessRecord($InputObject)) {
            $line
        }
    }
    end {}
}

function Csv-Deserialize {
    [CmdletBinding()]
    param(
        [Parameter(ValueFromPipeline=$true)]
        [string]$InputObject,

        [string[]]$Header,

        [char]$Delimiter = ',',

        [PwshCsv.NewLineType]$NewLine
    )
    begin {
        $engine = New-Object PwshCsv.CsvDeserializerEngine
        $engine.Delimiter = $Delimiter
        if ($PSBoundParameters.ContainsKey('Header')) {
            $engine.ExplicitHeader = $Header
        }
        if ($PSBoundParameters.ContainsKey('NewLine')) {
            $engine.NewLine = [PwshCsv.CsvUtil]::ResolveNewLine($NewLine)
        } else {
            $engine.NewLine = [System.Environment]::NewLine
        }
    }
    process {
        if ($null -eq $InputObject) { return }
        foreach ($row in $engine.ProcessRecord($InputObject)) {
            $row
        }
    }
    end {
        try {
            foreach ($row in $engine.Flush()) {
                $row
            }
        } catch [System.FormatException] {
            $er = New-Object System.Management.Automation.ErrorRecord(
                $_.Exception,
                'CsvFormatError',
                [System.Management.Automation.ErrorCategory]::InvalidData,
                $null
            )
            $PSCmdlet.ThrowTerminatingError($er)
        }
    }
}

Export-ModuleMember -Function @('Csv-Serialize', 'Csv-Deserialize')
