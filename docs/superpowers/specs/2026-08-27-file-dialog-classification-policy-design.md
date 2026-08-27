# File Dialog Classification Policy Design

## Goal

Extract localized title, WPS and IDM decisions from
`FileDialogJumpHelper.Detection.cs` into a pure, Win32-free class while
preserving the static facade and the current order/cost of native queries.

## Boundary

Add internal sealed `FileDialogClassificationPolicy` in
`Features/FileJump/DialogDetection/`. It owns known negative and Open/Save/Browse
titles, WPS executable/window signals, and the IDM ownerless-shell exclusion.
It does not read HWNDs, processes, modules, descendants or custom rules.

`FileDialogJumpHelper` continues to gather signals lazily and delegates decisions
to one policy instance. Its existing compatibility signatures stay unchanged.

## Preserved Behavior

- Chinese and English title patterns retain their current case semantics;
- Attachment Manager and unsaved-change confirmations remain excluded;
- WPS `#32770`, localized titles, Qt titled dialogs and owner-backed empty Qt
  dialogs remain recognized;
- non-WPS processes never become `WpsCustom` from title/class alone;
- ownerless IDM shells remain excluded unless the title looks like a file dialog;
- `FileDialogJumpHelper.IsKnownNonFileDialogTitle` remains a forwarder.

## Verification

Pure tests cover negative/general titles, all WPS executable families, non-WPS
rejection, WPS class/title/owner branches, and IDM exclusion. Then run focused
and complete tests plus all four serial Release builds. Interactive checks remain
manual.
