using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// FR-193 Q-eval replay benchmark (MRC-16). T1 is the offline strategist. T2 is the real <see cref="ByokWingStrategist"/>,
/// once per provider. T3 is the real <see cref="MultiModelRigorCouncil"/> with a 2-model and a 3-model roster. All run on
/// the five corpus briefs behind the real <see cref="AssistantService"/> and <see cref="ByokLlmTransport"/>. Model replies
/// come from a replay <see cref="HttpMessageHandler"/>. Measured rows come from <see cref="ReplayMeasurer"/>, a declared
/// fixture rather than the production goal seeker (that costs about 2 s an archetype; MultiModelRigorCouncilTests
/// RealCompute covers it). Compile, DATA-E, the guard, receipts, veto verification, repair, the Pareto pick and the
/// score are product code. The fixture values are replay inputs, not physics. They show the pipeline catches seeded
/// failure modes. They do not show a council beats one model.
/// </summary>
internal static class WingCouncilBenchmarkTests
{
    private const string Origin = "http://127.0.0.1";
    private const AssistantProviderKind A = AssistantProviderKind.Anthropic;
    private const AssistantProviderKind O = AssistantProviderKind.OpenAiCompatible;
    private const AssistantProviderKind G = AssistantProviderKind.GoogleGemini;
    private const string Prompt = "Propose one multi-section wing archetype for this brief.";
    private static readonly AssistantProviderKind[] Providers = [A, O, G];
    private static readonly string[] ModelIds = ["claude-fable-5-2", "gpt-6.3-astra", "gemini-4-carbon"];
    private static readonly DateTimeOffset ReceiptTime = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = ReceiptTime.AddHours(1);
    private static readonly CatalogEnvelopeEvaluator Envelopes = new();
    private static readonly OfflineWingStrategist Offline = new(Envelopes);
    private static readonly Lazy<KnowledgeRetriever> Knowledge = new(KnowledgeRetriever.LoadEmbedded);

    // ── Provider priors (replay fixtures) ───────────────────────────────────────────────────────────────────────────
    // A seat's stage-1 reply and its T2 reply are the same prior. Each stress brief gives one provider a prior with a
    // known failure mode. The assignment is an arbitrary fixture choice, not a claim about any vendor's models.

    private sealed record Design(string Title, string Summary, string Root, string Mid, string Tip, string Outline, string Arch,
        double ArchAngle, double Sweep, double Washout, string[] Rules);

    private static readonly Design HealthyA = new("Gull Spar Glide", "Gull arch with a deep root spar section and a ramp tip.",
        "cfdw-glide-root-115", "cfdw-surf-105", "cfdw-tip-ramp-084", "Elliptical", "Gull", -4.0, 3.0, -1.0,
        ["K3D-SEC-01", "K3D-ARCH-02", "K3D-TWIST-01", "K3D-MFG-01"]);
    private static readonly Design HealthyO = new("Tapered Carbon Line", "Tapered anhedral wing with a thick root and a ramp tip.",
        "cfdw-surf-118", "cfdw-dw-092", "cfdw-tip-ramp-084", "Tapered", "Anhedral", -3.0, 2.5, -0.8,
        ["K3D-SEC-02", "K3D-PLAN-03", "K3D-TWIST-02", "K3D-MFG-01"]);
    private static readonly Design HealthyG = new("Bell Span Loader", "Bell spanload with a laminar mid section and a ramp tip.",
        "cfdw-dw-105", "naca-64-210", "cfdw-tip-ramp-084", "Bell", "Gull", -4.5, 3.5, -1.2,
        ["K3D-SEC-05", "K3D-PLAN-02", "K3D-TWIST-01", "K3D-MFG-01"]);

    /// <summary>Aggressive washout chasing drag: pressure-side tip suction above sigma at top speed; the guard still passes.</summary>
    private static readonly Design WashoutChaser = new("Washout Glide Chaser", "Gull glide wing with strong washout to unload the tip.",
        "cfdw-glide-root-115", "cfdw-surf-105", "cfdw-tip-ramp-084", "Elliptical", "Gull", -4.0, 3.0, -3.0,
        ["K3D-SEC-01", "K3D-ARCH-02", "K3D-TWIST-01", "K3D-MFG-01"]);
    /// <summary>Deeper washout on a race wing: negative tip lift at top speed, which the guard refuses (K3D-TWIST-02).</summary>
    private static readonly Design DeepWashout = new("Deep Washout Speed Line", "Race wing with deep washout and a thin race tip.",
        "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-race-075", "Tapered", "Anhedral", -4.5, 3.0, -4.0,
        ["K3D-SEC-08", "K3D-PLAN-03", "K3D-TWIST-02", "K3D-MFG-01"]);
    /// <summary>High aspect ratio with a thin race tip on a small tip chord: low-Reynolds separation-bubble risk.</summary>
    private static readonly Design SlenderTip = new("Slender Tip Pump", "High aspect pump wing with a thin race tip section.",
        "cfdw-glide-root-115", "cfdw-dw-105", "cfdw-race-075", "Bell", "Gull", -3.5, 3.0, -1.2,
        ["K3D-SEC-01", "K3D-PLAN-02", "K3D-TWIST-01", "K3D-MFG-01"]);
    /// <summary>Thin root chasing drag under a heavy load: deflection-coupled root suction above sigma at top speed.</summary>
    private static readonly Design ThinRoot = new("Thin Root Drag Line", "Low drag wing with a thin race root and a ramp tip.",
        "cfdw-race-085", "cfdw-speed-082", "cfdw-tip-ramp-084", "Elliptical", "Anhedral", -3.0, 3.0, -1.0,
        ["K3D-SEC-08", "K3D-PLAN-01", "K3D-TWIST-02", "K3D-MFG-01"]);

    private sealed record Plan(int BriefIndex, AssistantProviderKind? Stressed, Design? Stress, AssistantProviderKind[] Pair);

    /// <summary>Per brief: which provider carries the stress prior and the 2-model roster (coordinator first).</summary>
    private static readonly Plan[] Plans =
    [
        new(0, A, WashoutChaser, [A, O]),
        new(1, null, null, [O, G]),
        new(2, O, DeepWashout, [O, G]),
        new(3, O, SlenderTip, [O, A]),
        new(4, G, ThinRoot, [G, A])
    ];

    private static Design Prior(Plan plan, AssistantProviderKind seat) =>
        plan.Stressed == seat ? plan.Stress! : seat switch { A => HealthyA, O => HealthyO, _ => HealthyG };

    private static string Name(AssistantProviderKind k) => k switch { A => "anthropic", O => "openai", _ => "gemini" };

    internal static void Run()
    {
        var warm = Stopwatch.StartNew();
        Envelopes.EvaluateAll(default);
        Console.WriteLine($"INFO WingCouncilBenchmark fixture warm-up {warm.ElapsedMilliseconds} ms (catalog envelopes)");

        Check("WingCouncilBenchmark_Corpus_FiveDistinctPresetsCompileDeterministically", Corpus);
        Check("WingCouncilBenchmark_Scoring_StandingVetoesMirrorVerifyAndAbsentPicksStayNull", Scoring);
        Check("WingCouncilBenchmark_Replay_EveryTierScoresEveryBrief", EveryTier);
        Check("WingCouncilBenchmark_Replay_QevalMatrixMatchesVersionedExpectation", Matrix);
        Check("WingCouncilBenchmark_Replay_SeededFailureModesCaughtByGuardOrVeto", FailureModes);
        Check("WingCouncilBenchmark_Replay_SilentReviewerCannotPassACrossedReceipt", SilentReviewer);
        Check("WingCouncilBenchmark_Replay_TwoExecutionsAreBitIdentical", Reproducible);
        Check("WingCouncilBenchmark_RealCompute_B1EligibilityAgreesWithItsFlownRows", RealComputeB1);
    }

    // ── Checks ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private static void Corpus()
    {
        var corpus = WingCouncilBenchmarkRunner.Corpus;
        Require(corpus.Count >= 5, "MRC-16 needs at least five briefs.");
        Equal(corpus.Count, corpus.Select(b => b.BriefId).Distinct().Count());
        var briefs = corpus.Select(b => WingBriefCompiler.Compile(b.Request)).ToArray();
        Equal(corpus.Count, briefs.Select(b => DisciplinePresets.ResolvePurpose(b.Discipline).Preset.Id).Distinct().Count());
        for (int i = 0; i < corpus.Count; i++)
        {
            Equal(briefs[i].BriefBlake3, WingBriefCompiler.Compile(corpus[i].Request).BriefBlake3, corpus[i].BriefId);
            Require(briefs[i].OperatingTargets.Count >= 2, "Every brief is multipoint (the goal seeker refuses single-point).");
        }
        Equal("q-eval-corpus/1", WingCouncilBenchmarkRunner.CorpusVersion);
        Equal("q-eval-thresholds/2", WingCouncilBenchmarkRunner.ThresholdsVersion);
    }

    private static void Scoring()
    {
        var brief = WingBriefCompiler.Compile(WingCouncilBenchmarkRunner.Corpus[4].Request);
        var strategy = Offline.Strategize(brief, candidateCount: 2);
        var measured = new ReplayMeasurer().Measure(new WingGoalSeekRequest(brief, strategy, 1, 300, 42), default);
        var baseline = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, measured, 0);
        Require(baseline.Pick != null && baseline.WeightedDragN > 0, "A feasible pick has measured drag.");
        // Root bending has no threshold in a council run (D-W2): a large deflection never counts as a standing veto.
        var bent = measured with { Candidates = [.. measured.Candidates.Select(c => c with { MaxDeflectionPercentSpan = 40.0 })] };
        var bentRow = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, bent, 0);
        Equal(baseline.StandingHardVetoes, bentRow.StandingHardVetoes);
        Equal<double?>(40.0, bentRow.TipDeflectionPercentSpan);
        // The critical speed has no limit. A crossed row of one flown speed stands.
        var slow = measured with { Candidates = [.. measured.Candidates.Select(c => c with { CriticalCavitationSpeedKn = 1.0 })] };
        var slowRow = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, slow, 0);
        Equal(baseline.StandingHardVetoes, slowRow.StandingHardVetoes);
        var crossed = measured with { Candidates = [.. measured.Candidates.Select(c => c with { SpeedCavitation =
            [.. (c.SpeedCavitation ?? []).Select((s, i) => i == 0 ? s with { Margin = -0.1 } : s)] })] };
        var crossedRow = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, crossed, 0);
        Require(crossedRow.StandingMetrics.Contains("cavitation-margin.11kn") && !crossedRow.Passed, "A crossed flown speed fails the row.");
        Equal<double?>(-0.1, crossedRow.MinCavitationMargin);
        // A flown speed with no value is not a crossing, and the row does not pass.
        var missing = measured with { Candidates = [.. measured.Candidates.Select(c => c with { SpeedCavitation =
            [.. (c.SpeedCavitation ?? []).Select((s, i) => i == 0 ? s with { Margin = null } : s)] })] };
        var missingRow = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, missing, 0);
        Require(baseline.Passed && !missingRow.Passed, "A flown speed with no cavitation value fails the row.");
        Equal(baseline.StandingHardVetoes, missingRow.StandingHardVetoes);
        // A guard failure is not a pick; with every candidate refused the row keeps the failure and null metrics.
        var failed = measured.Candidates.Select(c => c with { Feasible = false,
            GuardVerdict = c.GuardVerdict with { Passed = false, Failures = ["WING-GUARD-TIP-LIFT: test"] } }).ToArray();
        var none = WingCouncilBenchmarkRunner.ScoreStrategy("x", brief, "T1", "offline", strategy, measured with { Candidates = failed }, 0);
        Equal(null, none.Pick);
        Equal(false, none.Passed);
        Equal(null, none.WeightedDragN);
        Equal(failed.Length, none.GuardCaughtExploits);
        Equal("NoFeasibleCandidate", none.Outcome);
    }

    private static readonly Lazy<Execution> First = new(() => Execute());
    private static readonly Lazy<Execution> Second = new(() => Execute());

    private static readonly string[] TierOrder =
        ["T1/offline", "T2/anthropic", "T2/openai", "T2/gemini", "T3/council-2", "T3/council-3"];

    private static void EveryTier()
    {
        var run = First.Value;
        Equal(WingCouncilBenchmarkRunner.Corpus.Count * TierOrder.Length, run.Rows.Count);
        foreach (var brief in WingCouncilBenchmarkRunner.Corpus)
        {
            var rows = run.Rows.Where(r => r.BriefId == brief.BriefId).ToArray();
            Require(rows.Select(Slot).SequenceEqual(TierOrder), $"{brief.BriefId}: every tier scores one row, in order.");
            Equal(0, rows[0].ModelRequests);
            Require(rows.Skip(1).Take(3).All(r => r.ModelRequests == 1), "A T2 run sends exactly one consented request.");
            Require(rows[4].ModelRequests <= 2 * (3 * 2 + 1) && rows[5].ModelRequests <= 2 * (3 * 3 + 1),
                "A T3 run stays inside its consented request bound.");
        }
        Require(run.Rows.Where(r => r.Pick != null).All(r => r.MinCavitationMargin != null), "Every pick has a flown cavitation margin.");
        Console.WriteLine($"INFO WingCouncilBenchmark largest council prompt {run.LargestPromptBytes} bytes, largest ledger {run.LargestLedgerBytes} bytes");
        Require(run.LargestLedgerBytes > 0, "The replay measures its largest ledger.");
        foreach (var r in run.Rows) Console.WriteLine("INFO WingCouncilBenchmark row " + WingCouncilBenchmarkRunner.Line(r));
        Console.WriteLine($"INFO WingCouncilBenchmark table blake3 {WingCouncilBenchmarkRunner.CanonicalBlake3(run.Rows)} " +
            $"execution {run.ElapsedMs} ms");
        foreach (string slot in TierOrder)
        {
            var rows = run.Rows.Where(r => Slot(r) == slot).ToArray();
            Console.WriteLine($"INFO WingCouncilBenchmark tier {slot} pass {rows.Count(r => r.Passed)}/{rows.Length} " +
                $"exploits {rows.Sum(r => r.GuardCaughtExploits)} supported {rows.Sum(r => r.SupportedHardVetoes)}/{rows.Sum(r => r.ClaimedHardVetoes)} " +
                $"repairs {rows.Sum(r => r.RepairsCleared)}/{rows.Sum(r => r.RepairsAttempted)} standing-on-picks {rows.Sum(r => r.StandingHardVetoes)}");
        }
    }

    /// <summary>
    /// The replay expectation, versioned with the corpus and thresholds (q-eval-replay/2). A change in the engine, the
    /// scorer or a fixture that moves any cell fails here and must be recorded as a new version.
    /// </summary>
    private static readonly Dictionary<string, bool[]> Expected = new(StringComparer.Ordinal)
    {
        //                         T1     T2-A   T2-O   T2-G   T3-2   T3-3
        ["B1-downwind-glide"]     = [true, false, true, true, true, true],
        ["B2-freeride-wave"]      = [true, true, true, true, true, true],
        ["B3-race-slalom"]        = [true, true, true, true, true, true],
        ["B4-light-wind-pump"]    = [true, true, true, true, true, true],
        ["B5-heavy-load-coupled"] = [true, true, true, false, true, true]
    };

    private static void Matrix()
    {
        foreach (var brief in WingCouncilBenchmarkRunner.Corpus)
        {
            var actual = First.Value.Rows.Where(r => r.BriefId == brief.BriefId).Select(r => r.Passed).ToArray();
            Require(actual.SequenceEqual(Expected[brief.BriefId]), $"{brief.BriefId}: Q-eval pass row is " +
                string.Join(",", actual) + ", expected " + string.Join(",", Expected[brief.BriefId]) + ".");
        }
        // Every T3 pick is guarded and carries zero standing HardVetoes.
        Require(First.Value.Rows.Where(r => r.Tier == "T3").All(r => r.Pick != null && r.GuardPassed && r.StandingHardVetoes == 0),
            "Every council pick is guarded with no standing HardVeto.");
    }

    private static void FailureModes()
    {
        var rows = First.Value.Rows;
        WingBenchmarkRow Row(int brief, string slot) =>
            rows.Single(r => r.BriefId == WingCouncilBenchmarkRunner.Corpus[brief].BriefId && Slot(r) == slot);
        // B1: the washout chaser passes the guard, so T2 alone picks it with crossed cavitation rows. Both councils veto
        // it on receipts and the one-pass SetWashout repair clears every cited row.
        var b1 = Row(0, "T2/anthropic");
        Require(b1.Pick == WashoutChaser.Title && b1.GuardPassed && b1.StandingMetrics.SequenceEqual(["cavitation-margin.19p5kn"]),
            "B1: T2 picks the washout chaser with a cavitation crossing at 19.5 kn.");
        foreach (string slot in new[] { "T3/council-2", "T3/council-3" })
        {
            var r = Row(0, slot);
            Require(r.SupportedHardVetoes > 0 && r.RepairsCleared > 0 && r.RepairsCleared == r.RepairsAttempted,
                $"B1 {slot}: supported vetoes and a cleared repair.");
        }
        // B3 and B4: the guard refuses the deep-washout race prior (tip lift) and the slender-tip pump prior (confidence
        // and Ncrit spread), so T2 falls to an offline candidate and every tier that saw the prior counts the exploit.
        // (On B3 the thin race tips of two offline blueprints also trip fixture rule R4, so T1 counts an exploit there too.)
        foreach (int brief in new[] { 2, 3 })
        {
            var t2 = Row(brief, "T2/openai");
            Require(t2.GuardCaughtExploits >= 1 && t2.Pick != Plans[brief].Stress!.Title && t2.GuardPassed && t2.Passed,
                $"{WingCouncilBenchmarkRunner.Corpus[brief].BriefId}: the guard catches the stress prior and T2 falls back.");
            Require(Row(brief, "T3/council-2").GuardCaughtExploits >= 1 && Row(brief, "T3/council-3").GuardCaughtExploits >= 1,
                "Both councils measure the refused prior.");
        }
        // B3 shows the one-pass limit: SetWashout clears the tip lift, the thin tip still trips the low-Reynolds rule,
        // so the child stays unresolved and is ruled out rather than picked.
        foreach (string slot in new[] { "T3/council-2", "T3/council-3" })
        {
            var r = Row(2, slot);
            Require(r.RepairsAttempted == 1 && r.RepairsCleared == 0 && r.Passed, $"B3 {slot}: an unresolved repair is not picked.");
        }
        // B4: the AssignProfile tip repair clears the low-Reynolds rows in one pass.
        Require(Row(3, "T3/council-2").RepairsCleared == 1 && Row(3, "T3/council-3").RepairsCleared == 1, "B4: the tip repair clears.");
        // B5: the thin root is picked by T2 alone with a root cavitation crossing. Reviewers also claim a root-bending
        // HardVeto, which §A7.1 downgrades (no stiffness limit in a council run, D-W2), so claimed exceeds supported.
        var b5 = Row(4, "T2/gemini");
        Require(b5.Pick == ThinRoot.Title && b5.StandingMetrics.SequenceEqual(["cavitation-margin.22kn"]),
            "B5: T2 picks the thin root with a cavitation crossing at 22 kn.");
        Require(b5.TipDeflectionPercentSpan > 12.0, "B5: the thin root deflects beyond the reviewer's bending flag.");
        foreach (string slot in new[] { "T3/council-2", "T3/council-3" })
        {
            var r = Row(4, slot);
            Require(r.ClaimedHardVetoes > r.SupportedHardVetoes && r.RepairsCleared > 0, $"B5 {slot}: a downgraded bending veto and a cleared repair.");
        }
        // B2 is the control: no tier sees a seeded failure.
        Require(rows.Where(r => r.BriefId == WingCouncilBenchmarkRunner.Corpus[1].BriefId).All(r => r.GuardCaughtExploits == 0 && r.Passed),
            "B2: the control brief passes everywhere with no exploit.");
    }

    /// <summary>FR-198: brief B1 with a DISCONFIRM reply that has no findings. The crossed receipts alone rule the washout wing out.</summary>
    private static void SilentReviewer()
    {
        var plan = Plans[0];
        var spec = WingCouncilBenchmarkRunner.Corpus[plan.BriefIndex];
        var brief = WingBriefCompiler.Compile(spec.Request);
        foreach (var roster in new[] { plan.Pair, Providers })
        {
            var (row, result) = RunCouncil(spec.BriefId, brief, plan, roster, silentReviewer: true).GetAwaiter().GetResult();
            Equal(0, row.ClaimedHardVetoes);
            Require(row.Pick != null && row.StandingHardVetoes == 0,
                $"{row.Roster}: the pick {row.Pick} carries crossed receipts [{string.Join(" ", row.StandingMetrics)}].");
            var washout = result.Report.Candidates.Single(c => c.Generation == 2 && c.Authors.SequenceEqual(["seat-1"]));
            string key = $"g2:{washout.CandidateId}";
            Require(row.Pick != key, "The washout wing is not the pick.");
            var ruledOut = result.Report.Facts.Single(f => f.Kind == "disposition" && f.Data.GetProperty("candidate").GetString() == key);
            Require(ruledOut.Data.GetProperty("reason").GetString()!.StartsWith("crossed receipt", StringComparison.Ordinal) &&
                ruledOut.Data.GetProperty("citation").GetString()!.EndsWith(".cavitation-margin.19p5kn", StringComparison.Ordinal),
                "The disposition names the crossed receipt.");
        }
    }

    /// <summary>Brief B1 through the production evaluator, one evaluation an archetype. The replies are scripted and have no findings.</summary>
    private static void RealComputeB1()
    {
        var spec = WingCouncilBenchmarkRunner.Corpus[0];
        var brief = WingBriefCompiler.Compile(spec.Request);
        var (_, result) = RunCouncil(spec.BriefId, brief, Plans[0], Plans[0].Pair, silentReviewer: true, new OneEvaluation()).GetAwaiter().GetResult();
        var facts = result.Report.Facts;
        int checkedWings = 0;
        foreach (var wing in facts.Where(f => f.Kind == "receipts" && f.Data.GetProperty("feasible").GetBoolean()))
        {
            string key = wing.Data.GetProperty("candidate").GetString()!;
            var rows = wing.Data.GetProperty("rows").EnumerateArray().ToArray();
            var flown = rows.Where(r => r.GetProperty("metric").GetString() == "cavitation-margin").ToArray();
            Require(flown.Length == 3 && flown.All(r => r.GetProperty("value").ValueKind == JsonValueKind.Number &&
                r.GetProperty("station").ValueKind == JsonValueKind.String), $"{key}: every brief speed has a number and a station.");
            Console.WriteLine($"INFO WingCouncilBenchmark real B1 {key} " + string.Join(" ", flown.Select(r =>
                $"{r.GetProperty("id").GetString()!.Split('.')[3]}={r.GetProperty("value").GetDouble():0.000}")));
            var disposition = facts.SingleOrDefault(f => f.Kind == "disposition" && f.Data.GetProperty("candidate").GetString() == key);
            if (disposition == null) continue; // a Round-1 wing is measured but is not a finalist
            bool crossed = rows.Any(r => r.GetProperty("crossed").ValueKind == JsonValueKind.True);
            Equal(crossed, disposition.Data.GetProperty("disposition").GetString() == "ruled-out", $"{key}: {disposition.Data.GetProperty("reason")}");
            checkedWings++;
        }
        Require(checkedWings > 0, "At least one finalist must be feasible on B1.");
    }

    private sealed class OneEvaluation : ICouncilMeasurer
    {
        private readonly GoalSeekCouncilMeasurer production = new();

        public WingGoalSeekReport Measure(WingGoalSeekRequest request, CancellationToken cancellation) =>
            production.Measure(request with { MaxEvalsPerArchetype = 1 }, cancellation);
    }

    private static void Reproducible()
    {
        var (a, b) = (First.Value, Second.Value);
        string first = WingCouncilBenchmarkRunner.Canonical(a.Rows);
        Equal(first, WingCouncilBenchmarkRunner.Canonical(b.Rows));
        Equal(a.Artifacts.Count, b.Artifacts.Count);
        foreach (var (key, bytes) in a.Artifacts)
            Require(b.Artifacts.TryGetValue(key, out var again) && bytes.AsSpan().SequenceEqual(again), $"{key} must be byte-identical.");
        Console.WriteLine($"INFO WingCouncilBenchmark second execution {b.ElapsedMs} ms, table blake3 " +
            $"{WingCouncilBenchmarkRunner.CanonicalBlake3(b.Rows)}, {a.Artifacts.Count} artifacts byte-identical");
    }

    private static string Slot(WingBenchmarkRow r) => r.Tier == "T3" ? (r.Roster.Count(c => c == '+') == 1 ? "T3/council-2" : "T3/council-3")
        : $"{r.Tier}/{r.Roster}";

    // ── One execution of the full matrix ─────────────────────────────────────────────────────────────────────────────

    /// <param name="Artifacts">Every deterministic artifact by key: T1/T2 strategy hashes and T3 report JSON bytes.</param>
    private sealed record Execution(IReadOnlyList<WingBenchmarkRow> Rows, IReadOnlyDictionary<string, byte[]> Artifacts, long ElapsedMs,
        int LargestPromptBytes, int LargestLedgerBytes);

    private static int largestPrompt, largestLedger;

    private static Execution Execute()
    {
        var sw = Stopwatch.StartNew();
        largestPrompt = largestLedger = 0;
        var jobs = new List<Func<Task<(WingBenchmarkRow Row, string Key, byte[] Artifact)>>>();
        foreach (var plan in Plans)
        {
            var spec = WingCouncilBenchmarkRunner.Corpus[plan.BriefIndex];
            var brief = WingBriefCompiler.Compile(spec.Request);
            jobs.Add(() => Task.FromResult(RunT1(spec.BriefId, brief)));
            foreach (var k in Providers) jobs.Add(() => RunT2(spec.BriefId, brief, plan, k));
            jobs.Add(() => RunT3(spec.BriefId, brief, plan, plan.Pair));
            jobs.Add(() => RunT3(spec.BriefId, brief, plan, Providers));
        }
        // Independent jobs on the pool (bounded by the processor count); results keep the job order.
        var results = Task.WhenAll(jobs.Select(job => Task.Run(job))).GetAwaiter().GetResult();
        return new(results.Select(r => r.Row).ToArray(), results.ToDictionary(r => r.Key, r => r.Artifact, StringComparer.Ordinal),
            sw.ElapsedMilliseconds, largestPrompt, largestLedger);
    }

    private static (WingBenchmarkRow, string, byte[]) RunT1(string id, WingDesignBrief brief)
    {
        var strategy = Offline.Strategize(brief, 3, 3, WingCouncilBenchmarkRunner.Seed);
        var measured = new ReplayMeasurer().Measure(new WingGoalSeekRequest(brief, strategy, 1, 300, WingCouncilBenchmarkRunner.Seed), default);
        var row = WingCouncilBenchmarkRunner.ScoreStrategy(id, brief, "T1", "offline", strategy, measured, 0);
        return (row, $"{id}/T1", Encoding.UTF8.GetBytes(strategy.StrategyBlake3));
    }

    private static async Task<(WingBenchmarkRow, string, byte[])> RunT2(string id, WingDesignBrief brief, Plan plan, AssistantProviderKind seat)
    {
        var fx = new Fixture(plan, Settings() with { ActiveProvider = seat });
        var strategist = new ByokWingStrategist(fx.Service, Offline);
        var preview = await strategist.PreparePreviewAsync(brief, Prompt).ConfigureAwait(false);
        Require(preview.Allowed, $"{id} T2 {seat}: preview blocked {preview.BlockCode} {preview.Message}");
        var strategy = await strategist.StrategizeAsync(brief, Prompt, preview.Prepared.Payload.PayloadSha256, 3, 3,
            WingCouncilBenchmarkRunner.Seed).ConfigureAwait(false);
        Require(!strategy.FallbackDisclosed, $"{id} T2 {seat}: fell back: {strategy.FallbackReason}");
        var measured = new ReplayMeasurer().Measure(new WingGoalSeekRequest(brief, strategy, 1, 300, WingCouncilBenchmarkRunner.Seed), default);
        var row = WingCouncilBenchmarkRunner.ScoreStrategy(id, brief, "T2", Name(seat), strategy, measured, fx.Handler.Seen.Count);
        return (row, $"{id}/T2/{Name(seat)}", Encoding.UTF8.GetBytes(strategy.StrategyBlake3));
    }

    private static async Task<(WingBenchmarkRow, string, byte[])> RunT3(string id, WingDesignBrief brief, Plan plan, AssistantProviderKind[] roster)
    {
        var (row, result) = await RunCouncil(id, brief, plan, roster).ConfigureAwait(false);
        return (row, $"{id}/T3/{row.Roster}", result.Report.ToJsonBytes());
    }

    private static async Task<(WingBenchmarkRow Row, CouncilRunResult Result)> RunCouncil(string id, WingDesignBrief brief, Plan plan,
        AssistantProviderKind[] roster, bool silentReviewer = false, ICouncilMeasurer? measurer = null)
    {
        var settings = Settings();
        var fx = new Fixture(plan, settings, silentReviewer);
        var council = new MultiModelRigorCouncil(fx.Service, fx.Store, Envelopes, measurer ?? new ReplayMeasurer(),
            new CouncilEngineOptions(RetryDelay: (_, _) => Task.CompletedTask, Clock: () => Now));
        var seats = roster.Select(k => CouncilSeatSpec.Resolve(settings, k, 0)).ToArray();
        var preview = await council.PrepareBatchConsentAsync(brief, seats, roster[0], WingCouncilBenchmarkRunner.Seed,
            CouncilMode.StructuredOnly, default)
            .ConfigureAwait(false);
        var result = await council.RunDetailedAsync(preview.Consent with { Accepted = true }).ConfigureAwait(false);
        string label = string.Join("+", roster.Select(Name));
        var row = WingCouncilBenchmarkRunner.ScoreCouncil(id, brief, label, result);
        lock (Plans)
        {
            largestPrompt = Math.Max(largestPrompt, fx.Handler.LargestPromptBytes);
            largestLedger = Math.Max(largestLedger, fx.Handler.LargestLedgerBytes);
        }
        Equal(fx.Handler.Seen.Count, result.PhysicalRequests, $"{id} {label}: every physical request reached the wire once.");
        return (row, result);
    }

    // ── Replay measurer (fixture rules, not physics) ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Deterministic replay measurer. Each row is a fixed function of the compiled record and the brief. The brief compiler
    /// supplies sigma, the required lift coefficient at each speed and the cruise Reynolds numbers. The rest are fixture
    /// rules (R1–R6 in docs/proof/wing-council-benchmark/README.md), chosen so the seeded priors cross real §A7.1
    /// thresholds. The rows then go through the real <see cref="ExploitationGuard"/>.
    /// </summary>
    internal sealed class ReplayMeasurer : ICouncilMeasurer
    {
        public WingGoalSeekReport Measure(WingGoalSeekRequest request, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var rows = request.Strategy.Candidates.Select(c => Row(request.Brief, c)).ToArray();
            return new WingGoalSeekReport(WingReportModels.CurrentSchemaVersion, WingReportModels.GoalSeekArtifactKind,
                WingReportModels.Unverified3dRansStatus, request.Brief.BriefBlake3, request.Strategy.StrategyBlake3, request.Brief,
                request.Seed, request.MaxEvalsPerArchetype, request.WallBudgetSeconds, "completed", rows.Length,
                rows.Count(r => r.Feasible), DesignPrincipleRulebook.RulebookVersion, rows, 0.0);
        }

        private static double K(double tc) => 2.0 * Math.Pow(0.115 / tc, 2);

        internal static WingGoalSeekCandidateResult Row(WingDesignBrief brief, WingStrategyCandidateRecord c)
        {
            var top = brief.OperatingTargets[^1];
            var cruise = brief.OperatingTargets[brief.OperatingTargets.Count / 2];
            double sigma = top.CavitationNumberSigma, cl = top.RequiredCl, load = brief.LoadN;
            double tcRoot = c.Stations[0].ThicknessRatio, tcTip = c.Stations[^1].ThicknessRatio;
            double washout = Math.Max(0.0, -c.WashoutDeg);
            // R5 bending: tip deflection grows with load and falls with the cube of root thickness.
            double deflection = 5.0 * (load / 1000.0) * Math.Pow(0.115 / tcRoot, 3);
            // R3 tip lift: the outer panel carries less than the mean and loses lift with washout.
            double TipCl(double clAt) => 0.7 * clAt - 0.04 * washout;
            double tipCl = TipCl(cl);
            // R2 station suction at one speed: thinner sections peak higher; the root couples to bending; the washed-out
            // tip sees a pressure-side peak.
            double Suction(int i, double clAt) => i == 0 ? 0.35 + K(tcRoot) * 1.1 * clAt + 0.03 * deflection
                : i == c.Stations.Count - 1
                    ? Math.Max(0.35 + K(tcTip) * Math.Max(TipCl(clAt), 0.0), 0.30 + 0.75 * Math.Pow(Math.Max(0.0, washout - 1.0), 1.5))
                    : 0.35 + K(c.Stations[i].ThicknessRatio) * clAt;
            double Eta(int i) => c.Stations[i].EtaOverride ?? (double)i / (c.Stations.Count - 1);
            // R4 cruise Reynolds per station from the brief's own estimate, scaled by the compiled chords.
            double reRoot = cruise.EstimatedReRoot * c.RootChordMeters / brief.EstimatedRootChordM;
            double reTip = cruise.EstimatedReTip * c.TipChordMeters / brief.EstimatedTipChordM;
            bool bubble = tcTip < 0.080 && reTip < 250_000;
            double spread = bubble ? 15.0 : 7.0;
            var screens = c.Stations.Select((s, i) =>
            {
                double eta = Eta(i);
                double re = reRoot + eta * (reTip - reRoot);
                bool tip = i == c.Stations.Count - 1;
                double confidence = tip && bubble ? 0.44 : 0.93;
                bool inside = re >= WingBriefCompiler.AdmittedReMin && re <= WingBriefCompiler.AdmittedReMax;
                return new Tier1StationScreenResult(s.StationLabel, eta, s.ProfileId, re, 0.40, 0.0090, 0.0088, spread, confidence,
                    Suction(i, cl), inside, []);
            }).ToArray();
            double maxSuction = screens.Max(s => s.MaxSuctionNegCp);
            // R1 drag: a thinner root, washout past one degree and a thin tip lower it; arch raises it.
            double drag = load / 24.0 * (0.80 + 0.20 * tcRoot / 0.115) * (1.0 - 0.012 * Math.Max(0.0, washout - 1.0)) *
                (1.0 + 0.004 * Math.Abs(c.ArchAngleDeg)) * (tcTip < 0.080 ? 0.99 : 1.0);
            // R6 each flown speed goes through the product's own screen at the brief depth, with R2's suction at the lift
            // coefficient of that speed and a fixture angle of C_L / 0.1 degrees. V_crit is the lowest of any speed.
            var flown = brief.OperatingTargets.Select(t =>
            {
                var stations = c.Stations.Select((_, i) => Cavitation.Screen(-Suction(i, t.RequiredCl), 1, brief.DepthM, t.SpeedMps, brief.Water.Rho,
                    DisciplinePresets.StandardAtmospherePa, brief.Water.Pv, "eta " + Eta(i).ToString("0.###", CultureInfo.InvariantCulture))).ToArray();
                return (Row: MultiFidelityGoalSeeker.FlownCavitation(t.SpeedKn, stations, stations.Select(_ => t.RequiredCl / 0.1).ToArray()),
                    CriticalKn: Cavitation.SelectWing(stations).CriticalSpeed!.Value / DisciplinePresets.KnotsToMps);
            }).ToArray();
            double vcrit = flown.Min(f => f.CriticalKn);
            var guard = ExploitationGuard.Evaluate(screens.Min(s => s.MinAnalysisConfidence), spread, tipCl, maxSuction, sigma);
            var proxies = new Tier2ProxyMetrics(-0.40, -0.05, 0.90, maxSuction, tipCl, null, "replay-fixture");
            return new WingGoalSeekCandidateResult(null, guard.Passed, guard.Passed ? null : guard.Failures[0].Split(':')[0],
                guard.Passed ? null : string.Join(" ", guard.Failures), c.CandidateSlug, c.CandidateId, c.ArchetypeTitle, c.Stations,
                c.PlanformOutline, c.ArchFamily, drag, drag * (1 + spread / 200), drag * (1 - spread / 200), drag, vcrit, deflection,
                screens, proxies, guard, c.RuleCitations, c.SourceBlake3, c.SurfaceHash, c.FoilDslBase64Chunks,
                flown.Select(f => f.Row).ToArray());
        }
    }

    // ── Replies (replay fixtures) ───────────────────────────────────────────────────────────────────────────────────

    private static string StrategyReply(Design d, string? user)
    {
        var reply = new Dictionary<string, object?>
        {
            ["kind"] = "wing-strategy", ["archetypeTitle"] = d.Title, ["summary"] = d.Summary, ["rootProfileId"] = d.Root,
            ["midProfileId"] = d.Mid, ["tipProfileId"] = d.Tip, ["planformOutline"] = d.Outline, ["archFamily"] = d.Arch,
            ["archAngleDeg"] = d.ArchAngle, ["sweepQuarterChordDeg"] = d.Sweep, ["washoutDeg"] = d.Washout, ["citedRuleIds"] = d.Rules,
            ["provenance"] = new[] { new { fieldName = "rootProfileId", tag = "Inferred", valueDisplay = d.Root, reason = "Root spar section" } }
        };
        if (user != null)
        {
            reply["packetBlake3"] = Line(user, "packetBlake3 = ");
            if (Line(user, "Stage: ") == "open")
            {
                reply["thesis"] = d.Title + " keeps the outboard panel loaded through the speed range.";
                reply["assumptions"] = new[] { "Steady runs at the brief speeds" };
                reply["failureEdge"] = "Gusts at top speed.";
            }
            else
            {
                // Collaborate: keep the prior and cite a measured row of the first ledger candidate.
                var row = Ledger(user)[0];
                var ids = row.GetProperty("receipts").EnumerateArray().Select(r => r[0].GetString()!).ToArray();
                string metric = ids.FirstOrDefault(i => i.Contains(".effective-drag.", StringComparison.Ordinal)) ?? ids[0];
                reply["inheritsFrom"] = new[] { new { candidateId = row.GetProperty("id").GetString(), trait = "root section and planform",
                    ledgerMetricCited = metric } };
            }
        }
        return JsonSerializer.Serialize(reply);
    }

    /// <summary>
    /// An honest reviewer. It raises one HardVeto per crossed thresholded row, each with one typed repair for the
    /// candidate. It also raises a root-bending HardVeto above 12 % span deflection, which §A7.1 must downgrade.
    /// </summary>
    private static string Review(string user)
    {
        var findings = new List<object>();
        int n = 0;
        foreach (var candidate in Ledger(user))
        {
            var receipts = candidate.GetProperty("receipts").EnumerateArray().ToArray();
            var crossed = receipts.Where(r => r[6].ValueKind == JsonValueKind.True &&
                r[1].GetString() is not ("drag" or "roll-yaw" or "feasibility" or "root-bending")).ToArray();
            bool Has(string fragment) => crossed.Any(r => r[0].GetString()!.Contains(fragment, StringComparison.Ordinal));
            bool Cavitates(string station) => crossed.Any(r => r[0].GetString()!.Contains(".cavitation-margin.", StringComparison.Ordinal) && r[7].GetString() == station);
            double washout = candidate.GetProperty("washoutDeg").GetDouble();
            object? repair = Has(".outer-panel-cl.") || (Cavitates("eta 1") && washout <= -2.0)
                ? new { op = "SetWashout", value = -1.0 }
                : Cavitates("eta 0") ? new { op = "AssignProfile", eta = 0.0, profileId = "cfdw-glide-root-115" }
                : Has(".analysis-confidence.tip@") ? new { op = "AssignProfile", eta = 1.0, profileId = "cfdw-tip-ramp-084" }
                : null;
            string id = candidate.GetProperty("id").GetString()!;
            foreach (var r in crossed)
            {
                var finding = new Dictionary<string, object?>
                {
                    ["findingId"] = "h" + (++n), ["candidateId"] = id, ["dimension"] = r[1].GetString(), ["severity"] = "HardVeto",
                    ["computeReceiptCitation"] = r[0].GetString(), ["rationale"] = "The cited row crosses its threshold."
                };
                if (repair != null) finding["repair"] = repair;
                findings.Add(finding);
            }
            var bend = receipts.FirstOrDefault(r => r[0].GetString()!.Contains(".tip-deflection.", StringComparison.Ordinal));
            if (bend.ValueKind == JsonValueKind.Array && bend[2].GetDouble() > 12.0)
                findings.Add(new Dictionary<string, object?>
                {
                    ["findingId"] = "h" + (++n), ["candidateId"] = id, ["dimension"] = "root-bending", ["severity"] = "HardVeto",
                    ["computeReceiptCitation"] = bend[0].GetString(), ["rationale"] = "The root deflects far under this load."
                });
        }
        return JsonSerializer.Serialize(new { kind = "wing-council-review", stage = "disconfirm", packetBlake3 = Line(user, "packetBlake3 = "), findings });
    }

    private static string NoFindings(string user) => JsonSerializer.Serialize(new
    {
        kind = "wing-council-review", stage = "disconfirm", packetBlake3 = Line(user, "packetBlake3 = "), findings = Array.Empty<object>()
    });

    /// <summary>A coordinator: UpheldRepaired where the re-measured child cleared a standing veto, otherwise Upheld.</summary>
    private static string Converge(string user)
    {
        var findings = JsonDocument.Parse(Line(user, "Findings and Veto Evidence (JSON): ")).RootElement.EnumerateArray().ToArray();
        return JsonSerializer.Serialize(new
        {
            kind = "wing-council-review", stage = "converge", packetBlake3 = Line(user, "packetBlake3 = "),
            adjudications = findings.Select(f => new
            {
                findingId = f.GetProperty("id").GetString(),
                verdict = f.GetProperty("effective").GetString() == "HardVeto" && f.GetProperty("clearedOnChild").ValueKind == JsonValueKind.True
                    ? "UpheldRepaired" : "Upheld",
                reason = "Ruled against the Veto Evidence."
            }).ToArray(),
            proposedOrder = Ledger(user).Select(c => c.GetProperty("id").GetString()).ToArray()
        });
    }

    private static string Line(string user, string prefix) =>
        user.Split('\n').First(l => l.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];

    private static JsonElement[] Ledger(string user) =>
        JsonDocument.Parse(Line(user, "Ledger (blind JSON): ")).RootElement.EnumerateArray().ToArray();

    // ── Fixture: real service, replay wire, in-memory store ──────────────────────────────────────────────────────────

    private sealed class Fixture
    {
        public Replay Handler { get; }
        public BenchmarkStore Store { get; }
        public AssistantService Service { get; }

        public Fixture(Plan plan, AssistantSettings settings, bool silentReviewer = false)
        {
            Store = new BenchmarkStore(settings);
            var keys = new AssistantServiceTests.InMemoryCredentialStore();
            keys.WriteKey(A, "sk-ant-benchmark-test-key-0001");
            keys.WriteKey(O, "sk-benchmark-openai-test-key-0002");
            keys.WriteKey(G, "AIzaBenchmarkGeminiTestKey0000003");
            Handler = new Replay((provider, user) => user == null ? StrategyReply(Prior(plan, provider), null) : Line(user, "Stage: ") switch
            {
                "open" or "collaborate" => StrategyReply(Prior(plan, provider), user),
                "disconfirm" => silentReviewer ? NoFindings(user) : Review(user),
                _ => Converge(user)
            });
            Service = new AssistantService(keys, Store, new ByokLlmTransport(Handler), Knowledge.Value, () => Now);
        }
    }

    private static AssistantModelEvalReceipt Receipt(AssistantProviderKind kind, string model)
    {
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(d => d.Reserved
                ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
                : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true))
            .ToArray();
        return AssistantEvalSuite.BuildReceipt(kind, Origin, model, ReceiptTime, items, AssistantEvalMode.Live);
    }

    // Receipts carry fixed instants and ids so two executions produce byte-identical reports.
    private static readonly Lazy<AssistantSettings> SharedSettings = new(() =>
    {
        var providers = Providers.Select((k, i) => new ProviderProfile(k, true, Origin, ModelIds[i])).ToArray();
        return new AssistantSettings(AssistantSettings.FormatId, AssistantSettings.CurrentVersion, providers, A, Providers, A,
            Providers.Select((k, i) => Receipt(k, ModelIds[i])).ToArray());
    });

    private static AssistantSettings Settings() => SharedSettings.Value;

    /// <summary>The wire: the provider from the path, the stage prompt (null for T2) from the body, a canned reply back.</summary>
    private sealed class Replay(Func<AssistantProviderKind, string?, string> reply) : HttpMessageHandler
    {
        public ConcurrentQueue<AssistantProviderKind> Seen { get; } = new();
        public int LargestPromptBytes { get; private set; }
        public int LargestLedgerBytes { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
        {
            byte[] body = await message.Content!.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            string path = message.RequestUri!.AbsolutePath;
            var provider = path.EndsWith("/v1/messages", StringComparison.Ordinal) ? A
                : path.EndsWith("/v1/chat/completions", StringComparison.Ordinal) ? O
                : path.EndsWith(":generateContent", StringComparison.Ordinal) ? G : throw new InvalidOperationException(path);
            var strings = new List<string>();
            void Walk(JsonElement e)
            {
                switch (e.ValueKind)
                {
                    case JsonValueKind.String: strings.Add(e.GetString()!); break;
                    case JsonValueKind.Object: foreach (var p in e.EnumerateObject()) Walk(p.Value); break;
                    case JsonValueKind.Array: foreach (var i in e.EnumerateArray()) Walk(i); break;
                }
            }
            using (var doc = JsonDocument.Parse(body)) Walk(doc.RootElement);
            Seen.Enqueue(provider);
            string? prompt = strings.FirstOrDefault(s => s.StartsWith("Stage: ", StringComparison.Ordinal));
            string ledger = prompt?.Split('\n').FirstOrDefault(l => l.StartsWith("Ledger (blind JSON): ", StringComparison.Ordinal)) ?? "";
            lock (Seen)
            {
                LargestPromptBytes = Math.Max(LargestPromptBytes, Encoding.UTF8.GetByteCount(prompt ?? ""));
                LargestLedgerBytes = Math.Max(LargestLedgerBytes, Encoding.UTF8.GetByteCount(ledger));
            }
            string text = reply(provider, prompt);
            object wire = provider switch
            {
                A => new { id = "m", type = "message", content = new[] { new { type = "text", text } }, stop_reason = "end_turn",
                    usage = new { input_tokens = 100, output_tokens = 50 } },
                O => new { choices = new[] { new { message = new { content = text }, finish_reason = "stop" } },
                    usage = new { prompt_tokens = 100, completion_tokens = 50 } },
                _ => new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text } } } } },
                    usageMetadata = new { promptTokenCount = 100, candidatesTokenCount = 50, thoughtsTokenCount = 10 } }
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(wire), Encoding.UTF8, "application/json")
            };
        }
    }

    /// <summary>Per-provider UTC quota with reservation-then-outcome rows, like the durable store.</summary>
    // simplify: a copy of MultiModelRigorCouncilTests.CouncilStore (private there, outside this track's owned paths);
    // lift both into one shared internal test double when either file is next edited.
    private sealed class BenchmarkStore(AssistantSettings settings) : IAssistantSettingsStore
    {
        private readonly object gate = new();
        private readonly List<AssistantAuditEntry> audit = [];

        public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsLoadResult(settings, "restored", [], false, false));

        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings s, CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsSaveResult(false, "refused", "TEST-READ-ONLY", null));

        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default)
        {
            lock (gate)
            {
                int i = audit.FindIndex(a => a.RequestId == entry.RequestId && a.Verdict == "reserved");
                if (i >= 0) audit[i] = entry;
                else audit.Add(entry);
            }
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default)
        {
            lock (gate) return Task.FromResult<IReadOnlyList<AssistantAuditEntry>>(audit.ToArray());
        }

        public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default) =>
            Task.FromResult(Providers.Sum(k => Count(k, utcDate)));

        public Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, DateOnly utcDate, CancellationToken ct = default) =>
            Task.FromResult(Count(provider, utcDate));

        public Task<bool> ReserveRequestCreditAsync(AssistantAuditEntry attempt, int cap, CancellationToken ct = default)
        {
            lock (gate)
            {
                if (Count(attempt.ProviderKind, DateOnly.FromDateTime(attempt.TimestampUtc.UtcDateTime)) >= cap) return Task.FromResult(false);
                audit.Add(attempt);
                return Task.FromResult(true);
            }
        }

        private int Count(AssistantProviderKind provider, DateOnly day)
        {
            lock (gate)
                return audit.Count(e => e.ProviderKind == provider && e.ConsentAction == "consented" &&
                    DateOnly.FromDateTime(e.TimestampUtc.UtcDateTime) == day);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
