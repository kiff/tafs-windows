# The setup installs quietly, every file the publish holds is where it put it, tafs starts from there and saves its
# sign-in screen, and it uninstalls, or this fails saying where. The zip job runs it on the unsigned setup, and the sign
# job on the signed one. With -From, the setup goes over that earlier setup's install first, as people update.
param(
  [Parameter(Mandatory = $true)] [string] $Setup,
  # An earlier release's setup, installed first: the check is then the update over it.
  [string] $From,
  # The publish the setup was built from: every file in it must be installed.
  [string] $AppDir
)
$ErrorActionPreference = 'Stop'
# On a failure, what the setup and Windows Installer did, so the run says why: the setup's own log, then each MSI's lines
# on components it kept out, products it removed, and files it copied or removed.
trap {
  Write-Host '--- the setup:'; Get-Content install.log -Tail 40 -ErrorAction SilentlyContinue
  # The setups write their own and each package's logs beside the one named with /log (install_000_*.msi.log, …).
  Get-ChildItem . -Filter '*.log' -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(previous|install)' } |
    Sort-Object LastWriteTime | ForEach-Object {
      Write-Host "--- $($_.Name):"
      Select-String -Path $_.FullName -Pattern 'Disallowing|RemoveExistingProducts|UPGRADINGPRODUCTCODE|related bundle|Planned package|Applied execute package|FileRemove\(,FileName=Tafs\.App\.exe|REINSTALLMODE|Product: tafs|Removal completed|Installation completed|ForgetGoneLinks|ForgetAllLinks' |
        Select-Object -First 60 | ForEach-Object { $_.Line.Trim().Substring(0, [Math]::Min(240, $_.Line.Trim().Length)) }
    }
  break
}
$Setup = (Resolve-Path $Setup).Path
if ($From) {
  $From = (Resolve-Path $From).Path
  $f = Start-Process $From -ArgumentList '/quiet', '/norestart', '/log', 'previous.log' -Wait -PassThru
  if ($f.ExitCode -ne 0) { Get-Content previous.log -Tail 60; throw "the earlier release's install: $($f.ExitCode)" }
  Write-Host "installed the earlier release first: $(Split-Path $From -Leaf)"
}
# A registration an earlier install left (its exe gone), and a saved choice of it, as a PC updated before 1.2.3 had them:
# the setup must take both back, so Windows never offers a "tafs" that opens nothing.
$stale = 'HKCU:\Software\Classes\App.tafscheck0000.Protocol'
New-Item "$stale\Application" -Force | Out-Null
Set-ItemProperty "$stale\Application" -Name ApplicationName -Value 'tafs'
New-Item "$stale\shell\open\command" -Force | Out-Null
Set-ItemProperty "$stale\shell\open\command" -Name '(default)' -Value ('"{0}\tafs\0.0.0.0\Tafs.App.exe" "----ms-protocol:%1"' -f $env:ProgramFiles)
# Two neighbours the setup must leave alone: another app's class that runs a gone Tafs.App.exe, and a class named tafs
# that runs a gone exe that isn't Tafs.App.exe. Only a class that is both tafs's and runs a gone Tafs.App.exe is taken.
$neighbours = @(
  @{ Key = 'HKCU:\Software\Classes\App.othercheck0000.Protocol'; Name = 'other'; Exe = "$env:ProgramFiles\tafs\0.0.0.0\Tafs.App.exe" },
  @{ Key = 'HKCU:\Software\Classes\App.othercheck0001.Protocol'; Name = 'tafs'; Exe = "$env:ProgramFiles\other\0.0.0.0\Other.exe" }
)
foreach ($n in $neighbours) {
  New-Item "$($n.Key)\Application" -Force | Out-Null
  Set-ItemProperty "$($n.Key)\Application" -Name ApplicationName -Value $n.Name
  New-Item "$($n.Key)\shell\open\command" -Force | Out-Null
  Set-ItemProperty "$($n.Key)\shell\open\command" -Name '(default)' -Value ('"{0}" "----ms-protocol:%1"' -f $n.Exe)
}
$choice = 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\dev.kiff.tafs\UserChoiceLatest\ProgId'
$seededChoice = $true
try { New-Item $choice -Force -ErrorAction Stop | Out-Null; Set-ItemProperty $choice -Name ProgId -Value 'App.tafscheck0000.Protocol' -ErrorAction Stop }
catch { $seededChoice = $false; Write-Host "the saved choice couldn't be seeded here: $($_.Exception.Message)" }
$p = Start-Process $Setup -ArgumentList '/quiet', '/norestart', '/log', 'install.log' -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content install.log -Tail 60; throw "install: $($p.ExitCode)" }
# Each version installs in its own folder, Program Files\tafs\<version>: after an update, only the new one is left.
$top = Join-Path $env:ProgramFiles 'tafs'
$found = @(Get-ChildItem $top -Recurse -Filter 'Tafs.App.exe' -ErrorAction SilentlyContinue)
if ($found.Count -ne 1) { $found | ForEach-Object { Write-Host "found: $($_.FullName)" }; throw "expected one Tafs.App.exe under $top, found $($found.Count)" }
# The setup took back the gone install's registration, and the saved choice of it.
$cleanupLog = Join-Path $env:LOCALAPPDATA 'tafs\forget-links.log'
if (Test-Path $stale) {
  if (Test-Path $cleanupLog) { Write-Host '--- tafs --forget-links:'; Get-Content $cleanupLog -Tail 40 } else { Write-Host 'tafs --forget-links left no log: it did not run' }
  throw "the setup left a link registration whose exe is gone ($stale)"
}
if ($seededChoice -and (Test-Path (Split-Path $choice))) { throw "the setup left a saved choice of a gone registration" }
Write-Host 'the gone install''s link registration and its saved choice were taken back'
foreach ($n in $neighbours) {
  if (-not (Test-Path $n.Key)) { throw "the setup removed a class it must leave alone ($($n.Key))" }
  Remove-Item $n.Key -Recurse -Force
}
Write-Host 'another app''s class, and a tafs class running another exe, were left alone'

$app = $found[0].FullName
$dir = Split-Path $app
if ($AppDir) {
  $root = (Resolve-Path $AppDir).Path
  $missing = Get-ChildItem $root -Recurse -File | ForEach-Object { $_.FullName.Substring($root.Length).TrimStart('\') } |
    Where-Object { -not (Test-Path (Join-Path $dir $_)) }
  if ($missing) { $missing | Select-Object -First 40 | ForEach-Object { Write-Host "missing: $_" }; throw "$(@($missing).Count) files of the publish aren't installed" }
  Write-Host 'every file of the publish is installed'
}
$run = Start-Process $app -ArgumentList '--page', 'signed-out', '--screenshot', "$PWD\installed-start.png" -PassThru
if (-not $run.WaitForExit(120000)) { $run.Kill(); throw 'the installed app did not finish its screenshot' }
if (-not (Test-Path installed-start.png) -or (Get-Item installed-start.png).Length -eq 0) { throw 'the installed app did not start' }
$u = Start-Process $Setup -ArgumentList '/uninstall', '/quiet', '/norestart', '/log', 'uninstall.log' -Wait -PassThru
if ($u.ExitCode -ne 0) { Get-Content uninstall.log -Tail 60; throw "uninstall: $($u.ExitCode)" }
if (Get-ChildItem $top -Recurse -Filter "Tafs.App.exe" -ErrorAction SilentlyContinue) { throw "still there after uninstalling" }
# Uninstalled, no tafs link registration of this user is left.
$left = Get-ChildItem 'HKCU:\Software\Classes' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'App.*.Protocol' } |
  Where-Object { (Get-ItemProperty "$($_.PSPath)\Application" -ErrorAction SilentlyContinue).ApplicationName -eq 'tafs' }
if ($left) { $left | ForEach-Object { Write-Host "left: $($_.PSChildName)" }; throw "tafs link registrations left after uninstalling" }
Remove-Item installed-start.png -ErrorAction SilentlyContinue
Write-Host 'installed, started and uninstalled'
