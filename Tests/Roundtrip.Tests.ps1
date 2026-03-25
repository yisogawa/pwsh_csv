BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\PwshCsv\PwshCsv.psd1') -Force
}

Describe 'Roundtrip' {

    It 'serialize then deserialize preserves values' {
        $original = @(
            [ordered]@{ Name = 'Alice'; City = 'New York' }
            [ordered]@{ Name = 'Bob'; City = 'London' }
        )
        $csv = @($original | ConvertTo-CsCsv)
        $restored = @($csv | ConvertFrom-CsCsv)
        $restored.Count | Should -Be 2
        $restored[0]['Name'] | Should -Be 'Alice'
        $restored[0]['City'] | Should -Be 'New York'
        $restored[1]['Name'] | Should -Be 'Bob'
        $restored[1]['City'] | Should -Be 'London'
    }

    It 'roundtrip with special characters' {
        $original = @(
            [ordered]@{ A = 'has,comma'; B = 'has "quote"'; C = "has`nnewline" }
        )
        $csv = @($original | ConvertTo-CsCsv)
        $restored = @($csv | ConvertFrom-CsCsv)
        $restored.Count | Should -Be 1
        $restored[0]['A'] | Should -Be 'has,comma'
        $restored[0]['B'] | Should -Be 'has "quote"'
        $restored[0]['C'] | Should -Be "has`nnewline"
    }

    It 'roundtrip with QuoteFields AsNeeded' {
        $original = @(
            [ordered]@{ X = 'plain'; Y = 'has,comma' }
        )
        $csv = @($original | ConvertTo-CsCsv -QuoteFields AsNeeded)
        $restored = @($csv | ConvertFrom-CsCsv)
        $restored[0]['X'] | Should -Be 'plain'
        $restored[0]['Y'] | Should -Be 'has,comma'
    }

    It 'roundtrip preserves case-sensitive keys' {
        $original = @(
            [ordered]@{ camelCase = 'a'; PascalCase = 'b'; UPPER = 'c' }
        )
        $csv = @($original | ConvertTo-CsCsv)
        $restored = @($csv | ConvertFrom-CsCsv)
        $keys = @($restored[0].Keys)
        $keys[0] | Should -Be 'camelCase'
        $keys[1] | Should -Be 'PascalCase'
        $keys[2] | Should -Be 'UPPER'
    }

    It 'roundtrip with custom delimiter' {
        $original = @(
            [ordered]@{ A = '1'; B = '2' }
        )
        $csv = @($original | ConvertTo-CsCsv -Delimiter "`t")
        $restored = @($csv | ConvertFrom-CsCsv -Delimiter "`t")
        $restored[0]['A'] | Should -Be '1'
        $restored[0]['B'] | Should -Be '2'
    }

    It 'roundtrip with empty values' {
        $original = @(
            [ordered]@{ A = ''; B = 'x'; C = '' }
        )
        $csv = @($original | ConvertTo-CsCsv)
        $restored = @($csv | ConvertFrom-CsCsv)
        $restored[0]['A'] | Should -Be ''
        $restored[0]['B'] | Should -Be 'x'
        $restored[0]['C'] | Should -Be ''
    }

    It 'roundtrip with NoHeader and explicit Header' {
        $original = @(
            [ordered]@{ Name = 'Alice'; Age = '30' }
            [ordered]@{ Name = 'Bob'; Age = '25' }
        )
        $csv = @($original | ConvertTo-CsCsv -NoHeader)
        $restored = @($csv | ConvertFrom-CsCsv -Header @('Name','Age'))
        $restored.Count | Should -Be 2
        $restored[0]['Name'] | Should -Be 'Alice'
        $restored[1]['Age'] | Should -Be '25'
    }

    It 'roundtrip with non-string values' {
        $original = @(
            [ordered]@{ Num = 42; Flag = $true }
        )
        $csv = @($original | ConvertTo-CsCsv)
        $restored = @($csv | ConvertFrom-CsCsv)
        $restored[0]['Num'] | Should -Be '42'
        $restored[0]['Flag'] | Should -Be 'True'
    }
}
