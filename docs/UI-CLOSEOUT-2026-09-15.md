# UI closeout — 2026-09-15

Repository: bevis7781/CodexQuotaSafe. Branch: feat/ui-refactor.
Baseline: 5e604e315da706cb1e66f37aa15d24facea84033; results cover the working tree, not a committed revision.

## Changes completed

- Preserved Gemini's WPF presentation refactor and targeted fixes.
- Fixed missing MiniWeeklyText.Foreground binding: weekly status now updates in Mini as well as Full mode.
- Expanded real-control recovery checks to both periods, both progress values and both Mini foregrounds.
- Injected a rejecting RPC transport factory into the UI harness. Refresh cannot launch a CLI even if a trusted binary is present; no Core changes were needed.
- Added WPF forward/backward focus traversal assertions. Synthetic Enter/Space/mouse events are explicitly identified as synthetic.
- Removed routine clipboard mutation and narrowed unsupported claims about clipping, long-title layout, numeral glyphs and complete R1–R7 acceptance.

## Reproduced evidence

- Release unit tests: 24 passed, 0 failed.
- Isolated WPF validation: exit 0, real controls at system DPI 96; normal, low, stale and unknown captures; default/minimum button bounds and center hit tests; text selection/scroll; focus traversal; synthetic restore; quota recovery; refresh enable/disable.
- Self-contained win-x64 single-file publish: succeeded. Native WPF libraries, CLI and license files are present in artifacts/local-ready.
- Bundled CLI 0.146.0: Authenticode Valid, OpenAI OpCo, LLC signer; SHA-256 BC343BA420DC2E2E9F59E6FC5E5BF0AAE1CD8C771FC319665241FC9C0271FDDB.
- Application SHA-256: EBD3B911DB2CF0DF41E47C914BF96465D7DB69203693EE9DE9177CA0856208BB.
- git diff --check passed. Core, CLI protocol, dependency versions and production startup/shutdown source remain unchanged.

Local logs: artifacts/acceptance/unit-tests.log, ui-validation.log and publish.log. Screenshots are under artifacts/acceptance/screenshots. Generated artifacts are ignored and are not source push contents.

## Evidence limits and corrections

144/192 bitmap DPI is not real 150%/200% desktop scaling. Focusable is not Tab traversal. RaiseEvent is not physical keyboard/mouse input. Bounds plus center hit tests do not prove every pixel is unclipped. Plan width does not prove the title is never squeezed. Typography properties do not prove font glyph support. Successful isolated assertions do not establish complete product acceptance.

An initial invocation of the earlier harness ran before the correction was applied and exercised clipboard copy/restoration; its broad PASS claims are superseded by the final logs. The final harness deliberately skips clipboard copy.

NOT VERIFIED: live authenticated quota query, physical input/clipboard, multi-monitor 150%/200% scaling, and production tray/close/exit end-to-end behavior. The harness links MainWindow and uses a test App, not the production application lifecycle.

## Push decision

Source is suitable for a feature-branch push and review, with these limits disclosed. This is not authorization or evidence for a stable release/final freeze. No commit, push, tag or GitHub release was performed. New presentation/style/test files and this report must accompany the tracked modifications; exclude artifacts/bin/obj. Remote branch freshness and branch protection were not checked.

## Reproduction

Run from repository root on Windows with the pinned SDK:

```powershell
dotnet test tests/CodexQuotaSafe.Core.Tests/CodexQuotaSafe.Core.Tests.csproj -c Release --no-restore
dotnet run --project tests/CodexQuotaSafe.UIValidation/CodexQuotaSafe.UIValidation.csproj -c Release --no-restore
```

For complete local packaging, follow README's publish command with the verified official CLI path and an ignored output directory. Do not upload the local executable directory as source.

## Candidate release preparation — 1.1.0-rc.1

The user subsequently authorized versioning and GitHub publication after self-check. The release is deliberately a prerelease; v1.0.0 remains the stable release. The earlier push decision and application hash describe the pre-versioning closeout snapshot, not this versioned binary.

Version, README, screenshots, changelog, Windows CI and a local packaging script were added/updated for publication. The package script verifies CLI hash/signature, stages an explicit file allowlist, includes runtime/license files, omits PDBs, and verifies every payload hash after ZIP extraction. Release asset SHA256SUMS.txt is authoritative for the candidate ZIP; its embedded SHA256SUMS.txt identifies individual payload files.

The evidence limits above remain in force. CI compiles the UI harness but does not execute desktop interaction tests. Source push and candidate publication do not assert stable-release acceptance.
