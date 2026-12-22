# Starts a published StreamDecky, waits for its window and stops it again. The test
# suite runs unbundled assemblies, so only this catches a single-file executable that
# crashes at startup. The app uses the StreamDecky data of the account that runs this.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'

$app = Start-Process $Path -PassThru
# Without a cached handle, ExitCode is empty once the process has exited.
$null = $app.Handle

try
{
  $deadline = (Get-Date).AddSeconds(60)
  while ($app.MainWindowHandle -eq 0)
  {
    if ($app.HasExited)
    {
      Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime' } -MaxEvents 1 -ErrorAction SilentlyContinue |
        ForEach-Object { Write-Host $_.Message }
      throw "The published app exited at startup with exit code $($app.ExitCode)."
    }

    if ((Get-Date) -gt $deadline)
    {
      throw "The published app did not show a window within 60 seconds."
    }

    Start-Sleep -Milliseconds 250
    $app.Refresh()
  }

  Write-Host "The published app started and showed its window."
}
finally
{
  if (-not $app.HasExited)
  {
    Stop-Process -Id $app.Id -Force
  }
}
