BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\PwshCsv\PwshCsv.psd1') -Force
}

Describe 'ConvertFrom-CsCsv' {

    Context 'Basic parsing' {

        It 'deserializes header + one data row' {
            $lines = @('Name,Age', 'Alice,30')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['Name'] | Should -Be 'Alice'
            $result[0]['Age'] | Should -Be '30'
        }

        It 'deserializes multiple data rows' {
            $lines = @('A,B', '1,2', '3,4', '5,6')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 3
            $result[2]['A'] | Should -Be '5'
        }

        It 'uses explicit Header parameter' {
            $lines = @('val1,val2')
            $result = @($lines | ConvertFrom-CsCsv -Header @('ColA','ColB'))
            $result.Count | Should -Be 1
            $result[0]['ColA'] | Should -Be 'val1'
            $result[0]['ColB'] | Should -Be 'val2'
        }

        It 'outputs OrderedDictionary' {
            $lines = @('A,B', '1,2')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0].GetType().FullName | Should -Be 'System.Collections.Specialized.OrderedDictionary'
        }

        It 'preserves column order' {
            $lines = @('Zulu,Alpha,Mike', 'z,a,m')
            $result = @($lines | ConvertFrom-CsCsv)
            $keys = @($result[0].Keys)
            $keys[0] | Should -Be 'Zulu'
            $keys[1] | Should -Be 'Alpha'
            $keys[2] | Should -Be 'Mike'
        }

        It 'preserves case-sensitive header names' {
            $lines = @('camelCase,PascalCase,UPPER', 'a,b,c')
            $result = @($lines | ConvertFrom-CsCsv)
            $keys = @($result[0].Keys)
            $keys[0] | Should -Be 'camelCase'
            $keys[1] | Should -Be 'PascalCase'
            $keys[2] | Should -Be 'UPPER'
        }

        It 'uses custom delimiter' {
            $lines = @('A|B', '1|2')
            $result = @($lines | ConvertFrom-CsCsv -Delimiter '|')
            $result[0]['A'] | Should -Be '1'
            $result[0]['B'] | Should -Be '2'
        }
    }

    Context 'Quoted fields' {

        It 'handles quoted fields' {
            $lines = @('"A","B"', '"hello","world"')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['A'] | Should -Be 'hello'
        }

        It 'handles embedded quote in quoted field' {
            $lines = @('A', '"say ""hello"""')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['A'] | Should -Be 'say "hello"'
        }

        It 'handles embedded delimiter in quoted field' {
            $lines = @('A,B', '"a,b",c')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['A'] | Should -Be 'a,b'
            $result[0]['B'] | Should -Be 'c'
        }

        It 'handles field value consisting entirely of escaped quotes' {
            $lines = @('A', '""""""')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['A'] | Should -Be '""'
        }

        It 'handles empty quoted field' {
            $lines = @('A,B', '"",x')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['A'] | Should -Be ''
            $result[0]['B'] | Should -Be 'x'
        }

        It 'handles custom delimiter inside quoted field' {
            $lines = @('A|B', '"x|y"|z')
            $result = @($lines | ConvertFrom-CsCsv -Delimiter '|')
            $result[0]['A'] | Should -Be 'x|y'
            $result[0]['B'] | Should -Be 'z'
        }
    }

    Context 'Empty and missing fields' {

        It 'handles empty fields' {
            $lines = @('A,B,C', 'x,,z')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['B'] | Should -Be ''
        }

        It 'pads missing fields with empty string' {
            $lines = @('A,B,C', '1')
            $result = @($lines | ConvertFrom-CsCsv)
            $result[0]['B'] | Should -Be ''
            $result[0]['C'] | Should -Be ''
        }

        It 'does not produce phantom row from trailing newline' {
            $lines = @('A', 'val', '')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
        }

        It 'handles empty pipeline input' {
            $result = @(@() | ConvertFrom-CsCsv)
            $result.Count | Should -Be 0
        }

        It 'handles header-only CSV with no data rows' {
            $lines = @('A,B')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 0
        }

        It 'handles single-column CSV' {
            $lines = @('Name', 'Alice', 'Bob')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 2
            $result[0]['Name'] | Should -Be 'Alice'
            $result[1]['Name'] | Should -Be 'Bob'
        }

        It 'handles single empty string input' {
            $result = @(@('') | ConvertFrom-CsCsv)
            $result.Count | Should -Be 0
        }

        It 'silently drops extra fields beyond header count' {
            $lines = @('A,B', '1,2,3,4')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['A'] | Should -Be '1'
            $result[0]['B'] | Should -Be '2'
            $result[0].Keys.Count | Should -Be 2
        }
    }

    Context 'Newline handling in single strings' {

        It 'parses single string with LF newlines' {
            $csv = "Name,Age`nAlice,30"
            $result = @($csv | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['Name'] | Should -Be 'Alice'
            $result[0]['Age'] | Should -Be '30'
        }

        It 'parses single string with CR newlines' {
            $csv = "Name,Age`rAlice,30"
            $result = @($csv | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['Name'] | Should -Be 'Alice'
            $result[0]['Age'] | Should -Be '30'
        }

        It 'parses single string with CRLF newlines' {
            $csv = "Name,Age`r`nAlice,30"
            $result = @($csv | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['Name'] | Should -Be 'Alice'
            $result[0]['Age'] | Should -Be '30'
        }

        It 'parses multi-row single string with embedded newlines' {
            $csv = "A,B`n1,2`n3,4`n5,6"
            $result = @($csv | ConvertFrom-CsCsv)
            $result.Count | Should -Be 3
            $result[0]['A'] | Should -Be '1'
            $result[2]['B'] | Should -Be '6'
        }

        It 'handles quoted field with newline in single string input' {
            $csv = "`"Name`",`"Val`"`r`n`"Alice`",`"line1`nline2`""
            $result = @($csv | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['Val'] | Should -Be "line1`nline2"
        }
    }

    Context 'Streaming (pipeline fragments)' {

        It 'handles embedded newline in quoted field via streaming' {
            $lines = @('A,B', '"line1', 'line2",val')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
            $result[0]['A'] | Should -Be "line1$([Environment]::NewLine)line2"
            $result[0]['B'] | Should -Be 'val'
        }

        It 'handles row split across fragments' {
            $lines = @('A,B', '1,2')
            $result = @($lines | ConvertFrom-CsCsv)
            $result.Count | Should -Be 1
        }
    }

    Context 'Error handling' {

        It 'throws on malformed CSV: quote in unquoted field' {
            $lines = @('A', 'aa"bb')
            { $lines | ConvertFrom-CsCsv | Out-Null } | Should -Throw '*Malformed CSV*'
        }

        It 'throws on malformed CSV: chars after closing quote' {
            $lines = @('A,B', '"aaa"bbb,ccc')
            { $lines | ConvertFrom-CsCsv | Out-Null } | Should -Throw '*Malformed CSV*'
        }

        It 'throws on unterminated quoted field at end of input' {
            $lines = @('A', '"unterminated')
            { $lines | ConvertFrom-CsCsv | Out-Null } | Should -Throw '*unterminated*'
        }

        It 'throws on duplicate header names in CSV' {
            $lines = @('A,B,A', '1,2,3')
            { $lines | ConvertFrom-CsCsv | Out-Null } | Should -Throw '*Duplicate header*'
        }

        It 'throws on duplicate explicit Header parameter' {
            $lines = @('1,2,3')
            { $lines | ConvertFrom-CsCsv -Header @('X','Y','X') | Out-Null } | Should -Throw '*Duplicate header*'
        }

        It 'throws FormatException during process block as PowerShell error' {
            # Malformed CSV triggers error in process (not end) block
            $lines = @('A', 'x"y')
            $threw = $false
            try {
                $lines | ConvertFrom-CsCsv | Out-Null
            } catch {
                $threw = $true
                $_.FullyQualifiedErrorId | Should -BeLike 'CsvFormatError*'
            }
            $threw | Should -Be $true
        }
    }
}
