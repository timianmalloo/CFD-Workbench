#!/usr/bin/env python3
"""shell-shape-guard.py - CT27's mechanical control: two shell shapes that hide a failure are refused.

1. A heredoc. A multi-line program is a file, then a run: a heredoc's quoting breaks in ways that
   still exit 0, and the program that ran is on no disk to inspect.
2. A pipeline before `git commit` or `git push` in one `&&` chain without `pipefail`. The pipe
   returns the last command's status, so a failed gate is hidden and the commit goes ahead.

Taken from CFD-Workbench (tools/hooks/no-heredoc.py, Ruling 104), where it runs on Claude Code
only; dream drm-0011 p11 brought it here for every host whose shell call the pack can see.

A heredoc is `<<` or `<<-`, a delimiter word (bare, quoted or `\\`-escaped), and a later line that is
exactly that word, outside quotes, so `1 << 3`, `git commit -m "a << b"` and a `<<<` here-string do not match. The pipe must
end in `&&` before the commit: `printf msg | git commit -F -` hides nothing. A chain ends at `;`, a newline,
`||` or `&`. `$( ... )` is not followed. An unclosed quote is allowed: an unreadable shape is no evidence.

Not seen: a script the command runs, `eval`, an alias, a function, a pipe inside `$( ... )` or backticks, a
pipe as the last step of a loop or an `if`, `bash -c "a | b" && git commit`, or a commit behind a wrapper with
arguments of its own (`timeout 60 git push`).

The reply per host is git-identity-guard.py's: exit 2 with the reason on stderr, except Antigravity
({"decision": "deny"} on stdout) and Codex (the nested `hookSpecificOutput` deny on stdout). No match prints nothing, so the host's permission mode decides.

Usage: shell-shape-guard.py --host claude|codex|grok|copilot|agy
"""
import argparse
import importlib.util
import json
import os
import re
import sys

for _stream in (sys.stdin, sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

HEREDOC_RX = re.compile(r"(?<!<)<<(?!<)-?[ \t]*(?:'([^'\n]+)'|\"([^\"\n]+)\"|\\?([A-Za-z_][\w.-]*))")
HEREDOC_REASON = ("shell-shape guard (CT27): a heredoc is not allowed; a multi-line program is a file, then a run. "
                  "Write the file with your file tool, then run it. For a commit message use `git commit -F <file>`.")
PREFIXES = {"env", "export", "sudo", "time", "command", "exec", "nohup", "!", "if", "then", "else", "elif", "do", "while",
            "until"}
PIPE_REASON = ("shell-shape guard (CT27): a pipeline before `git {}` in one && chain hides the exit status of the "
               "step it pipes. Redirect that step to a file and test its exit code (in bash, `set -o pipefail` first also works).")


def _identity_guard():
    """The sibling guard owns the per-host payload shapes; one list, not two."""
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "git-identity-guard.py")
    spec = importlib.util.spec_from_file_location("aif_identity_guard_shapes", path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


class Heredoc(Exception):
    """The scan met a heredoc where the shell would start one."""


def _heredoc_at(text, i, last):
    """Raise when `<<` at `i` opens a heredoc whose terminator line comes later. `last`: line -> its last offset."""
    match = HEREDOC_RX.match(text, i)
    if match and last.get(next(filter(None, match.groups())), -1) > i:
        raise Heredoc()


def _past(text, i, closer, last):
    """The index after `closer`, from just inside the opener: a quoted string or a substitution is one unit."""
    while i < len(text):
        ch = text[i]
        if ch == closer:
            return i + 1
        if ch == "\\":
            i += 2
        elif text.startswith("$(", i):
            i = _past(text, i + 2, ")", last)
        elif text.startswith("${", i):
            i = _past(text, i + 2, "}", last)
        elif ch == "`":
            i = _past(text, i + 1, "`", last)
        elif closer != '"' and ch == '"':
            i = _past(text, i + 1, '"', last)
        elif closer != '"' and ch == "'":
            i = text.index("'", i + 1) + 1
        elif closer == ")" and ch == "(":
            i = _past(text, i + 1, ")", last)
        elif closer == ")" and text.startswith("<<", i):
            _heredoc_at(text, i, last)
            i += 3 if text.startswith("<<<", i) else 2
        else:
            i += 1
    raise ValueError("unclosed " + closer)


def _tokens(text):
    """[(is_operator, text)] in order: quotes, escapes, comments, substitutions and redirections are resolved here."""
    out, word, i, size = [], [], 0, len(text)
    last, offset = {}, 0
    for line in text.split("\n") if "<<" in text else ():
        last[line.strip()] = offset
        offset += len(line) + 1

    def close():
        if word:
            out.append((False, "".join(word)))
            word.clear()

    while i < size:
        ch = text[i]
        if ch == "\\" and i + 1 < size:
            if text[i + 1] != "\n":
                word.append(text[i:i + 2])
            i += 2
        elif ch == "'":
            stop = text.index("'", i + 1)
            word.append(text[i + 1:stop])
            i = stop + 1
        elif ch in '"`' or text.startswith(("$(", "${", "<(", ">("), i):
            opened = 1 if ch in '"`' else 2
            stop = _past(text, i + opened, {"$(": ")", "${": "}", "<(": ")", ">(": ")"}.get(text[i:i + 2], ch), last)
            word.append(text[i + 1:stop - 1] if ch == '"' else text[i:stop])
            i = stop
        elif ch == "#" and not word:
            i = text.find("\n", i)
            i = size if i < 0 else i
        elif ch in " \t\r":
            close()
            i += 1
        elif ch in "<>" or (ch == "&" and text[i + 1:i + 2] == ">"):
            close()
            if text.startswith("<<", i) and not text.startswith("<<<", i):
                _heredoc_at(text, i, last)
            i += 1
            while i < size and text[i] in "<>&|" and not text.startswith(("<(", ">("), i):
                i += 1
        elif ch in "();\n|&":
            close()
            op = text[i:i + 2] if text[i:i + 2] in ("&&", "||", "|&") else ch
            out.append((True, op))
            i += len(op)
        else:
            stop = i + 1
            while stop < size and text[stop] not in " \t\r\n'\"\\<>&|();$`":
                stop += 1
            word.append(text[i:stop])
            i = stop
    close()
    return out


def _program(words):
    """(program, its arguments), past assignments, keywords and wrappers."""
    for i, word in enumerate(words):
        if word in PREFIXES or re.match(r"[A-Za-z_]\w*\+?=", word):
            continue
        name = re.split(r"[\\/]", word)[-1].lower()
        return (name[:-4] if name.endswith(".exe") else name), words[i + 1:]
    return "", []


def _commits(words, guard, hidden, pipefail, depth):
    """'commit' or 'push' when this simple command is one behind a hidden status, or runs a shell text that is."""
    program, args = _program(words)
    if program == "git":
        i = 0
        while i < len(args) and args[i].startswith("-"):
            i += 2 if args[i] in guard.GIT_OPTS_WITH_VALUE else 1
        verb = args[i] if i < len(args) else ""
        return verb if hidden and verb in ("commit", "push") else None
    flags = guard.SHELLS.get(program)
    at = next((i for i, a in enumerate(args) if flags and (a.lower() in flags or re.fullmatch(r"-[a-z]*c", a))), None)
    if at is not None and at + 1 < len(args) and depth < 3:
        return pipe_before_commit(args[at + 1], guard, hidden, pipefail or "pipefail" in args[:at], depth + 1)
    return None


def pipe_before_commit(command, guard, hidden=False, pipefail=False, depth=0):
    """'commit' or 'push' when one `&&` chain has a pipeline before it with no pipefail, else None. Raises Heredoc.

    One state per ( ) or { } level: `piped` is the pipeline being read, `last` the one that gave the level's
    latest status, `hidden` a pipeline whose status this chain has already passed with `&&`."""
    if not ("<<" in command or ("|" in command or hidden) and "git" in command):
        return None
    try:
        tokens = _tokens(command)
    except (ValueError, RecursionError):
        return None
    state = {"piped": False, "last": False, "hidden": hidden, "pipefail": pipefail}
    stack, words, before = [], [], ""
    for is_op, token in tokens + [(True, "\n")]:
        opens = token if not words and token == ("(" if is_op else "{") else None
        closes = not opens and ((is_op and token == ")") or (not is_op and token == "}" and not words))
        if not is_op and not opens and not closes:
            words.append(token)
            before = ""
            continue
        if words:
            verb = _commits(words, guard, state["hidden"], state["pipefail"], depth)
            if verb:
                return verb
            if words[0] == "set" and "pipefail" in words[1:]:
                state["pipefail"] = not words[words.index("pipefail") - 1].startswith("+")
        if opens:
            stack.append((opens, state))
            state = dict(state, piped=False, last=False)
        elif closes:
            inner = state["piped"] or (state["last"] and not words)
            if stack:
                kind, outer = stack.pop()
                outer["piped"] = outer["piped"] or inner
                outer["pipefail"] = state["pipefail"] if kind == "{" else outer["pipefail"]
                state = outer
        elif token in ("|", "|&"):
            state["piped"] = not state["pipefail"]
        elif token == "&&":
            state["hidden"], state["piped"] = state["hidden"] or state["piped"], False
        elif token == "\n" and before in ("|", "|&", "&&", "||") and not words:
            continue                                # the command goes on after the operator
        else:
            state["last"] = state["piped"] if words or state["piped"] else state["last"]
            state["piped"] = state["hidden"] = False
        words, before = [], token
    return None


def evaluate(host, payload):
    """Pure decision: the reason to block on, or None."""
    guard = _identity_guard()
    command = guard._command_text(host, payload)
    if not command:
        return None
    try:
        verb = pipe_before_commit(command, guard)
    except Heredoc:
        return HEREDOC_REASON
    return PIPE_REASON.format(verb) if verb else None


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("--host", choices=["claude", "codex", "copilot", "grok", "agy"], required=True)
    args = parser.parse_args(argv)
    try:
        payload = json.loads(sys.stdin.read() or "{}")
    except ValueError:
        return 0  # fail open: an unreadable payload must never block a real tool call
    reason = evaluate(args.host, payload) if isinstance(payload, dict) else None
    if not reason:
        return 0
    if args.host == "agy":
        print(json.dumps({"decision": "deny", "reason": reason}))
        return 0
    if args.host == "codex":
        print(json.dumps({"hookSpecificOutput": {"hookEventName": "PreToolUse", "permissionDecision": "deny",
                                                 "permissionDecisionReason": reason}}))
        return 0
    print(reason, file=sys.stderr)
    return 2


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:  # noqa: BLE001 - a guard must never break the host's tool call
        sys.exit(0)
