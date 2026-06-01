# Semantic Drift Detector

[![semantic-drift-detector](https://github.com/svitaliy/SemanticDriftDetector/actions/workflows/ci.yml/badge.svg)](https://github.com/svitaliy/SemanticDriftDetector/actions/workflows/ci.yml)

A runnable answer to Christian DeLaphante's
[semantic-drift challenge](https://github.com/DeLaphante/FidelityTests/blob/main/AISemanticBug.html):
*"element similarity is not business correctness."*

The demo page (`AISemanticBug.html`) keeps the **visible label `Submit Order`
unchanged** on every load. But on ~50% of loads (`Date.now() % 2`) it silently
re-points that button's `id`/`title` to the **cancellation handler**. UI looks
valid; the behavioral contract underneath has flipped.

## The point: your anchor decides whether you catch it

| Locator anchor | What gets clicked on a swapped load | Outcome | Verdict |
|---|---|---|---|
| **visible text `"Submit Order"`** | the button the user intends to press | `Order Cancelled` | ✅ correctly **fails** |
| `id="submitBtn"` (what a self-healer rebinds to) | the button labelled **`Cancel Order`** | `Order Submitted` | ❌ **false pass** |
| `title="Submit"` | same as id | `Order Submitted` | ❌ **false pass** |

An AI self-healing system that "recovers" the locator by id / title /
"similar element" keeps the workflow alive and **reports success while the user
actually pressed Cancel.** The only combination that catches the drift is
*anchor to the visible intent + assert the semantic outcome.*

## Three tests

- **`ClickingVisibleSubmitOrder_AlwaysSubmits`** *(`Category=Demo`)* — anchors on
  the visible label, asserts the `intent → outcome` invariant over N loads.
  **Intentionally fails** on the buggy page; the failure *is* the detection. It's
  tagged `Demo` and excluded from CI (a perpetually-red badge would be
  meaningless). Run it locally to see the red: `dotnet test --filter "Category=Demo"`.
- **`Detector_CatchesDrift_WhenAnchoredToVisibleIntent`** — same intent-anchored
  logic, but asserts the **detector did its job**: at least one drifted outcome
  over N loads. **Green** == drift was caught. (Runs in CI.)
- **`IdAnchoredLocator_PassesButClicksWrongLabel_FalsePass`** — anchors on
  `#submitBtn`, stays **green**, and logs every load where the clicked element
  was visibly labelled `Cancel Order`. This is the trap. (Runs in CI.)

## Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) builds, installs Playwright
Chromium, and runs the two green proofs (`--filter "Category!=Demo"`): *the detector
catches the drift* and *the id-anchored "healed" locator false-passes*. The badge above
reflects those. The intentionally-red narrative test stays out of CI on purpose.

## Real run output (this machine, .NET 8, Playwright Chromium headless)

```
Failed  SemanticDriftDetector.ClickingVisibleSubmitOrder_AlwaysSubmits
        Semantic drift: clicking the visible 'Submit Order' button yielded
        'Order Cancelled' on 20/40 loads. Element similarity was preserved,
        business correctness was not.

Passed  SemanticDriftDetector.IdAnchoredLocator_PassesButClicksWrongLabel_FalsePass
        (green) — yet the clicked element was labelled 'Cancel Order' on the
        swapped loads while status reported 'Order Submitted'.

Failed!  - Failed: 1, Passed: 1, Total: 2
```

> **Honest caveat:** the defect is per-load randomness (`Date.now() % 2`), so a
> single click proves nothing — the count fluctuates run to run (e.g. 18/40,
> 20/40). That's exactly why the detector asserts the invariant over N loads and
> reports `drift on X/N` instead of trusting one green/red.

## Run it yourself

```bash
dotnet build
pwsh bin/Debug/net8.0/playwright.ps1 install chromium
dotnet test --logger "console;verbosity=detailed"
```
