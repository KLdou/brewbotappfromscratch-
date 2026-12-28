function Write-RedactedLog([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $continuationQuote = [char]0
    $awaitingConnectionValue = $false

    function Find-UnclosedQuote([string]$Text) {
        $quote = [char]0
        $index = 0
        while ($index -lt $Text.Length) {
            $character = $Text[$index]
            if ($quote -eq [char]0) {
                if ($character -eq '"' -or $character -eq "'") {
                    $quote = $character
                }
            }
            elseif ($character -eq $quote) {
                if ($index + 1 -lt $Text.Length -and $Text[$index + 1] -eq $quote) {
                    $index++
                }
                else {
                    $quote = [char]0
                }
            }
            $index++
        }
        return $quote
    }

    Get-Content -LiteralPath $Path | ForEach-Object {
        $line = [string]$_
        if ($continuationQuote -ne [char]0) {
            $cursor = 0
            $closed = $false
            while ($cursor -lt $line.Length) {
                if ($line[$cursor] -eq $continuationQuote) {
                    if ($cursor + 1 -lt $line.Length -and $line[$cursor + 1] -eq $continuationQuote) {
                        $cursor += 2
                        continue
                    }
                    $cursor++
                    $closed = $true
                    break
                }
                $cursor++
            }

            if (-not $closed) {
                Write-Output '[REDACTED]'
                return
            }
            $continuationQuote = [char]0
            $remaining = $line.Substring($cursor)
            if ($remaining -notmatch '^\s*(?:;|$)') {
                Write-Output '[REDACTED]'
                return
            }
            $line = '[REDACTED]' + $remaining
        }

        $connectionSetting = [regex]::Match(
            $line,
            '(?i)(BREWBOT_TEST_(?:ADMIN|RUNTIME|READ)_CONNECTION\s*[:=]\s*)'
        )
        if ($awaitingConnectionValue) {
            $awaitingConnectionValue = $false
            $continuationQuote = Find-UnclosedQuote $line
            Write-Output '[REDACTED]'
            return
        }
        if ($connectionSetting.Success) {
            $valueStart = $connectionSetting.Index + $connectionSetting.Length
            $connectionValue = $line.Substring($valueStart)
            $continuationQuote = Find-UnclosedQuote $line
            $awaitingConnectionValue = $connectionValue.Length -eq 0
            Write-Output ($connectionSetting.Value + '[REDACTED]')
            return
        }

        $remaining = $line
        $redactedLine = [System.Text.StringBuilder]::new()
        while ($remaining.Length -gt 0) {
            $credential = [regex]::Match($remaining, '(?i)(password|username)(\s*=\s*)')
            if (-not $credential.Success) {
                [void]$redactedLine.Append($remaining)
                break
            }

            [void]$redactedLine.Append($remaining.Substring(0, $credential.Index + $credential.Length))
            [void]$redactedLine.Append('[REDACTED]')
            $valueStart = $credential.Index + $credential.Length
            $quote = [char]0
            if ($valueStart -lt $remaining.Length -and ($remaining[$valueStart] -eq '"' -or $remaining[$valueStart] -eq "'")) {
                $quote = $remaining[$valueStart]
            }

            if ($quote -ne [char]0) {
                $cursor = $valueStart + 1
                $closed = $false
                while ($cursor -lt $remaining.Length) {
                    if ($remaining[$cursor] -eq $quote) {
                        if ($cursor + 1 -lt $remaining.Length -and $remaining[$cursor + 1] -eq $quote) {
                            $cursor += 2
                            continue
                        }
                        $cursor++
                        $closed = $true
                        break
                    }
                    $cursor++
                }

                if (-not $closed) {
                    $continuationQuote = $quote
                    break
                }
                $suffix = $remaining.Substring($cursor)
                if ($suffix -notmatch '^\s*(?:;|$)') {
                    break
                }
                $remaining = $suffix
                continue
            }

            $separator = $remaining.IndexOf(';', $valueStart)
            $quoteIndex = $remaining.IndexOfAny([char[]]@('"', "'"), $valueStart)
            if ($quoteIndex -ge 0 -and ($separator -lt 0 -or $quoteIndex -lt $separator)) {
                break
            }
            if ($separator -lt 0) {
                break
            }

            [void]$redactedLine.Append($remaining.Substring($separator, 1))
            $remaining = $remaining.Substring($separator + 1)
        }

        Write-Output $redactedLine.ToString()
    }
}
