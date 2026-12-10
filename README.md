# My dotfiles

Windows 11 desktop setup: **YASB** (status bar) + **GlazeWM** (tiling window manager), with a Catppuccin Mocha theme.

## Contents

| Folder | Description |
| --- | --- |
| `yasb/` | YASB config, styles and helper scripts |
| `glazewm/` | GlazeWM config |
| `fastfetch/` | fastfetch config and assets |

## Fix: faster YASB + GlazeWM startup

### Problem

After a reboot, the YASB bar appeared late and GlazeWM followed. Measured on my machine:

| Item | Time after boot |
| --- | ---: |
| Explorer | +18 s |
| YASB | +26 s |
| GlazeWM | +29 s |

Both apps were started from the per-user Run key:

`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`

Windows deliberately delays Run-key apps after login, so YASB and GlazeWM were waiting about 8–11 s after Explorer was ready.

### First idea (rejected): remove the delay globally

Setting `StartupDelayInMSec` to `0` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize` removes the delay for **every** Run-key app (Edge, Epic Games Launcher, etc.). I reverted it because I only wanted these two apps to start earlier.

### Solution: two per-user scheduled tasks

The apps are now started by Task Scheduler at logon instead of the Run key.

- **YASB** starts immediately at logon.
- **GlazeWM** starts 5 s after logon (see why below).

Both tasks run as the current user with `RunLevel Limited`, so there is no admin prompt.

#### 1. Remove the old Run-key entries

This avoids launching each app twice.

```powershell
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Remove-ItemProperty -Path $run -Name YASB -ErrorAction SilentlyContinue
Remove-ItemProperty -Path $run -Name GlazeWM -ErrorAction SilentlyContinue

# Optional: clean the matching StartupApproved entries
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
Remove-ItemProperty -Path $approved -Name YASB -ErrorAction SilentlyContinue
Remove-ItemProperty -Path $approved -Name GlazeWM -ErrorAction SilentlyContinue
```

#### 2. Create the YASB task

```powershell
$user = "$env:USERDOMAIN\$env:USERNAME"

$action = New-ScheduledTaskAction -Execute 'C:\Program Files\YASB\yasb.exe'
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet `
  -AllowStartIfOnBatteries `
  -DontStopIfGoingOnBatteries `
  -StartWhenAvailable `
  -ExecutionTimeLimit ([TimeSpan]::Zero)

Register-ScheduledTask `
  -TaskName 'YASB-Autostart' `
  -Action $action `
  -Trigger $trigger `
  -Principal $principal `
  -Settings $settings `
  -Force
```

No delay is needed: YASB listens for Explorer's `TaskbarCreated` message and re-registers its AppBar if Explorer restarts or starts after YASB.

#### 3. Create the GlazeWM task

GlazeWM's executable has `uiAccess="true"` in its manifest. A scheduled task that launches `glazewm.exe` directly fails with:

```text
0x800702E4 (2147943140) — ERROR_ELEVATION_REQUIRED (740)
```

The workaround is to let the shell launch it through `rundll32` / `ShellExec_RunDLL`. A 5 s delay gives Explorer time to start.

```powershell
$user = "$env:USERDOMAIN\$env:USERNAME"
$glazewm = 'C:\Program Files\glzr.io\GlazeWM\glazewm.exe'

$action = New-ScheduledTaskAction `
  -Execute 'C:\Windows\System32\rundll32.exe' `
  -Argument "shell32.dll,ShellExec_RunDLL `"$glazewm`""

$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$trigger.Delay = 'PT5S'

$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet `
  -AllowStartIfOnBatteries `
  -DontStopIfGoingOnBatteries `
  -StartWhenAvailable `
  -ExecutionTimeLimit ([TimeSpan]::Zero)

Register-ScheduledTask `
  -TaskName 'GlazeWM-Autostart' `
  -Action $action `
  -Trigger $trigger `
  -Principal $principal `
  -Settings $settings `
  -Force
```

#### 4. Verify

```powershell
Get-ScheduledTask -TaskName 'YASB-Autostart', 'GlazeWM-Autostart' |
  Select-Object TaskName, State

Get-ScheduledTaskInfo -TaskName 'YASB-Autostart', 'GlazeWM-Autostart' |
  Select-Object TaskName, LastRunTime, LastTaskResult
```

Test without rebooting (this restarts both apps):

```powershell
& 'C:\Program Files\YASB\yasbc.exe' stop
& 'C:\Program Files\glzr.io\GlazeWM\cli\glazewm.exe' command wm-exit

Start-ScheduledTask -TaskName 'YASB-Autostart'
Start-ScheduledTask -TaskName 'GlazeWM-Autostart'
```

### Result

| Item | Before | After |
| --- | ---: | ---: |
| YASB starts | ~+26 s | ~+18 s (at logon) |
| GlazeWM starts | ~+29 s | ~+23 s (logon + 5 s) |
| Other Run-key apps | delayed | unchanged |

The actual gain is roughly 6–9 s; the rest is Windows login and Explorer startup time.

### Revert

```powershell
Unregister-ScheduledTask -TaskName 'YASB-Autostart', 'GlazeWM-Autostart' -Confirm:$false

$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $run -Name YASB -Value 'C:\Program Files\YASB\yasb.exe'
Set-ItemProperty -Path $run -Name GlazeWM -Value '"C:\Program Files\glzr.io\GlazeWM\glazewm.exe"'
```

## Notes

- YASB and GlazeWM are assumed to be installed in their default locations.
- The tasks are per-user and do not require administrator rights.
- The `StartupDelayInMSec` value is intentionally **not** set.
