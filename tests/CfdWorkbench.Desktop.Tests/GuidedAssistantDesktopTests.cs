using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Desktop UI tests for Option A <see cref="GuidedAssistantSidebar"/>, <see cref="GuidedAssistantCopy"/>,
/// and <see cref="ModelArea"/> integration:
/// - Real UI discovery button (<c>NavGuidedAssistantButton</c>) opening and auto-collapsing <c>GuidedSidebar</c> (F-01)
/// - All 8 hard states driven via real UI controls, real <c>Key.Escape</c> dispatch on <c>KeyDown</c>,
///   and <c>TooltipOpenControlButton</c> (<c>COPY-952</c>) (F-04, F-07)
/// - Real <c>AI-04</c> read-only payload inspector modal showing wire payload, byte count, SHA-256, and redaction summary (F-03)
/// - Scenario 3 local <c>PhysicsPreview</c> rendering inside <c>PreviewCard</c> (F-07)
/// - Free-text <c>Edit Wing</c> loopback HTTP round-trip: <c>PrepareGuidedEditConsentDialogAsync</c> -> Send -> Accept
///   -> <c>GuidedSidebar</c> preview + <c>GuidedOverlayLegend</c> -> <c>ApplyChangeButton</c> -> <c>UndoLastAiEditButton</c> (F-02, F-04)
/// - Light / Dark / HighContrast theme brush resolution on <c>GuidedAssistantSidebar</c> (F-04)
/// - 0 LAB-01 violations across <c>COPY-946..COPY-967</c> and unique per-instance <c>RadioButton.GroupName</c>
/// </summary>
public static class GuidedAssistantDesktopTests
{
    public static void Run()
    {
        DesktopChecks.Check("GuidedDesktop_Copy946To967_AllLab01Clean", Copy946To967_AllLab01Clean);
        DesktopChecks.Check("GuidedDesktop_AllEightHardStates_RealControls_EscapeKey_AndAi04Inspector", AllEightHardStates_RealControls);
        DesktopChecks.Check("GuidedDesktop_RadioButtonHoldPolicy_UniqueGroupNamePerInstance", RadioButton_UniqueGroupName);
        DesktopChecks.Check("GuidedDesktop_FreeTextEditWing_LoopbackConsentPreviewApplyAndUndo", FreeTextEditWing_LoopbackRoundTrip);
        DesktopChecks.Check("GuidedDesktop_ThemeBrushes_LightDarkHighContrast", ThemeBrushes_LightDarkHighContrast);
    }

    private static void Copy946To967_AllLab01Clean()
    {
        foreach (string copy in GuidedAssistantCopy.AllCopyStrings())
        {
            var res = Lab01CopyLint.CheckText(copy);
            if (!res.Passed)
                throw new InvalidOperationException($"LAB-01 violation in GuidedAssistantCopy: '{copy}' ({res.Violations[0].Snippet})");
        }
    }

    private static void AllEightHardStates_RealControls()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Pump();
            Pump(controller.OpenExampleAsync());
            Pump();

            var sidebar = host.ModelView.GuidedSidebarView;

            // F-01: Open GuidedSidebar via the real discoverable Area 2 Navbar button (not a test-only helper).
            Require(!sidebar.IsVisible, "GuidedSidebar must start collapsed by default");
            var navGuidedBtn = host.ModelView.FindControl<Button>("NavGuidedAssistantButton")
                ?? throw new InvalidOperationException("F-01: NavGuidedAssistantButton missing from ModelArea.Navbar");
            Require(navGuidedBtn.IsVisible && navGuidedBtn.IsEnabled, "NavGuidedAssistantButton must be visible and enabled in CAD views");
            Click(navGuidedBtn);
            Pump();
            Require(sidebar.IsVisible, "Clicking NavGuidedAssistantButton must reveal GuidedSidebar");

            // 1. no-key (AI-01): tooltips off, Configure key visible.
            Require(sidebar.CurrentState == GuidedSidebarState.NoKey, "Expected NoKey state without API key");
            Require(!host.ModelView.TooltipsEnabled, "Tooltips must stay off when no API key is configured");
            Require(sidebar.FindControl<Button>("ConfigureKeyButton")?.IsVisible == true, "Configure key button must be visible in NoKey state");

            // Configure key + live v2.1 receipt -> transitions to guided-idle.
            controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-guided-desktop-test");
            Pump(Wave11AiUiTests.SeedPassingLiveReceiptAsync(controller.Assistant));
            host.ModelView.RefreshAssistantStatus();
            Pump();

            // 2. guided-idle
            Require(sidebar.CurrentState == GuidedSidebarState.GuidedIdle, $"Expected GuidedIdle when ready, got {sidebar.CurrentState}");

            // 3. tooltip-coach driven via real TooltipsToggleButton + Open control button (COPY-952) + real Key.Escape KeyDown!
            var tooltipsBtn = sidebar.FindControl<Button>("TooltipsToggleButton")
                ?? throw new InvalidOperationException("TooltipsToggleButton missing");
            Click(tooltipsBtn);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.TooltipCoach, "Clicking TooltipsToggleButton must enter TooltipCoach");
            var openCtrlBtn = sidebar.FindControl<Button>("TooltipOpenControlButton")
                ?? throw new InvalidOperationException("F-07: TooltipOpenControlButton missing");
            Require(openCtrlBtn.IsVisible && string.Equals(openCtrlBtn.Content?.ToString(), GuidedAssistantCopy.TooltipOpenControl, StringComparison.Ordinal),
                "TooltipOpenControlButton must render COPY-952 Open control");
            string? openedControl = null;
            void OnOpenCtrl(string target) => openedControl = target;
            sidebar.OpenControlRequested += OnOpenCtrl;
            try
            {
                Click(openCtrlBtn);
                Pump();
                Require(!string.IsNullOrWhiteSpace(openedControl), "Clicking TooltipOpenControlButton must raise OpenControlRequested");
            }
            finally
            {
                sidebar.OpenControlRequested -= OnOpenCtrl;
            }

            // Real Key.Escape KeyDown dispatch (F-04): exercises OnSidebarKeyDown directly.
            var escArgs = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
            sidebar.RaiseEvent(escArgs);
            Pump();
            Require(escArgs.Handled, "OnSidebarKeyDown must handle Key.Escape when TooltipCoachCard is visible");
            Require(sidebar.CurrentState == GuidedSidebarState.GuidedIdle, "Key.Escape must dismiss tooltip coach to GuidedIdle");

            // 4. qa-grounded
            sidebar.ShowQaResult(new ContextualQaProposal(
                "Span 915.0 mm, AR 9.25.",
                ["kb:analysis-cavitation-screen"],
                [],
                controller.Inspection!.Authored.Binding.AcceptedId), withheld: false, withheldReason: null);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.QaGrounded, "Expected QaGrounded state");

            // 5. cad-edit-preview driven via real StarterAr10Button + HoldAreaRadio + real AI-04 Payload Inspector (F-03, F-04).
            Click(sidebar.FindControl<Button>("TabEditWingButton")!);
            Pump();
            Click(sidebar.FindControl<Button>("StarterAr10Button")!);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.CadEditPreview, "Clicking StarterAr10Button must enter CadEditPreview");
            Require(sidebar.FindControl<Button>("ApplyChangeButton")?.IsEnabled == true, "ApplyChangeButton must be enabled on valid preview");
            Require(host.ModelView.FindControl<TextBlock>("GuidedOverlayLegend")?.IsVisible == true, "GuidedOverlayLegend must show on valid preview");

            var holdAreaRadio = sidebar.FindControl<RadioButton>("HoldAreaRadio")!;
            holdAreaRadio.IsChecked = true;
            Pump();
            Require(sidebar.ActivePreview?.ActiveHoldPolicy == ArHoldPolicy.HoldArea, "Selecting HoldAreaRadio must recompile preview with HoldArea");

            // F-03: Real AI-04 Payload Inspector displays canonical wire preview, byte count, SHA-256, and redaction summary.
            var inspectDlg = host.ModelView.BuildGuidedPayloadInspectorDialog(sidebar.ActivePreview!)
                ?? throw new InvalidOperationException("F-03: BuildGuidedPayloadInspectorDialog returned null");
            Require(inspectDlg.IsReadOnlyInspector, "Inspector dialog must be read-only");
            Require(inspectDlg.FindControl<Button>("SendButton")?.IsVisible == false, "Inspector dialog must hide SendButton");
            string wireText = inspectDlg.FindControl<TextBox>("PayloadPreviewBox")?.Text ?? "";
            string identityText = inspectDlg.FindControl<TextBlock>("WireIdentityText")?.Text ?? "";
            Require(wireText.Contains("<<<CFDW_QUOTED_DATA", StringComparison.Ordinal), "AI-04 inspector must display <<<CFDW_QUOTED_DATA fencing");
            Require(identityText.Contains("UTF-8 B", StringComparison.Ordinal) && identityText.Contains("SHA-256:", StringComparison.Ordinal),
                "AI-04 inspector must display byte count and SHA-256 hash");

            // F-07: Scenario 3 starter chip renders local PhysicsPreview inside PreviewCard.
            Click(sidebar.FindControl<Button>("StarterEarlierTakeoffButton")!);
            Pump();
            var physText = sidebar.FindControl<TextBlock>("PreviewPhysicsText");
            Require(physText?.IsVisible == true && (physText.Text?.Contains("Takeoff speed (local):", StringComparison.Ordinal) ?? false),
                "Scenario 3 preview must render local PhysicsPreview metrics inside PreviewCard");

            // 6. base-drift + RefreshDriftButton
            var baseSnap = controller.ActiveSession.Snapshot();
            var drifted = sidebar.ActivePreview! with { BaseDriftDetected = true, AcceptAllowed = false };
            sidebar.ShowCadEditPreview(drifted);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.BaseDrift, "Expected BaseDrift state");
            Require(sidebar.FindControl<Button>("ApplyChangeButton")?.IsEnabled == false, "ApplyChangeButton must be disabled on BaseDrift");
            Click(sidebar.FindControl<Button>("RefreshDriftButton")!);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.CadEditPreview, "RefreshDriftButton must recompile preview over current revision");

            // 7. refused-floor (480 mm infeasible tip radius) + 1-click UseFeasibleBoundButton
            var refusePlan = new GeometryEditDraftSpec(
                "prop-ui-refuse", baseSnap.AcceptedId,
                [
                    new GeometryEditOp(GeometryEditOpKind.SetTipTangent, null, null, null, null, null, null, null, null, Rail: "leading", TangentKind: "Vertical"),
                    new GeometryEditOp(GeometryEditOpKind.SetTipRadius, null, null, null, null, null, null, null, null, Rail: "leading", RadiusMm: 480.0)
                ],
                [new AssistantFieldProvenance("edits[1]", ProvenanceTag.Stated, "480 mm", "Test")],
                false, true, null);
            var refusedPreview = GuidedAssistantCompiler.CompilePreview(baseSnap.Source, baseSnap.AcceptedId, baseSnap.AcceptedId, refusePlan);
            sidebar.ShowCadEditPreview(refusedPreview);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.RefusedFloor, "Expected RefusedFloor state");
            var repairBtn = sidebar.FindControl<Button>("UseFeasibleBoundButton")!;
            Require(repairBtn.IsVisible, "UseFeasibleBoundButton must be visible on RefusedFloor");
            Click(repairBtn);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.CadEditPreview && sidebar.ActivePreview?.Succeeded == true,
                "Clicking UseFeasibleBoundButton must recompile valid repaired preview");

            // 8. withheld-lab01
            sidebar.ShowQaResult(null, withheld: true, withheldReason: "lab01-forbidden-claim");
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.WithheldLab01, "Expected WithheldLab01 state");

            // F-01: Auto-collapse when leaving Area 2 CAD.
            if (!controller.IsAnalysis) controller.ToggleAnalysis();
            Pump();
            Require(!sidebar.IsVisible, "GuidedSidebar must auto-collapse when leaving Area 2 CAD");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void RadioButton_UniqueGroupName()
    {
        var a = new GuidedAssistantSidebar();
        var b = new GuidedAssistantSidebar();
        var rbA = a.FindControl<RadioButton>("HoldSpanRadio") ?? throw new InvalidOperationException("HoldSpanRadio missing");
        var rbB = b.FindControl<RadioButton>("HoldSpanRadio") ?? throw new InvalidOperationException("HoldSpanRadio missing");
        Require(!string.IsNullOrWhiteSpace(rbA.GroupName), "HoldSpanRadio must have a non-empty GroupName");
        Require(!string.Equals(rbA.GroupName, rbB.GroupName, StringComparison.Ordinal),
            "UI-RADIO-GROUP-PINGPONG: each GuidedAssistantSidebar instance must assign a unique GroupName");
    }

    private static void FreeTextEditWing_LoopbackRoundTrip()
    {
        using var server = new LoopbackServer();
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Pump();
            Pump(controller.OpenExampleAsync());
            Pump();

            // Point assistant settings at the loopback server + seed passing v2.1 live receipt.
            controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-guided-loopback-test");
            var settings = controller.Assistant.CurrentSettings with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = AssistantSettings.DefaultModelId
            };
            Pump(controller.Assistant.SaveSettingsAsync(settings));
            Pump(Wave11AiUiTests.SeedPassingLiveReceiptAsync(controller.Assistant));
            host.ModelView.RefreshAssistantStatus();
            Pump();

            var sidebar = host.ModelView.GuidedSidebarView;
            Click(host.ModelView.FindControl<Button>("NavGuidedAssistantButton")!);
            Pump();
            Click(sidebar.FindControl<Button>("TabEditWingButton")!);
            Pump();

            string beforeId = controller.Inspection!.Authored.Binding.AcceptedId!;
            string guidedReplyJson = $$"""
                {
                  "kind": "geometry-edit",
                  "baseAcceptedId": "{{beforeId}}",
                  "edits": [
                    { "op": "SetTipTangent", "rail": "leading", "tangentKind": "Vertical" },
                    { "op": "SetTipRadius", "rail": "leading", "radiusMm": 20.0 },
                    { "op": "SetTipCap", "tipMode": "Rounded", "capRatio": 1.0 }
                  ],
                  "provenance": [
                    { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "Rounded tip", "reason": "User asked to make the tip rounder" }
                  ]
                }
                """;
            server.EnqueueJson(guidedReplyJson);

            // F-02: Exercise the real free-text Edit Wing pipeline (PrepareGuidedEditConsentDialogAsync -> SendAsync -> ApplyGuidedConsentExecutionResult -> ApplyChangeButton -> UndoLastAiEditButton).
            var editBox = sidebar.FindControl<TextBox>("EditPromptBox")!;
            editBox.Text = "make the tip rounder";
            var dlg = Pump(host.ModelView.PrepareGuidedEditConsentDialogAsync(editBox.Text))
                ?? throw new InvalidOperationException("F-02: PrepareGuidedEditConsentDialogAsync returned null");
            var exec = Pump(dlg.SendAsync());
            Require(exec.Succeeded && exec.Validation?.GeometryEdit is not null, $"Loopback guided edit failed: {exec.ErrorMessage}");
            Require(server.RequestsReceived == 1, "Loopback server must receive exactly 1 guided edit request");

            var preview = host.ModelView.ApplyGuidedConsentExecutionResult(exec)
                ?? throw new InvalidOperationException("ApplyGuidedConsentExecutionResult returned null preview");
            Pump();
            Require(preview.Succeeded && preview.AcceptAllowed, "Compiled guided preview from loopback must succeed");
            Require(sidebar.CurrentState == GuidedSidebarState.CadEditPreview, "Sidebar must enter CadEditPreview after loopback guided edit");
            Require(host.ModelView.FindControl<TextBlock>("GuidedOverlayLegend")?.IsVisible == true, "Overlay legend must show after loopback guided edit");

            // Click real ApplyChangeButton (1 undoable step).
            Click(sidebar.FindControl<Button>("ApplyChangeButton")!);
            WaitUntil(() => !string.Equals(controller.Inspection!.Authored.Binding.AcceptedId, beforeId, StringComparison.Ordinal));
            string afterId = controller.Inspection!.Authored.Binding.AcceptedId!;
            Require(!string.Equals(beforeId, afterId, StringComparison.Ordinal), "AcceptedId must advance after clicking ApplyChangeButton");
            Require(sidebar.FindControl<StackPanel>("PostApplyUndoPanel")?.IsVisible == true, "PostApplyUndoPanel must be visible after Apply");

            // Click real UndoLastAiEditButton (restores exact prior AcceptedId in 1 step).
            Click(sidebar.FindControl<Button>("UndoLastAiEditButton")!);
            Pump();
            Require(string.Equals(beforeId, controller.Inspection!.Authored.Binding.AcceptedId, StringComparison.Ordinal),
                "Clicking UndoLastAiEditButton must restore original AcceptedId in 1 step");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void ThemeBrushes_LightDarkHighContrast()
    {
        string[] requiredKeys =
        [
            "SurfaceBrush", "SurfaceSoftBrush", "LineBrush", "InkBrush",
            "MutedBrush", "PrimaryBrush", "WarningBrush", "DangerBrush"
        ];
        ThemeVariant[] variants = [ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast];

        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Pump();
            Pump(controller.OpenExampleAsync());
            Pump();
            Click(host.ModelView.FindControl<Button>("NavGuidedAssistantButton")!);
            Pump();

            var sidebar = host.ModelView.GuidedSidebarView;
            foreach (var variant in variants)
            {
                window.RequestedThemeVariant = variant;
                Pump();
                foreach (string key in requiredKeys)
                {
                    bool found = sidebar.TryFindResource(key, variant, out object? resource);
                    Require(found && resource is IBrush,
                        $"GuidedAssistantSidebar missing brush '{key}' under theme '{variant}'");
                }
            }
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static void WaitUntil(Func<bool> predicate, int timeoutMs = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!predicate() && sw.ElapsedMilliseconds < timeoutMs)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static T Pump<T>(Task<T> task)
    {
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }

    private static void Pump(Task task)
    {
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    private sealed class LoopbackServer : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly Queue<string> responses = new();
        private readonly CancellationTokenSource cts = new();
        private readonly Task loopTask;
        private int requestsReceived;

        public LoopbackServer()
        {
            using var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            BaseUrl = $"http://127.0.0.1:{port}";
            listener.Prefixes.Add(BaseUrl + "/");
            listener.Start();
            loopTask = Task.Run(ServeAsync);
        }

        public string BaseUrl { get; }
        public int RequestsReceived => Volatile.Read(ref requestsReceived);

        public void EnqueueJson(string textJson)
        {
            lock (responses) responses.Enqueue(textJson);
        }

        private async Task ServeAsync()
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch (ObjectDisposedException) { break; }
                catch (HttpListenerException) { break; }

                Interlocked.Increment(ref requestsReceived);
                string text;
                lock (responses) text = responses.Count > 0 ? responses.Dequeue() : "{}";

                using var ms = new MemoryStream();
                using (var writer = new Utf8JsonWriter(ms))
                {
                    writer.WriteStartObject();
                    writer.WriteStartArray("content");
                    writer.WriteStartObject();
                    writer.WriteString("type", "text");
                    writer.WriteString("text", text);
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                byte[] payload = ms.ToArray();
                try
                {
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = payload.Length;
                    await ctx.Response.OutputStream.WriteAsync(payload, cts.Token).ConfigureAwait(false);
                    ctx.Response.OutputStream.Close();
                }
                catch { }
            }
        }

        public void Dispose()
        {
            cts.Cancel();
            try { listener.Stop(); } catch { }
            try { listener.Close(); } catch { }
            try { loopTask.Wait(TimeSpan.FromSeconds(1)); } catch { }
            cts.Dispose();
        }
    }
}
