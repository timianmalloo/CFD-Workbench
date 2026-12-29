---
id: proof-codex-sandbox-shell
title: "Why Git Bash does not start in the Codex sandbox, and the preflight that shows what does"
type: proof-pack
summary: "The unelevated Windows sandbox of Codex runs commands under a restricted token that lacks the SID of the user, and the runtime of Git Bash cannot start under it. cmd.exe can. One preflight, with no model call, shows both."
status: active
owner: "@owner"
phase: preflight
tags: [codex, sandbox, windows, git-bash, preflight]
links:
  - { to: rulings, rel: depends-on }
---

# Git Bash in the Codex sandbox

**Question (FR-286, Rulings 388 and 394).** Why does Git Bash not start inside the Codex sandbox on this machine, and which
shell can a Codex read use?

**Cause.** The Windows sandbox of Codex (`unelevated`) runs each command under a restricted token. The restricting list of that
token holds a capability, the logon session and Everyone. It does not hold the SID of the user. The MSYS2 runtime of Git Bash
cannot start under such a token. `cmd.exe` and native programs can.

**The one condition.** The SID of the user in the restricting list, with the same `bash.exe` and all else equal: with it the probe
passes, without it the probe fails.

## The two result lines

Measured by the investigator on 2026-12-29, with a tool that builds the token. The author of this note did not repeat them.

| the list of the token | result |
|---|---|
| a list of the kind that Codex builds, and the SID of the user | `installed codex+user rc=0 :: BASH_OK` |
| a list of the kind that Codex builds | `installed codex rc=255 :: ... CreateFileMapping [SID omitted].1, Win32 error 5.  Terminating.` |

The token tool is **not in the repository** (Ruling 394, D1 part 3): a later session must reproduce the symptom, not the token. To
add the SID of the user to the token of a real run would remove the write protection. It is refused.

## Reproduce the symptom

No model is called. Run it in Git Bash, on Windows, with `codex` on the path:

```
bash docs/proof/codex-sandbox-shell/preflight.sh <worktree> read-only 5
```

Exit 0 means that every required `cmd.exe` line started in each round. The lines for `ls` and Git Bash are for information and are
expected to fail. The investigator saw 25 of 25 `cmd.exe` commands pass and 0 of 5 for Git Bash. `sbx.sh` is the helper: it
reads the account name, the name of the home folder and the machine name from the environment at run time, and replaces them and each
SID in what it prints. A short (8.3) path can still hold a part of a name: read the output before you publish it.

## Two traps

1. **The fatal exit code reads as 0.** The runtime ends with 256, and a POSIX shell keeps the low eight bits. Judge the text and not the code alone. Two earlier reads were taken as runs of Git Bash; each of their bash commands had failed, and Codex had gone on over `cmd.exe`.
2. **A Codex configuration can name no sandbox by default.** Each launch names its sandbox, read-only or workspace-write: `-s` for `codex exec`, `-c sandbox_mode=...` for `codex sandbox`. The helper refuses any other mode.

## Not verified

- That the token of the test equals the token of Codex: the lists are of one kind, and the tokens are not identical.
- That the runtime stops because its shared objects give access to the user and to no SID of the restricting list (Inferred by the investigator; the permissions were not read).
- The `elevated` sandbox of Codex, Codex inside WSL, and older versions of Codex.
