# ClipboardX Repository Rules

- Treat the Debug build as the developer runtime. The developer-owned `ClipboardX` logon task must target `src\ClipboardX.Windows\bin\Debug\<TFM>\ClipboardX.exe`.
- Treat Release builds as user-facing artifacts. Only Release may manage the application-owned `ClipboardX_AutoStart` task or the equivalent HKCU Run entry.
- Do not make Debug builds create, replace, or remove Release startup registration. `tools\ClipboardX.RebuildReboot.ps1` defaults to Debug and must remain the normal developer rebuild/relaunch path.
- Explorer transfer context-menu verbs must point to the executable of the successfully running primary instance: Debug in the developer workflow, installed/published Release for users.
- Debug and Release intentionally share the product single-instance mutex. Do not allow them to run concurrently; a later instance must exit cleanly without releasing a mutex it does not own.
- See `docs/Development-Runtime.md` for the detailed runtime and registration contract.
