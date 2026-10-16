# Development and User Runtime Contract

ClipboardX has two operational contexts. Development uses the Debug executable in the repository; end users use an installed or published Release executable. Their launch and shell-registration paths must not accidentally replace one another.

## Developer runtime (Debug)

- The normal rebuild/relaunch entry point is `tools\ClipboardX.RebuildReboot.ps1` with no configuration switch. It stops existing ClipboardX product processes, rebuilds Debug, and launches `src\ClipboardX.Windows\bin\Debug\<TFM>\ClipboardX.exe`.
- The machine-local scheduled task named `ClipboardX` is developer-owned. Its logon action points directly to that Debug executable and uses the Debug output directory as its working directory.
- The rebuild script does not create or update the `ClipboardX` scheduled task. Task creation is an explicit, machine-local developer setup step.
- Debug builds do not manage application startup registration. In particular, they must not create, replace, or remove `ClipboardX_AutoStart` or the ClipboardX HKCU Run entry.
- After the Debug executable becomes the primary instance, it registers Explorer's `ClipboardX.CopyTo` and `ClipboardX.MoveTo` verbs against its own executable path. This keeps the developer context-menu workflow on the current Debug build.

To create or refresh the developer logon task, run:

```powershell
.\tools\Register-ClipboardXTask.ps1
```

The script requests administrator rights, builds the Full Debug executable when it is missing, and creates or updates only the developer-owned `ClipboardX` task. You can instead run `tools\Register-ClipboardXTask.cmd` from Explorer if you want the console to remain open so you can review the result. Re-run the setup after moving the repository or changing the target framework so that the task action points to the current Debug output.

To inspect the expected developer task without changing it:

```powershell
Get-ScheduledTask -TaskName 'ClipboardX' |
    Select-Object TaskName, State,
        @{Name='Execute'; Expression={ $_.Actions.Execute }},
        @{Name='WorkingDirectory'; Expression={ $_.Actions.WorkingDirectory }}
```

## User runtime (Release)

- Installed or published user builds use Release.
- When `RunAtStartup` is enabled, Release owns startup registration through `StartupRegistration`:
  - normal privilege uses the ClipboardX HKCU Run entry;
  - administrator mode uses the highest-privilege scheduled task `ClipboardX_AutoStart`.
- Release startup registration points to the Release executable that registered it. It must never be redirected to a repository Debug output.
- After the Release executable becomes the primary instance, the same Explorer verbs are registered against that Release executable path.
- Running a portable/test Release on a development machine exercises user behavior and may therefore create `ClipboardX_AutoStart` or repoint Explorer verbs. After such a test, restore the developer runtime by removing the test Release startup registration and launching the Debug instance. Do not leave both logon entries enabled.

## Shared single-instance boundary

Debug and Release intentionally use the same product mutex for each product flavor. They both own global hotkeys, keyboard/mouse hooks, tray behavior, and shell integration, so they must not run concurrently.

The first process to acquire the mutex is the primary instance. A later ordinary launch shows the already-running notice and exits. The later process may dispose its mutex handle, but it must never call `ReleaseMutex` unless it acquired ownership. `SingleInstanceMutex` centralizes this ownership rule.

This shared mutex does not merge startup ownership:

| Concern | Developer / Debug | User / Release |
| --- | --- | --- |
| Rebuild and relaunch | `tools\ClipboardX.RebuildReboot.ps1` (default) | Release packaging/install flow |
| Logon registration | Developer-owned `ClipboardX` task | App-owned `ClipboardX_AutoStart` or HKCU Run |
| Explorer transfer verbs | Current primary Debug executable | Current primary Release executable |
| Concurrent execution | Blocked by shared product mutex | Blocked by shared product mutex |

## Verification checklist

Before shipping changes that touch startup, shell registration, build configuration, or single-instance behavior:

1. Confirm a Debug build reports `StartupRegistration.ManagesStartupRegistration == false` and Release reports `true`.
2. Confirm the developer `ClipboardX` task still targets the repository Debug executable.
3. Confirm no stale `ClipboardX_AutoStart` points to a temporary Release or reproduction directory on the development machine.
4. Confirm Explorer transfer commands point to the intended primary executable.
5. Run `StartupRegistrationTests`, `SingleInstanceMutexTests`, and `FileTransferCommandTests`, then run the complete test project in Release.
