BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\PwshCsv\PwshCsv.psd1') -Force
}

Describe 'Csv-Deserialize' {

    It 'deserializes header + one data row' {
        $lines = @('Name,Age', 'Alice,30')
        $result = @($lines | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['Name'] | Should -Be 'Alice'
        $result[0]['Age'] | Should -Be '30'
    }

    It 'deserializes multiple data rows' {
        $lines = @('A,B', '1,2', '3,4', '5,6')
        $result = @($lines | Csv-Deserialize)
        $result.Count | Should -Be 3
        $result[2]['A'] | Should -Be '5'
    }

    It 'uses explicit Header parameter' {
        $lines = @('val1,val2')
        $result = @($lines | Csv-Deserialize -Header @('ColA','ColB'))
        $result.Count | Should -Be 1
        $result[0]['ColA'] | Should -Be 'val1'
        $result[0]['ColB'] | Should -Be 'val2'
    }

    It 'handles quoted fields' {
        $lines = @('"A","B"', '"hello","world"')
        $result = @($lines | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['A'] | Should -Be 'hello'
    }

    It 'handles embedded quote in quoted field' {
        $lines = @('A', '"say ""hello"""')
        $result = @($lines | Csv-Deserialize)
        $result[0]['A'] | Should -Be 'say "hello"'
    }

    It 'handles embedded delimiter in quoted field' {
        $lines = @('A,B', '"a,b",c')
        $result = @($lines | Csv-Deserialize)
        $result[0]['A'] | Should -Be 'a,b'
        $result[0]['B'] | Should -Be 'c'
    }

    It 'handles empty fields' {
        $lines = @('A,B,C', 'x,,z')
        $result = @($lines | Csv-Deserialize)
        $result[0]['B'] | Should -Be ''
    }

    It 'handles embedded newline in quoted field via streaming' {
        # Simulate a quoted field containing a newline split across pipeline strings
        $lines = @('A,B', '"line1', 'line2",val')
        $result = @($lines | Csv-Deserialize -NewLine LF)
        $result.Count | Should -Be 1
        $result[0]['A'] | Should -Be "line1`nline2"
        $result[0]['B'] | Should -Be 'val'
    }

    It 'throws on malformed CSV: quote in unquoted field' {
        $lines = @('A', 'aa"bb')
        { $lines | Csv-Deserialize | Out-Null } | Should -Throw '*Malformed CSV*'
    }

    It 'throws on malformed CSV: chars after closing quote' {
        $lines = @('A,B', '"aaa"bbb,ccc')
        { $lines | Csv-Deserialize | Out-Null } | Should -Throw '*Malformed CSV*'
    }

    It 'throws on unterminated quoted field at end of input' {
        $lines = @('A', '"unterminated')
        { $lines | Csv-Deserialize | Out-Null } | Should -Throw '*unterminated*'
    }

    It 'handles streaming: row split across fragments' {
        # Two fragments that together form header + one data row
        $lines = @('A,B', '1,2')
        $result = @($lines | Csv-Deserialize)
        $result.Count | Should -Be 1
    }

    It 'uses custom delimiter' {
        $lines = @('A|B', '1|2')
        $result = @($lines | Csv-Deserialize -Delimiter '|')
        $result[0]['A'] | Should -Be '1'
        $result[0]['B'] | Should -Be '2'
    }

    It 'outputs OrderedDictionary' {
        $lines = @('A,B', '1,2')
        $result = @($lines | Csv-Deserialize)
        $result[0].GetType().FullName | Should -Be 'System.Collections.Specialized.OrderedDictionary'
    }

    It 'preserves column order' {
        $lines = @('Zulu,Alpha,Mike', 'z,a,m')
        $result = @($lines | Csv-Deserialize)
        $keys = @($result[0].Keys)
        $keys[0] | Should -Be 'Zulu'
        $keys[1] | Should -Be 'Alpha'
        $keys[2] | Should -Be 'Mike'
    }

    It 'preserves case-sensitive header names' {
        $lines = @('camelCase,PascalCase,UPPER', 'a,b,c')
        $result = @($lines | Csv-Deserialize)
        $keys = @($result[0].Keys)
        $keys[0] | Should -Be 'camelCase'
        $keys[1] | Should -Be 'PascalCase'
        $keys[2] | Should -Be 'UPPER'
    }

    It 'does not produce phantom row from trailing newline' {
        # Trailing newline should not produce an extra empty row
        $lines = @('A', 'val', '')
        $result = @($lines | Csv-Deserialize)
        $result.Count | Should -Be 1
    }

    It 'pads missing fields with empty string' {
        $lines = @('A,B,C', '1')
        $result = @($lines | Csv-Deserialize)
        $result[0]['B'] | Should -Be ''
        $result[0]['C'] | Should -Be ''
    }

    It 'parses single string with LF newlines without explicit -NewLine' {
        $csv = "Name,Age`nAlice,30"
        $result = @($csv | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['Name'] | Should -Be 'Alice'
        $result[0]['Age'] | Should -Be '30'
    }

    It 'parses single string with CR newlines without explicit -NewLine' {
        $csv = "Name,Age`rAlice,30"
        $result = @($csv | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['Name'] | Should -Be 'Alice'
        $result[0]['Age'] | Should -Be '30'
    }

    It 'parses single string with CRLF newlines without explicit -NewLine' {
        $csv = "Name,Age`r`nAlice,30"
        $result = @($csv | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['Name'] | Should -Be 'Alice'
        $result[0]['Age'] | Should -Be '30'
    }

    It 'parses multi-row single string with embedded newlines' {
        $csv = "A,B`n1,2`n3,4`n5,6"
        $result = @($csv | Csv-Deserialize)
        $result.Count | Should -Be 3
        $result[0]['A'] | Should -Be '1'
        $result[2]['B'] | Should -Be '6'
    }

    It 'handles quoted field with newline in single string input' {
        $csv = "`"Name`",`"Val`"`r`n`"Alice`",`"line1`nline2`""
        $result = @($csv | Csv-Deserialize)
        $result.Count | Should -Be 1
        $result[0]['Val'] | Should -Be "line1`nline2"
    }
}
