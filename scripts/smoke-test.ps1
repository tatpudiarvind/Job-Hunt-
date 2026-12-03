$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5228'
function J($o) { $o | ConvertTo-Json -Depth 10 -Compress }
# The items of a list in an answer, also when there are none or the property is missing. Windows PowerShell hands a
# JSON array back as one object, so wrapping a call in @() would count an empty answer as one item.
function Items($value) { ,@($value | Where-Object { $null -ne $_ }) }
# The status a request is refused with, or 200 when it is not refused.
function StatusOf([scriptblock]$request) {
  try { & $request | Out-Null; return 200 }
  catch { $response = $_.Exception.Response; if ($null -eq $response) { throw }; return [int]$response.StatusCode }
}
# A check that does not hold stops the script, so a run that reaches the end has proved every one of them.
function Expect([string]$what, $actual, $expected) {
  if ($actual -ne $expected) { throw "FAIL: $what -> $actual, expected $expected" }
  Write-Host "$what ->" $actual
}
# Idempotency keys are global: a fixed key would replay the receipt of an earlier run instead of executing.
$key = "smoke-$([guid]::NewGuid().ToString('N'))"
# The figures checked at the end are of the jobs this run finds, so data an earlier version wrote does not count.
$runStarted = [DateTimeOffset]::UtcNow.AddMinutes(-1).ToString('o')

Expect 'health' (Invoke-RestMethod "$base/health").status 'ok'
$status = Invoke-RestMethod "$base/api/auth/status"
Write-Host "configured:" $status.configured
if (-not $status.configured) { Invoke-RestMethod -Method Post "$base/api/auth/setup" -ContentType 'application/json' -Body (J @{username='jordan';password='correct-horse-battery-staple'}) | Out-Null }
$session = Invoke-RestMethod -Method Post "$base/api/auth/login" -ContentType 'application/json' -Body (J @{username='jordan';password='correct-horse-battery-staple'})
$h = @{ Authorization = "Bearer $($session.token)" }
Write-Host "logged in, expires" $session.expiresAt

Expect 'jobs without a session' (StatusOf { Invoke-RestMethod "$base/api/jobs" }) 401

# A fresh install has no candidate profile: the API answers 404 until the user creates one.
try { Write-Host "profile:" (Invoke-RestMethod "$base/api/candidate-profile" -Headers $h).name }
catch { if ($_.Exception.Response.StatusCode.value__ -ne 404) { throw }; Write-Host "profile: none yet" }
$facts = Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)
Write-Host "facts:" $facts.Count

# A resume change quotes the resume on file and names verified facts, and a letter is written only from verified
# facts. A fresh install has neither, so the script does what a user would: it loads the sample workspace (a sample
# resume read into unverified facts) and then verifies the skills. An install that already has data is left as it is.
$settings = Invoke-RestMethod "$base/api/settings" -Headers $h
if (-not $settings.masterResumePath -and $facts.Count -eq 0) {
  & (Join-Path $PSScriptRoot 'load-sample-workspace.ps1') -BaseUrl $base -Token $session.token
  $facts = Items (Invoke-RestMethod "$base/api/candidate-profile/facts" -Headers $h)
  foreach ($skill in (Items ($facts | Where-Object { $_.factType -eq 'SKILL' }))) {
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
Write-Host "tool calls:" (($analyzed.run.toolCalls | ForEach-Object { $_.toolName }) -join ',')

$prepared = Invoke-RestMethod -Method Post "$base/api/jobs/$($job.id)/prepare" -Headers $h
Write-Host "resume changes:" (Items $prepared.resume.changes).Count "decisions:" ((Items ($prepared.resume.changes | ForEach-Object { $_.decision })) -join ',')
Write-Host "cover letter:" $prepared.coverLetter.subject
foreach ($note in (Items $prepared.notes)) { Write-Host "note:" $note }
if (-not $prepared.resume) {
  throw "No resume change was proposed, so there is no approval to test. A change needs a master resume and verified facts: see the notes above."
}
Write-Host "evidence:" ((Items ($prepared.resume.changes | ForEach-Object { $_.evidence })) -join ',')
foreach ($change in (Items $prepared.resume.changes)) {
  if ((Items $change.evidence).Count -eq 0) { throw "FAIL: a resume change was proposed without evidence: $($change.newText)" }
  Expect "decision on $($change.id) before the user decides" $change.decision 'PROPOSED'
}
# Nothing is put up for approval by itself: the user accepts each change first.
Expect 'approval after prepare' ($null -eq $prepared.resumeApproval) $true
Expect 'approval before any change is accepted' (StatusOf { Invoke-RestMethod -Method Post "$base/api/resumes/$($prepared.resume.id)/request-approval" -Headers $h }) 409
foreach ($change in (Items $prepared.resume.changes)) {
  $decided = Invoke-RestMethod -Method Post "$base/api/resumes/$($prepared.resume.id)/changes/$($change.id)/decision" -Headers $h -ContentType 'application/json' -Body (J @{status='ACCEPTED'})
  Expect "decision on $($change.id)" ((Items $decided.changes) | Where-Object { $_.id -eq $change.id }).decision 'ACCEPTED'
}
$resumeApproval = Invoke-RestMethod -Method Post "$base/api/resumes/$($prepared.resume.id)/request-approval" -Headers $h
Write-Host "approval:" $resumeApproval.id $resumeApproval.status "-" $resumeApproval.summary

$apps = Items (Invoke-RestMethod "$base/api/applications" -Headers $h)
Expect 'application status' ($apps | Where-Object { $_.jobId -eq $job.id }).status 'AWAITING_APPROVAL'

# Nothing runs before it is approved: the request is refused with 409.
Expect 'execute before approval' (StatusOf { Invoke-RestMethod -Method Post "$base/api/approvals/$($resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key}) }) 409

$approved = Invoke-RestMethod -Method Post "$base/api/approvals/$($resumeApproval.id)/approve" -Headers $h -ContentType 'application/json' -Body (J @{note='ok'})
Expect 'approval after approving' $approved.status 'APPROVED'
# The application moves with the approval of its resume changes.
$apps = Items (Invoke-RestMethod "$base/api/applications" -Headers $h)
Expect 'application status after approving' ($apps | Where-Object { $_.jobId -eq $job.id }).status 'APPROVED'

$receipt = Invoke-RestMethod -Method Post "$base/api/approvals/$($resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key})
Write-Host "receipt:" $receipt.result $receipt.mode "-" $receipt.message
Expect 'execution result' $receipt.result 'SUCCESS'
$receipt2 = Invoke-RestMethod -Method Post "$base/api/approvals/$($resumeApproval.id)/execute" -Headers $h -ContentType 'application/json' -Body (J @{idempotencyKey=$key})
Expect 'same receipt when executed again with the same key' ($receipt.id -eq $receipt2.id) $true
$apps = Items (Invoke-RestMethod "$base/api/applications" -Headers $h)
Expect 'application status after execution' ($apps | Where-Object { $_.jobId -eq $job.id }).status 'APPROVED'

# The board offers only the moves the state machine allows.
$transitions = Invoke-RestMethod "$base/api/applications/transitions" -Headers $h
Expect 'moves from APPROVED' ($transitions.moves.APPROVED -join ',') 'APPLIED,AWAITING_APPROVAL,RESUME_PREPARED,WITHDRAWN'

# A job is dismissed with a reason from its list, and the reason is the user's: one the list does not have is refused.
$other = Invoke-RestMethod -Method Post "$base/api/jobs" -Headers $h -ContentType 'application/json' -Body (J @{
  title='Data Analyst'; company='Other Company Ltd'; location='Germany'; source='MANUAL'; description='SQL and Excel.'
})
Expect 'dismissal reasons offered' ((Items (Invoke-RestMethod "$base/api/jobs/dismissal-reasons" -Headers $h)).Count -gt 0) $true
Expect 'a reason the list does not have' (StatusOf { Invoke-RestMethod -Method Post "$base/api/jobs/$($other.id)/dismiss" -Headers $h -ContentType 'application/json' -Body (J @{reasonCode='NO_SUCH_REASON'}) }) 400
$dismissed = Invoke-RestMethod -Method Post "$base/api/jobs/$($other.id)/dismiss" -Headers $h -ContentType 'application/json' -Body (J @{reasonCode='ROLE'})
Expect 'dismissed with its reason' "$($dismissed.status) $($dismissed.dismissal.code)" 'DISMISSED ROLE'

# The figures are counted from the records, and every move the app made in this run is in the audit log as well.
$insights = Invoke-RestMethod "$base/api/analytics?from=$([uri]::EscapeDataString($runStarted))" -Headers $h
Write-Host "insights: jobs found" $insights.jobsFound "- reached approval" (($insights.funnel | Where-Object { $_.key -eq 'APPROVED' }).reached)
Expect 'the jobs of this run are counted' (((Items $insights.funnel[0].jobIds) -contains $job.id) -and ((Items $insights.funnel[0].jobIds) -contains $other.id)) $true
Expect 'moves without their audit event' $insights.reconciliation.movesWithoutEventCount 0
Expect 'audit events without their move' $insights.reconciliation.eventsWithoutMoveCount 0
# The setup check reads the data folder and its files, and calls nothing.
$check = Invoke-RestMethod "$base/api/diagnostics" -Headers $h
foreach ($part in (Items $check.checks)) { Write-Host "setup check:" $part.key $part.status }
Expect 'setup check of the data folder and files' ((Items ($check.checks | Where-Object { $_.key -in 'DATA_FOLDER', 'DATA_FILES' -and $_.status -eq 'FAIL' })).Count) 0

$dash = Invoke-RestMethod "$base/api/dashboard" -Headers $h
Write-Host "dashboard:" (J $dash)
$audit = Invoke-RestMethod "$base/api/audit-logs" -Headers $h
Write-Host "audit events:" $audit.Count ":" (($audit | ForEach-Object { $_.action } | Select-Object -Unique) -join ',')
Invoke-RestMethod -Method Post "$base/api/auth/logout" -Headers $h | Out-Null
Expect 'jobs after logout' (StatusOf { Invoke-RestMethod "$base/api/jobs" -Headers $h }) 401
Write-Host "smoke test passed"
