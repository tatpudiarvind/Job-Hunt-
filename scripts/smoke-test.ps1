$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5228'
function J($o) { $o | ConvertTo-Json -Depth 10 -Compress }
# The items of a list in an answer, also when there are none or the property is missing. Windows PowerShell hands a
# JSON array back as one object, so wrapping a call in @() would count an empty answer as one item.
function Items($value) { ,@($value | Where-Object { $null -ne $_ }) }
# Idempotency keys are global: a fixed key would replay the receipt of an earlier run instead of executing.
$key = "smoke-$([guid]::NewGuid().ToString('N'))"

Write-Host "health:" (Invoke-RestMethod "$base/health").phase
$status = Invoke-RestMethod "$base/api/auth/status"
Write-Host "configured:" $status.configured
if (-not $status.configured) { Invoke-RestMethod -Method Post "$base/api/auth/setup" -ContentType 'application/json' -Body (J @{username='arvind';password='correct-horse-battery-staple'}) | Out-Null }
$session = Invoke-RestMethod -Method Post "$base/api/auth/login" -ContentType 'application/json' -Body (J @{username='arvind';password='correct-horse-battery-staple'})
$h = @{ Authorization = "Bearer $($session.token)" }
Write-Host "logged in, expires" $session.expiresAt

try { Invoke-RestMethod "$base/api/jobs" | Out-Null; Write-Host "FAIL: unauthenticated jobs call succeeded" } catch { Write-Host "unauth jobs ->" $_.Exception.Response.StatusCode.value__ }

# A fresh install has no candidate profile: the API answers 404 until the user creates one.
try { Write-Host "profile:" (Invoke-RestMethod "$base/api/candidate-profile" -Headers $h).name }
catch { if ($_.Exception.Response.StatusCode.value__ -ne 404) { throw }; Write-Host "profile: none yet" }
$facts = Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)
Write-Host "facts:" $facts.Count

# A resume change quotes the resume on file and names verified facts, and a letter is written only from verified
# facts. A fresh install has neither, so the script does what a user would: it uploads a resume, reads it, accepts
# what the review proposes and verifies the skills. An install that already has a resume or facts is left as it is.
$settings = Invoke-RestMethod "$base/api/settings" -Headers $h
if (-not $settings.masterResumePath -and $facts.Count -eq 0) {
  Add-Type -AssemblyName System.IO.Compression
  Add-Type -AssemblyName System.Net.Http
  $paragraphs = 'Sample Candidate', 'Senior Software Engineer',
    'Senior software engineer with ten years of experience building .NET services on Azure for business customers.',
    'Skills', 'C#, .NET, Azure'
  $body = -join ($paragraphs | ForEach-Object { "<w:p><w:r><w:t>$([System.Security.SecurityElement]::Escape($_))</w:t></w:r></w:p>" })
  $parts = [ordered]@{
    '[Content_Types].xml' = '<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>'
    '_rels/.rels' = '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>'
    'word/document.xml' = "<?xml version=`"1.0`" encoding=`"UTF-8`" standalone=`"yes`"?><w:document xmlns:w=`"http://schemas.openxmlformats.org/wordprocessingml/2006/main`"><w:body>$body</w:body></w:document>"
  }
  $stream = New-Object System.IO.MemoryStream
  $zip = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create, $true)
  foreach ($name in $parts.Keys) { $writer = New-Object System.IO.StreamWriter($zip.CreateEntry($name).Open()); $writer.Write($parts[$name]); $writer.Dispose() }
  $zip.Dispose()

  $http = New-Object System.Net.Http.HttpClient
  $http.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $session.token)
  $form = New-Object System.Net.Http.MultipartFormDataContent
  $file = New-Object System.Net.Http.ByteArrayContent(, $stream.ToArray())
  $file.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse('application/vnd.openxmlformats-officedocument.wordprocessingml.document')
  $form.Add($file, 'file', 'smoke-test-resume.docx')
  $upload = $http.PostAsync("$base/api/settings/master-resume", $form).Result
  if (-not $upload.IsSuccessStatusCode) { throw "Resume upload failed: $([int]$upload.StatusCode) $($upload.Content.ReadAsStringAsync().Result)" }
  $http.Dispose()
  Write-Host "sample resume uploaded; facts after upload:" (Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)).Count

  $preview = Invoke-RestMethod -Method Post "$base/api/candidate-profile/import/preview" -Headers $h
  Write-Host "import preview:" (Items $preview.items).Count "item(s), read by" $preview.method "; facts after preview:" (Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)).Count
  $imported = Invoke-RestMethod -Method Post "$base/api/candidate-profile/import/confirm" -Headers $h -ContentType 'application/json' -Body (J @{
    previewId = $preview.previewId; acceptedItemIds = @(Items $preview.items | ForEach-Object { $_.id }); acceptedProfileFields = @('NAME', 'CURRENT_ROLE') })
  Write-Host "imported:" (Items $imported.created).Count "fact(s), of which verified:" (Items ($imported.created | Where-Object { $_.isVerified })).Count
  foreach ($skill in (Items ($imported.created | Where-Object { $_.factType -eq 'SKILL' }))) {
    Invoke-RestMethod -Method Post "$base/api/candidate-profile/facts/$($skill.id)/verify" -Headers $h | Out-Null
  }
  $facts = Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)
  Write-Host "verified by the user:" ((Items ($facts | Where-Object { $_.isVerified } | ForEach-Object { $_.name })) -join ',')
}

$job = Invoke-RestMethod -Method Post "$base/api/jobs" -Headers $h -ContentType 'application/json' -Body (J @{
  title='Senior Software Engineer'; company='Demo Software GmbH'; location='Germany'; source='MANUAL';
  description='We are looking for a senior engineer with C#, .NET and Azure. Kubernetes is nice to have.'
})
Write-Host "job created:" $job.id $job.status

$analyzed = Invoke-RestMethod -Method Post "$base/api/jobs/$($job.id)/analyze" -Headers $h
Write-Host "analyzed status:" $analyzed.job.status "score:" $analyzed.job.match.score "matched:" ($analyzed.job.match.matchedSkills -join ',') "missing:" ($analyzed.job.match.missingSkills -join ',')
Write-Host "tool calls:" ($analyzed.run.toolCalls | ForEach-Object { $_.toolName }) -join ','

$prepared = Invoke-RestMethod -Method Post "$base/api/jobs/$($job.id)/prepare" -Headers $h
Write-Host "resume changes:" (Items $prepared.resume.changes).Count "approval:" $prepared.resumeApproval.id $prepared.resumeApproval.status
Write-Host "cover letter:" $prepared.coverLetter.subject
foreach ($note in (Items $prepared.notes)) { Write-Host "note:" $note }
if (-not $prepared.resumeApproval) {
  throw "No resume change was proposed, so there is no approval to test. A change needs a master resume and verified facts: see the notes above."
}
Write-Host "evidence:" ((Items ($prepared.resume.changes | ForEach-Object { $_.evidence })) -join ',')

$apps = Items (Invoke-RestMethod "$base/api/applications" -Headers $h)
Write-Host "application status:" ($apps | Where-Object { $_.jobId -eq $job.id }).status

# Execute before approval -> should be blocked (409)
try { Invoke-RestMethod -Method Post "$base/api/approvals/$($prepared.resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key}) | Out-Null; Write-Host "FAIL: executed without approval" }
catch { Write-Host "execute before approve ->" $_.Exception.Response.StatusCode.value__ }

$approved = Invoke-RestMethod -Method Post "$base/api/approvals/$($prepared.resumeApproval.id)/approve" -Headers $h -ContentType 'application/json' -Body (J @{note='ok'})
Write-Host "approval now:" $approved.status

$receipt = Invoke-RestMethod -Method Post "$base/api/approvals/$($prepared.resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key})
Write-Host "receipt:" $receipt.result $receipt.mode "-" $receipt.message
$receipt2 = Invoke-RestMethod -Method Post "$base/api/approvals/$($prepared.resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key})
Write-Host "idempotent same receipt:" ($receipt.id -eq $receipt2.id)

$dash = Invoke-RestMethod "$base/api/dashboard" -Headers $h
Write-Host "dashboard:" (J $dash)
$audit = Invoke-RestMethod "$base/api/audit-logs" -Headers $h
Write-Host "audit events:" $audit.Count ":" (($audit | ForEach-Object { $_.action } | Select-Object -Unique) -join ',')
Invoke-RestMethod -Method Post "$base/api/auth/logout" -Headers $h | Out-Null
try { Invoke-RestMethod "$base/api/jobs" -Headers $h | Out-Null; Write-Host "FAIL: token still valid after logout" } catch { Write-Host "after logout ->" $_.Exception.Response.StatusCode.value__ }
