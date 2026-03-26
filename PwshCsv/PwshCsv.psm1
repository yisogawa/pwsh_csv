if (-not ([System.Management.Automation.PSTypeName]'PwshCsv.CsvUtil').Type) {
    $source = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CsvCore.cs'))
    Add-Type -TypeDefinition $source -Language CSharp
}

Import-Module -Assembly ([PwshCsv.ConvertFromCsCsvCommand].Assembly)
