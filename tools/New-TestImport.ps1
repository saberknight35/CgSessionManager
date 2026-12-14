<#
Makes a small import file from the links of test chats, for testing bulk delete (T13) without a new export.
Every chat is written as one without a project, so that the app has to find out on the site that a chat is in one.
Use it only with chats that may be deleted.
#>
param([string]$Folder = (Join-Path $HOME 'CgSessionManagerTest'))
$ErrorActionPreference = 'Stop'

$chats = @()
Write-Host 'Paste the link of one test chat at a time and press Enter. Press Enter without a link when you are done.'
while ($true) {
    $link = (Read-Host "Link $($chats.Count + 1)").Trim()
    if (-not $link) { break }
    if ($link -notmatch '^https://chatgpt\.com/(?:g/[^/]+/)?c/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})/?(?:[?#].*)?$') {
        Write-Host 'This is not the link of a chat. Copy it from the address bar of your browser.'
        continue
    }

    $id = $Matches[1]
    if ($chats.id -contains $id) { Write-Host 'This chat is already in the list.'; continue }
    $name = (Read-Host '  A name for it in the app').Trim()
    if (-not $name) { $name = "Test chat $($chats.Count + 1)" }
    $time = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $chats += [ordered]@{
        id = $id; conversation_id = $id; title = $name; create_time = $time; update_time = $time
        conversation_template_id = $null; is_archived = $false; current_node = 'message'
        mapping = [ordered]@{
            message = [ordered]@{
                id = 'message'; parent = $null; children = @()
                message = [ordered]@{
                    id = 'message'; author = @{ role = 'user' }; create_time = $time; recipient = 'all'; metadata = @{}
                    content = [ordered]@{ content_type = 'text'; parts = @('Test chat') }
                }
            }
        }
    }
}

if ($chats.Count -eq 0) { Write-Host 'No file was made.'; exit 1 }
$null = New-Item -ItemType Directory -Force $Folder
$file = Join-Path $Folder 'conversations.json'
[IO.File]::WriteAllText($file, (ConvertTo-Json @($chats) -Depth 10))
Write-Host "`nMade $file with $($chats.Count) chats. Start the app with:"
Write-Host "dotnet run --project src/SessionManager.Windows -- --data-folder `"$Folder`""
