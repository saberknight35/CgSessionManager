# PreToolUse (Write|Edit): blocks code that SPECIFICATION.md sections 3, 6 and 7 forbid.
# The one exception is ExecuteScript in SiteDeleter.cs, for bulk delete (Docs/BULK_DELETE_SPEC.md section 6).
# Exit 2 = block, and stderr is shown to Claude. Patterns live in forbidden-apis.txt.
$ErrorActionPreference = 'Stop'
$reader = New-Object IO.StreamReader([Console]::OpenStandardInput(), [Text.Encoding]::UTF8)
$call = $reader.ReadToEnd() | ConvertFrom-Json

if ($call.tool_input.file_path -notmatch '\.(cs|xaml|csproj|props|targets|js)$') { exit 0 }

$text = "$($call.tool_input.content)$($call.tool_input.new_string)"
$patterns = Get-Content (Join-Path $PSScriptRoot 'forbidden-apis.txt') | Where-Object { $_ }
if ($call.tool_input.file_path -match '[\\/]src[\\/]SessionManager\.Windows[\\/]SiteDeleter\.cs$') {
    $patterns = $patterns | Where-Object { $_ -ne 'ExecuteScript' }
}
$hits = @($patterns | Where-Object { $text -match $_ })
if ($hits.Count -eq 0) { exit 0 }

[Console]::Error.WriteLine("Blocked by project rule: $($hits -join ', '). The app must not read cookies/tokens, inject scripts, bridge to the page, intercept traffic, automate the browser or call private endpoints (Docs/SPECIFICATION.md 3, 6, 7; Docs/BULK_DELETE_SPEC.md 6). Do not work around this; ask the user.")
exit 2
