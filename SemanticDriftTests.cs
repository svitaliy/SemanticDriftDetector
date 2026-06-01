using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Xunit;
using Xunit.Abstractions;

namespace SemanticDriftDetector;

// Detector for Christian DeLaphante's "Semantic Drift" demo (AISemanticBug.html).
//
// The page keeps the VISIBLE label "Submit Order" stable on every load, but on
// ~50% of loads (Date.now() % 2) it swaps the id/title so the button under that
// label is wired to the cancellation handler. The UI looks valid; the behavioral
// contract underneath flips.
//
// The whole point: WHAT you anchor to decides whether you catch the drift.
//   - anchor by visible text + assert semantic outcome  -> catches it
//   - anchor by id / "healed" locator                   -> silently passes (the trap)
public sealed class SemanticDriftTests : IAsyncLifetime
{
    private const int Loads = 40; // enough loads that timestamp parity exercises both branches
    private readonly ITestOutputHelper _output;
    private readonly string _pageUri =
        new Uri(Path.Combine(AppContext.BaseDirectory, "AISemanticBug.html")).AbsoluteUri;

    private IPlaywright _pw = null!;
    private IBrowser _browser = null!;

    public SemanticDriftTests(ITestOutputHelper output) => _output = output;

    public async Task InitializeAsync()
    {
        _pw = await Playwright.CreateAsync();
        _browser = await _pw.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        await _browser.DisposeAsync();
        _pw.Dispose();
    }

    // ---------------------------------------------------------------------
    // THE CORRECT TEST — intent anchored to visible text, asserts the
    // intent->outcome invariant. This is what should fail on a drift.
    // ---------------------------------------------------------------------
    [Fact]
    [Trait("Category", "Demo")] // intentionally FAILS on the buggy page — run locally to see the red
    public async Task ClickingVisibleSubmitOrder_AlwaysSubmits()
    {
        var driftLoads = new List<int>();

        for (var i = 0; i < Loads; i++)
        {
            var page = await _browser.NewPageAsync();
            // a fresh context per load; real navigation makes Date.now() vary
            await page.GotoAsync(_pageUri);

            // Anchor = what the user actually SEES and intends to press.
            await page.GetByRole(AriaRole.Button, new() { Name = "Submit Order" }).ClickAsync();

            var status = (await page.Locator("#status").InnerTextAsync()).Trim();

            // The semantic invariant: pressing "Submit Order" must submit the order.
            if (status != "Order Submitted")
            {
                driftLoads.Add(i);
                _output.WriteLine(
                    $"[load {i,2}] DRIFT: visible 'Submit Order' produced status='{status}'");
            }

            await page.CloseAsync();
        }

        _output.WriteLine($"Semantic drift detected on {driftLoads.Count}/{Loads} loads.");

        // We EXPECT this to fail on the buggy page — that failure IS the detection.
        Assert.True(
            driftLoads.Count == 0,
            $"Semantic drift: clicking the visible 'Submit Order' button yielded "
            + $"'Order Cancelled' on {driftLoads.Count}/{Loads} loads "
            + $"(loads: {string.Join(", ", driftLoads)}). "
            + "Element similarity was preserved, business correctness was not.");
    }

    // ---------------------------------------------------------------------
    // CI-GREEN PROOF — same intent-anchored logic, but asserts the DETECTOR
    // does its job: over N loads it must surface at least one drifted outcome.
    // Green here == "my detector catches semantic drift". Reliable because the
    // swap is ~50% per load (P(no drift in 40) ~ 2^-40).
    // ---------------------------------------------------------------------
    [Fact]
    public async Task Detector_CatchesDrift_WhenAnchoredToVisibleIntent()
    {
        var drift = 0;

        for (var i = 0; i < Loads; i++)
        {
            var page = await _browser.NewPageAsync();
            await page.GotoAsync(_pageUri);
            await page.GetByRole(AriaRole.Button, new() { Name = "Submit Order" }).ClickAsync();
            var status = (await page.Locator("#status").InnerTextAsync()).Trim();
            if (status != "Order Submitted") drift++;
            await page.CloseAsync();
        }

        _output.WriteLine($"Detector caught semantic drift on {drift}/{Loads} loads.");

        Assert.True(
            drift > 0,
            $"Detector found no drift across {Loads} loads — expected the visible-text "
            + "anchor to surface 'Order Cancelled' outcomes on the swapped loads.");
    }

    // ---------------------------------------------------------------------
    // THE TRAP — what an AI self-healing locator rebinds to (#submitBtn).
    // It ALWAYS reports "Order Submitted", yet on swapped loads the element it
    // clicked is visibly labelled "Cancel Order". Green test, wrong user action.
    // ---------------------------------------------------------------------
    [Fact]
    public async Task IdAnchoredLocator_PassesButClicksWrongLabel_FalsePass()
    {
        var falsePasses = new List<(int load, string visibleLabel)>();

        for (var i = 0; i < Loads; i++)
        {
            var page = await _browser.NewPageAsync();
            await page.GotoAsync(_pageUri);

            var healed = page.Locator("#submitBtn"); // the "recovered" locator
            var visibleLabel = (await healed.InnerTextAsync()).Trim();
            await healed.ClickAsync();
            var status = (await page.Locator("#status").InnerTextAsync()).Trim();

            // Status is always "Order Submitted" — but did we click the Submit label?
            if (visibleLabel != "Submit Order")
            {
                falsePasses.Add((i, visibleLabel));
                _output.WriteLine(
                    $"[load {i,2}] FALSE PASS: status='{status}' but the clicked "
                    + $"element was labelled '{visibleLabel}'");
            }
        }

        _output.WriteLine(
            $"#submitBtn anchor: {falsePasses.Count}/{Loads} loads clicked a button "
            + "the user would read as 'Cancel Order' while still reporting success.");

        // Demonstrates the danger: this assertion is what a healing-trusting suite
        // would (wrongly) consider GREEN. We assert it to make the gap explicit.
        Assert.True(
            falsePasses.Count > 0,
            "Expected the id-anchored locator to demonstrate at least one false pass.");
    }
}
