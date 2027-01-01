#!/usr/bin/env python3
"""FR-355. Flag fail-open tolerance checks in C# test comparison helpers.

Inline comparisons in ordinary test bodies are NOT covered. This source
convention check scans selected methods and assigned Func, Action or explicitly
typed var lambdas. It does not identify inline LINQ predicates as helpers,
follow data flow, or detect NaN lost in reductions such as Max.

Ranges require strict bounds on the same floating-point parameter. With only
array or Point inputs, look for Abs or d against a tolerance, since delta and
worst can be accumulators. Review other spellings, untyped callbacks, complex
expressions and nonstandard C# literals by hand.

A line that compares sizes to sort them, and judges nothing, says so: // nan-ok: <reason>.
"""

import argparse
from pathlib import Path
import re
import sys

# A console that cannot show a sign must not end the gate.
for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        _stream.reconfigure(encoding="utf-8", errors="replace")

TESTS = Path(__file__).resolve().parents[1] / "tests"
PROJECTS = ("Analysis", "Cli", "Core", "Desktop")

METHOD = re.compile(r"\b(?:void|bool|double|float|List<string>)\s+(\w+)\s*\(([^;{}]*?)\)\s*(?:\{|=>)")
LAMBDA = re.compile(
    r"\b(var|(?:Func|Action)\s*<[^;{}<>]+>)\s+(\w+)\s*=\s*(?:static\s+)?"
    r"(?:\(([^();{}]*)\)|(\w+))\s*=>\s*\{?")
INPUT = re.compile(r"\b(?:double|float|Point)\b")
SCALAR = re.compile(r"\b(?:double|float)\??\s+(\w+)")
TRIVIA = re.compile(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\\n])*"', re.S)
OUTSIDE = re.compile(
    r"\bAbs\s*\([^;{}&|<>]*?\)(?:\s*[/\*]\s*[\w.]+)?\s*>"
    r"|\bd\s*>=?\s*(?:t|\w*tol(?:erance)?)\b"
    r"|\b\w*tol(?:erance)?\s*<=?\s*(?:MathF?\s*\.\s*)?Abs\s*\(", re.I)
NAMED_ERROR = re.compile(r"\b(?:diff(?:erence)?|delta|error|worst|gap)\s*>"
                         r"|(?<!=)>\s*\w*tol(?:erance)?\b", re.I)
MARKED = re.compile(r"[^\n]*// nan-ok: \w[^\n]*")
RANGE = re.compile(r"\b(\w+)\s*<\s*[-+\w.]+\s*\|\|\s*\1\s*>(?!=)")


def helpers(code):
    for method in METHOD.finditer(code):
        name, args = method.groups()
        paired = "expected" in args and "actual" in args
        if INPUT.search(args) or paired:
            yield method, name, SCALAR.findall(args), paired
    for assignment in LAMBDA.finditer(code):
        delegate, name, args, single = assignment.groups()
        args = args or single or ""
        if INPUT.search(args):
            yield assignment, name, SCALAR.findall(args), False
        elif delegate != "var":
            # Pair inferred parameters with input types only. Func's last type is its result.
            types = delegate.split("<")[1][:-1].split(",")
            if delegate.startswith("Func"):
                types.pop()
            if any(INPUT.search(t) for t in types):
                scalars = [a.strip() for t, a in zip(types, args.split(","))
                           if t.strip() in ("double", "double?", "float", "float?")]
                yield assignment, name, scalars, False


def violations(source):
    code = MARKED.sub(lambda m: " " * len(m[0]), source)
    code = TRIVIA.sub(lambda m: " " * len(m[0]), code)
    for method, name, scalars, paired in helpers(code):
        start = method.end()
        if not method[0].endswith("{"):
            end = code.find(";", start)
            if end < 0:
                end = len(code)
        else:
            depth = 1
            for brace in re.finditer(r"[{}]", code[start:]):
                depth += 1 if brace[0] == "{" else -1
                if depth == 0:
                    end = start + brace.start()
                    break
            else:
                end = len(code)
        bad = OUTSIDE.search(code, start, end)
        if not bad and (scalars or paired):
            bad = NAMED_ERROR.search(code, start, end)
        if not bad and scalars:
            bad = next((m for m in RANGE.finditer(code, start, end) if m[1] in scalars), None)
        if bad:
            yield name, source.count("\n", 0, bad.start()) + 1


def self_test():
    cases = [
        ("if (Math.Abs(expected - actual) > 1e-9) throw new Exception();", True),
        ("if (actual is null || Math.Abs(expected - actual.Value)\n / scale > rel) Fail();", True),
        ("var difference = Math.Abs(a-b); if (difference > limit) Fail();", True),
        ("if (d > tolerance) { Fail(); }", True),
        ("if (Math.Abs(expected - actual.Value) / Math.Abs(expected) > 1e-4) Fail();", True),
        ("if (!(Math.Abs(expected - actual) <= tolerance)) Fail();", False),
        ("if (Math.Abs(a-b) / scale <= limit) return; Fail();", False),
        ("if (actual is null || !(Math.Abs(expected - actual.Value) <= tol)) Fail();", False),
        ('// if (difference > tol)\nLog("Math.Abs(x) > tolerance");', False),
    ]
    sources = [("static void Near(double expected, double? actual) {" + body + "}", rejected)
               for body, rejected in cases]
    sources += [
        ("bool Outside(double d, double t) => d > t;", True),
        ("bool Outside(double d, double tolerance) => d >= tolerance;", True),
        ("bool Outside(double x) => tolerance < Math.Abs(x);", True),
        ("bool Outside(double x) => tol <= Abs(x);", True),
        ("void Range(double x, double lo, double hi) { if (x < lo || x > hi) Fail(); }", True),
        ("double Check(double x) { if (Abs(x) > 1) Fail(); return x; }", True),
        ("void Check(double[] xs) { if (Math.Abs(xs[0]) > 1) Fail(); }", True),
        ("void Check(Point p) { if (Math.Abs(p.X) > 1) Fail(); }", True),
        ("Func<double, double, bool> outside = (d, t) => d > t;", True),
        ("Func<double, bool> outside = x => x < lo || x > hi;", True),
        ("Func<double, bool> outside = (double x) => x < lo || x > hi;", True),
        ("Action<double> check = x => { if (Math.Abs(x) > tol) Fail(); };", True),
        ("var outside = (double x) => Math.Abs(x) > 1;", True),
        ("bool Inside(double x, double lo, double hi) => x >= lo && x <= hi;", False),
        ("bool Inside(double x) => tolerance >= Math.Abs(x);", False),
        ("void Sort(double x) {\nif (Math.Abs(x) > 1) // nan-ok: sorts faces, judges none\n  Put();\n}", False),
        ("void Sort(double x) {\nif (Math.Abs(x) > 1) // nan-ok:\n  Put();\n}", True),
        ("void Sort(double x) {\nif (Math.Abs(x) > 1) // nan-ok: sorts\n  Put();\nif (Math.Abs(x) > tol) Fail();\n}", True),
        ("bool Different() => values.Any(v => Math.Abs(v) > 0);", False),
        ("double Clamp(double x) { if (x <= 0 || x >= 1) return 0; return x; }", False),
        ("double MaxDelta(double[] xs) { if (delta > worst) worst = delta; return worst; }", False),
        ("bool Bad(double[] xs) { if (worst > tol) return false; return true; }", False),
        ("bool Bad(double[] xs) => !(Quality(xs) >= tol);", False),
        ("bool Invalid(int x, int lo, int hi) => x < lo || x > hi;", False),
        ("Func<int, double> clamp = i => Math.Abs(i) > 10 ? 10 : i;", False),
        ("bool Test(double x, int i) => i < lo || i > hi;", False),
    ]
    failed = [source for source, rejected in sources if bool(list(violations(source))) != rejected]
    if failed:
        return "FAIL check-nan-helpers self-test " + repr(failed)
    return f"PASS check-nan-helpers self-test ({len(sources)} cases)"


def check():
    bad = []
    files = sorted(p.relative_to(TESTS) for p in TESTS.rglob("*.cs")
                   if not {"bin", "obj"} & set(p.relative_to(TESTS).parts))
    for project in PROJECTS:
        if not any(p.parts[0] == f"CfdWorkbench.{project}.Tests" for p in files):
            return f"FAIL check-nan-helpers no sources for {project}"
    for path in files:
        for name, line in violations((TESTS / path).read_text(encoding="utf-8-sig")):
            bad.append(f"{path.as_posix()}:{line} {name}")
    if bad:
        return f"FAIL check-nan-helpers ({len(bad)}) use !(difference <= tolerance): " + ", ".join(bad)
    return f"PASS check-nan-helpers ({len(files)} files, {len(PROJECTS)} projects)"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    result = self_test() if parser.parse_args().self_test else check()
    print(result)
    sys.exit(int(result.startswith("FAIL")))
