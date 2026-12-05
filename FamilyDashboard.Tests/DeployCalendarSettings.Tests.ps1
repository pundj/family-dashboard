$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot '../DeployToAzureAppService.ps1'
$tokens = $null
$errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errors)
if ($errors.Count -gt 0) { throw $errors[0] }
$updateFunction = $ast.Find({
  param($node)
  $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Update-BlazorAppSettings'
}, $true)
Invoke-Expression $updateFunction.Extent.Text

$script:BlazorAppSettingsPath = Join-Path ([System.IO.Path]::GetTempPath()) "calendar-settings-$([guid]::NewGuid()).json"
$original = '{"GoogleOAuth":{"CalendarIds":["old","keep"],"CalendarNames":{"old":"Old","keep":"Previous"}}}'
$EnableDeployStamp = $false
$GoogleCalendarIds = @('keep', 'new')
$GoogleCalendarNamesJson = '{"keep":"Updated","new":"New"}'

try {
  Set-Content -Path $script:BlazorAppSettingsPath -Value $original -Encoding UTF8
  $script:InputParameters = @{ GoogleCalendarIds = $true; GoogleCalendarNamesJson = $true }
  Update-BlazorAppSettings
  $result = Get-Content -Raw $script:BlazorAppSettingsPath | ConvertFrom-Json -AsHashtable
  if (($result.GoogleOAuth.CalendarIds -join ',') -ne 'keep,new' -or
      $result.GoogleOAuth.CalendarNames.Count -ne 2 -or
      $result.GoogleOAuth.CalendarNames.keep -ne 'Updated' -or
      $result.GoogleOAuth.CalendarNames.new -ne 'New') {
    throw 'Calendar IDs and names were not replaced.'
  }

  Set-Content -Path $script:BlazorAppSettingsPath -Value $original -Encoding UTF8
  $GoogleCalendarIds = @()
  $GoogleCalendarNamesJson = '{}'
  Update-BlazorAppSettings
  $result = Get-Content -Raw $script:BlazorAppSettingsPath | ConvertFrom-Json -AsHashtable
  if ($result.GoogleOAuth.CalendarIds.Count -ne 0 -or $result.GoogleOAuth.CalendarNames.Count -ne 0) {
    throw 'Explicit empty calendar configuration was not preserved.'
  }

  Set-Content -Path $script:BlazorAppSettingsPath -Value $original -Encoding UTF8
  $script:InputParameters = @{}
  Update-BlazorAppSettings
  $result = Get-Content -Raw $script:BlazorAppSettingsPath | ConvertFrom-Json -AsHashtable
  if (($result.GoogleOAuth.CalendarIds -join ',') -ne 'old,keep' -or $result.GoogleOAuth.CalendarNames.old -ne 'Old') {
    throw 'Omitted calendar parameters did not preserve local settings.'
  }

  foreach ($invalid in @('[]', '{"keep":123}', '{')) {
    Set-Content -Path $script:BlazorAppSettingsPath -Value $original -Encoding UTF8
    $script:InputParameters = @{ GoogleCalendarNamesJson = $true }
    $GoogleCalendarNamesJson = $invalid
    $rejected = $false
    try { Update-BlazorAppSettings } catch { $rejected = $true }
    if (-not $rejected) { throw "Invalid calendar names were accepted: $invalid" }
    if ((Get-Content -Raw $script:BlazorAppSettingsPath).Trim() -ne $original) {
      throw 'Invalid calendar names changed the settings file.'
    }
  }
  Write-Host 'Deployment calendar settings tests passed.'
}
finally {
  Remove-Item $script:BlazorAppSettingsPath -Force -ErrorAction SilentlyContinue
}
