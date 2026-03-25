BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\PwshCsv\PwshCsv.psd1') -Force
}

Describe 'ConvertTo-CsCsv' {

    It 'serializes a single row with header' {
        $d = [ordered]@{ Name = 'Alice'; Age = '30' }
        $result = @($d | ConvertTo-CsCsv)
        $result.Count | Should -Be 2
        $result[0] | Should -Be '"Name","Age"'
        $result[1] | Should -Be '"Alice","30"'
    }

    It 'serializes multiple rows with header only once' {
        $rows = @(
            [ordered]@{ A = '1'; B = '2' }
            [ordered]@{ A = '3'; B = '4' }
            [ordered]@{ A = '5'; B = '6' }
        )
        $result = @($rows | ConvertTo-CsCsv)
        $result.Count | Should -Be 4
        $result[0] | Should -Be '"A","B"'
    }

    It 'suppresses header with -NoHeader' {
        $d = [ordered]@{ X = 'val' }
        $result = @($d | ConvertTo-CsCsv -NoHeader)
        $result.Count | Should -Be 1
        $result[0] | Should -Be '"val"'
    }

    It 'uses QuoteFields Always by default' {
        $d = [ordered]@{ A = 'simple' }
        $result = @($d | ConvertTo-CsCsv -NoHeader)
        $result[0] | Should -Be '"simple"'
    }

    It 'uses QuoteFields Never' {
        $d = [ordered]@{ A = 'simple' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields Never)
        $result[0] | Should -Be 'simple'
    }

    It 'uses QuoteFields AsNeeded without special chars' {
        $d = [ordered]@{ A = 'plain' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields AsNeeded)
        $result[0] | Should -Be 'plain'
    }

    It 'uses QuoteFields AsNeeded with delimiter in value' {
        $d = [ordered]@{ A = 'a,b' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields AsNeeded)
        $result[0] | Should -Be '"a,b"'
    }

    It 'uses QuoteFields AsNeeded with quote in value' {
        $d = [ordered]@{ A = 'say "hi"' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields AsNeeded)
        $result[0] | Should -Be '"say ""hi"""'
    }

    It 'uses QuoteFields AsNeeded with newline in value' {
        $d = [ordered]@{ A = "line1`nline2" }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields AsNeeded)
        $result[0] | Should -Be "`"line1`nline2`""
    }

    It 'handles empty field value' {
        $d = [ordered]@{ A = ''; B = 'x' }
        $result = @($d | ConvertTo-CsCsv -NoHeader)
        $result[0] | Should -Be '"","x"'
    }

    It 'handles null field value' {
        $d = [ordered]@{ A = $null; B = 'x' }
        $result = @($d | ConvertTo-CsCsv -NoHeader)
        $result[0] | Should -Be '"","x"'
    }

    It 'uses custom delimiter' {
        $d = [ordered]@{ A = '1'; B = '2' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -Delimiter "`t")
        $result[0] | Should -Be "`"1`"`t`"2`""
    }

    It 'preserves column order from OrderedDictionary' {
        $d = [ordered]@{ Zulu = '1'; Alpha = '2'; Mike = '3' }
        $result = @($d | ConvertTo-CsCsv)
        $result[0] | Should -Be '"Zulu","Alpha","Mike"'
    }

    It 'preserves case-sensitive header names' {
        $d = [ordered]@{ camelCase = 'a'; PascalCase = 'b'; UPPER = 'c' }
        $result = @($d | ConvertTo-CsCsv)
        $result[0] | Should -Be '"camelCase","PascalCase","UPPER"'
    }

    It 'uses first row keys for all subsequent rows' {
        $rows = @(
            [ordered]@{ A = '1'; B = '2' }
            [ordered]@{ A = '3'; B = '4'; C = '5' }
        )
        $result = @($rows | ConvertTo-CsCsv -NoHeader)
        $result.Count | Should -Be 2
        $result[1] | Should -Be '"3","4"'
    }

    It 'handles non-string values (int, bool)' {
        $d = [ordered]@{ Num = 42; Flag = $true }
        $result = @($d | ConvertTo-CsCsv -NoHeader)
        $result[0] | Should -Be '"42","True"'
    }

    It 'QuoteFields Never outputs raw values including special chars' {
        $d = [ordered]@{ A = 'has,comma'; B = 'has "quote"' }
        $result = @($d | ConvertTo-CsCsv -NoHeader -QuoteFields Never)
        # Never mode outputs raw values without escaping (potentially malformed CSV)
        $result[0] | Should -Be 'has,comma,has "quote"'
    }
}
