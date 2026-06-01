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

## How an AI self-healing framework would mask this

When the visible-text anchor stops resolving (or the framework simply prefers a
"stronger" locator), a self-healing layer tries to *recover* the element instead of
failing. On this page that recovery is exactly what hides the bug:

1. **Locator scoring picks the wrong winner.** Healing ranks candidates by similarity —
   `id`, `title`, role, position, neighbouring text. After the swap, `#submitBtn` /
   `title="Submit"` resolve cleanly to the *other* button, so the healer rebinds to it
   with high confidence. Visible text ("Cancel Order") is usually a low-weight signal.
2. **The workflow stays alive.** A clickable, enabled, visible button is found, the step
   succeeds, the run continues — no exception, no retry, nothing to flag.
3. **Weak assertions rubber-stamp it.** If the test only checks "an element was clicked"
   or "status changed", it goes green. The status even reads `Order Submitted` — because
   the handler followed the `id`, not the user's intent.

Net effect: the user pressed a button labelled **Cancel Order**, the system cancelled the
order, and the suite reported **success**. Healing recovered the *structure* and destroyed
the *contract*. The only defence is to anchor on the stable expression of intent (visible
text / role name) **and** assert the business outcome — never trust locator recovery as
proof of correctness. That's what `Detector_CatchesDrift_WhenAnchoredToVisibleIntent`
encodes, and what `IdAnchoredLocator_...FalsePass` shows going wrong.

## The harder case: backend-only drift (where this demo is the *easy* end)

Be honest about what this page is: the **catchable** end of the spectrum. The intent is
still expressed in the DOM — the label stays `Submit Order` — so anchoring on visible text
trivially recovers the user's intent and the `intent → outcome` assertion fires.

The genuinely undetectable drift is when **every surface signal stays valid** — text, `id`,
`title`, layout, even the on-screen status — and only the *behavioral contract underneath*
changes:

- `Submit Order` still renders, still says "Order Submitted"…
- …but the bound endpoint now points at a v2 API, or applies a different tax rule, or
  writes to a different queue, or silently no-ops for one customer segment.

No locator strategy and no UI-text assertion can see this, because **the UI is telling the
truth about itself** — it just no longer means the same thing downstream. The only defence
is an **oracle on real business state**: assert the API response / DB row / emitted event /
downstream side-effect, not the rendered string. UI-level "semantic" checks raise the bar;
they do not close the gap.

### Where an LLM actually earns its keep

The challenge was framed as "let's see what your LLM does." The honest answer: for *this*
defect you don't want an LLM at runtime — a deterministic invariant is cheaper, faster, and
non-flaky. An LLM is valuable one layer up:

- **Authoring the oracle** — turning a user story ("submitting an order charges the card and
  creates a fulfilment record") into the concrete business-state assertions a human keeps
  forgetting to write.
- **Review-time risk detection** — reading a PR diff and flagging "this changes the handler
  bound to a control whose visible label is unchanged" *before* it ships, which is exactly
  the move that would have caught `AISemanticBug.html` at the source.

Self-healing answers "can I still click something?". The real question is "does the
application still mean the same thing after the change?" — and that's an oracle problem, not
a locator problem.

## Run it yourself

```bash
dotnet build
pwsh bin/Debug/net8.0/playwright.ps1 install chromium
dotnet test --logger "console;verbosity=detailed"
```
