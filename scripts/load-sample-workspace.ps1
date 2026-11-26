<#
.SYNOPSIS
  Loads a sample workspace into an empty Job Hunter workspace, so the app can be tried without your own data.

.DESCRIPTION
  Nothing in the app loads sample data by itself. This script does, and only when you run it. It

    1. uploads the resume of a fictional person, "Sample Candidate", as the master resume,
    2. reads it and accepts what the import review proposes, as unverified facts,
    3. adds two sample jobs.

  It never marks a fact verified. That step stays yours: open Profile, review the facts and verify the ones the
  demo should use. Every sample fact names the sample resume ("master-sample-resume.docx") as its source and
  every sample job has the source SAMPLE, so sample data can always be told apart.

  The script refuses to run unless the workspace is empty and the app is in DEMO mode, so sample data cannot mix
  with yours or reach a real application. Empty means that nothing has been entered yet: no profile, fact, resume,
  job or job search preference. Give the sample workspace a data directory of its own (set Storage__DataDirectory
  before starting the API) and delete that directory to remove it.

  The sample resume is read on this computer by the built-in rules, also when an AI provider is configured.

.EXAMPLE
  ./scripts/load-sample-workspace.ps1
  Asks for the account you created in the app, then loads the sample workspace.
#>
param(
  [string]$BaseUrl = 'http://localhost:5228',
  # The account to sign in with. Asked for when neither this nor -Token is given.
  [System.Management.Automation.PSCredential]$Credential,
  # The token of a session that is already signed in.
  [string]$Token
)

$ErrorActionPreference = 'Stop'
function J($o) { $o | ConvertTo-Json -Depth 10 -Compress }
# The items of a list in an answer, also when there are none. Windows PowerShell hands a JSON array back as one object.
function Items($value) { ,@($value | Where-Object { $null -ne $_ }) }

if (-not $Token) {
  if (-not (Invoke-RestMethod "$BaseUrl/api/auth/status").configured) {
    throw "No account exists yet. Create one in the app first, then run this script again."
  }
  if (-not $Credential) { $Credential = Get-Credential -Message 'Sign in to Job Hunter' }
  $login = @{ username = $Credential.UserName; password = $Credential.GetNetworkCredential().Password }
  $Token = (Invoke-RestMethod -Method Post "$BaseUrl/api/auth/login" -ContentType 'application/json' -Body (J $login)).token
}
$h = @{ Authorization = "Bearer $Token" }

# Sample data must never mix with real data or reach a real application. A job counts as well: a real posting in
# the same workspace would be matched and tailored from sample facts once they are verified.
$settings = Invoke-RestMethod "$BaseUrl/api/settings" -Headers $h
if ($settings.mode -ne 'DEMO') { throw "The app is in $($settings.mode) mode. The sample workspace is loaded in DEMO mode only." }
$found = @()
try { Invoke-RestMethod "$BaseUrl/api/candidate-profile" -Headers $h | Out-Null; $found += 'a profile' }
catch { if ($_.Exception.Response.StatusCode.value__ -ne 404) { throw } }
if ((Items (Invoke-RestMethod "$BaseUrl/api/candidate-profile/facts" -Headers $h)).Count -gt 0) { $found += 'facts' }
if ($settings.masterResumePath) { $found += 'a master resume' }
if ($settings.countryResumePaths -and @($settings.countryResumePaths.PSObject.Properties).Count -gt 0) { $found += 'a country resume' }
if ((Items (Invoke-RestMethod "$BaseUrl/api/browser/resume-library" -Headers $h)).Count -gt 0) { $found += 'a resume library' }
if ((Items (Invoke-RestMethod "$BaseUrl/api/jobs?all=true" -Headers $h)).Count -gt 0) { $found += 'jobs' }
$preferences = Invoke-RestMethod "$BaseUrl/api/settings/job-search-preferences" -Headers $h
if ((Items $preferences.preferredCountries).Count -gt 0 -or (Items $preferences.preferredRoles).Count -gt 0 -or $preferences.effectiveLinkedInProfileUrl -or
    $preferences.workMode -or $preferences.salaryExpectation -or $preferences.workAuthorization) { $found += 'job search preferences' }
if ($found.Count -gt 0) {
  throw "This workspace already has $($found -join ', '). The sample workspace is loaded into an empty workspace only, so that sample data never mixes with yours."
}

# The resume of a fictional person, as the smallest valid .docx.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.Net.Http
$paragraphs = 'Sample Candidate', 'Senior Software Engineer',
  'Senior software engineer with ten years of experience building .NET services on Azure for business customers.',
  'Skills', 'C#, .NET, Azure, SQL Server, Docker',
  'Experience', '2019 - Present Senior Software Engineer at Example Software Ltd', '2014 - 2019 Software Engineer at Example Systems GmbH',
  'Education', 'BSc Computer Science, Example University'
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
try {
  $http.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $Token)
  $form = New-Object System.Net.Http.MultipartFormDataContent
  $file = New-Object System.Net.Http.ByteArrayContent(, $stream.ToArray())
  $file.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse('application/vnd.openxmlformats-officedocument.wordprocessingml.document')
  $form.Add($file, 'file', 'sample-resume.docx')
  $upload = $http.PostAsync("$BaseUrl/api/settings/master-resume", $form).Result
  if (-not $upload.IsSuccessStatusCode) { throw "The sample resume could not be uploaded: $([int]$upload.StatusCode) $($upload.Content.ReadAsStringAsync().Result)" }
}
finally { $http.Dispose() }
Write-Host "sample resume uploaded; facts after upload:" (Items (Invoke-RestMethod "$BaseUrl/api/candidate-profile/facts" -Headers $h)).Count

try {
  # The same two steps as "Add facts from resume" in the app: read, then accept. Accepting never verifies.
  # The built-in rules read the sample resume, so it is sent nowhere and reads the same on every computer.
  $preview = Invoke-RestMethod -Method Post "$BaseUrl/api/candidate-profile/import/preview?builtInRulesOnly=true" -Headers $h
  Write-Host "import preview:" (Items $preview.items).Count "item(s), read by" $preview.method "; facts after preview:" (Items (Invoke-RestMethod "$BaseUrl/api/candidate-profile/facts" -Headers $h)).Count
  $itemIds = @($preview.items | Where-Object { $null -ne $_ } | ForEach-Object { $_.id })
  $fields = @($preview.profile | Where-Object { $null -ne $_ -and $_.status -eq 'NEW' } | ForEach-Object { $_.field })
  $imported = Invoke-RestMethod -Method Post "$BaseUrl/api/candidate-profile/import/confirm" -Headers $h -ContentType 'application/json' -Body (J @{
    previewId = $preview.previewId; acceptedItemIds = $itemIds; acceptedProfileFields = $fields })
  $verified = (Items ($imported.created | Where-Object { $_.isVerified })).Count
  Write-Host "imported:" (Items $imported.created).Count "fact(s), of which verified:" $verified
  if ($verified -gt 0) { throw "$verified sample fact(s) came back verified. An import must never verify a fact." }

  $jobs = @(
    @{ title = 'Senior Software Engineer'; company = 'Sample Software GmbH'; location = 'Berlin, Germany'; source = 'SAMPLE'
       description = 'Sample posting. We are looking for a senior engineer with C#, .NET and Azure. Kubernetes is nice to have. Visa sponsorship is available.' },
    @{ title = 'Backend Developer'; company = 'Sample Bank plc'; location = 'London, United Kingdom'; source = 'SAMPLE'
       description = 'Sample posting. You will build payment services in C# and SQL Server on Azure. Docker and Kafka are a plus. We can sponsor a Skilled Worker visa.' }
  )
  foreach ($job in $jobs) { Invoke-RestMethod -Method Post "$BaseUrl/api/jobs" -Headers $h -ContentType 'application/json' -Body (J $job) | Out-Null }
  Write-Host "sample jobs added:" $jobs.Count
}
catch {
  Write-Host ""
  Write-Host "The sample workspace is only partly loaded: the sample resume is already the master resume, and this script"
  Write-Host "will not run on this workspace again. Stop the app, delete this data directory and start again."
  throw
}

Write-Host ""
Write-Host "The sample workspace is loaded. Nothing in it is verified:"
Write-Host "  open Profile, review the $((Items $imported.created).Count) sample facts and verify the ones the demo should use."
Write-Host "  Until then matching finds nothing, and no resume change, letter or email is written."
