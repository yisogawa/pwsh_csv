if (-not ([System.Management.Automation.PSTypeName]'PwshCsv.CsvUtil').Type) {
    $source = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CsvCore.cs'))
    Add-Type -TypeDefinition $source -Language CSharp
}

function ConvertTo-CsCsv {
    [CmdletBinding()]
    param(
        [Parameter(ValueFromPipeline=$true)]
        [System.Collections.IDictionary]$InputObject,

        [switch]$NoHeader,

        [char]$Delimiter = ',',

        [PwshCsv.QuoteFieldsMode]$QuoteFields = [PwshCsv.QuoteFieldsMode]::Always
    )
    begin {
        $engine = New-Object PwshCsv.CsvSerializerEngine
        $engine.NoHeader = $NoHeader.IsPresent
        $engine.Delimiter = $Delimiter
        $engine.QuoteFields = $QuoteFields
    }
    process {
        if ($null -eq $InputObject) { return }
        foreach ($line in $engine.ProcessRecord($InputObject)) {
            $line
        }
    }
    end {}
}

function ConvertFrom-CsCsv {
    [CmdletBinding()]
    param(
        [Parameter(ValueFromPipeline=$true)]
        [string]$InputObject,

        [string[]]$Header,

        [char]$Delimiter = ','
    )
    begin {
        $engine = New-Object PwshCsv.CsvDeserializerEngine
        $engine.Delimiter = $Delimiter
        if ($PSBoundParameters.ContainsKey('Header')) {
            $engine.ExplicitHeader = $Header
        }
    }
    process {
        if ($null -eq $InputObject) { return }
        try {
            foreach ($row in $engine.ProcessRecord($InputObject)) {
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

Export-ModuleMember -Function @('ConvertTo-CsCsv', 'ConvertFrom-CsCsv')
