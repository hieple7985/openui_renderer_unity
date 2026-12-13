---
title: 'Close the verified OpenUI Lang spec gaps and make the demo show its interactions'
type: feature
ticket: ''
created: '2026-12-13'
status: in-progress
baseline_revision: 'e03c0f2afbbbee8b8a5234c498fc6ceeefd28c0f'
route: full
route_source: auto
risk: medium
review: ''
review_source: ''
lenses_ran: []
review_loop_iteration: 0
context: []
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Compared with the reference implementation (thesysdev/openui, read from source on 2026-12-13) the renderer lacks grammar and runtime behaviour that real model output relies on, and the demo's interactive controls render below the visible panel, so the streaming demo shows no visible change when a control is used.

**Approach:** Bring the parser and runtime up to the reference behaviour for the features the default library depends on, add the commonly emitted components, and reorder the sample so every control is on screen at 1280x720. Spec coverage and streaming quality are two of the three judged criteria.

**Success signal:** every scenario below has a check that fails without the change, and a Play mode recording shows each control changing the screen.

## Boundaries & Constraints

**Always:**
- `Runtime/Parser` stays free of `UnityEngine`; `tests/ParserCheck` compiles it with plain .NET.
- Behaviour that already has a passing check keeps passing, including the 8 EditMode tests.

**Never:**
- Card blocks (SnippetCardBlock, OverviewCardBlock, ContextCardBlock, CompositeCardBlock, VisualCardBlock), EditableTable, image components, Icon, Modal, Carousel, Accordion, Steps: out of scope for this story.
- No change to `main` and no push to `main`.

## I/O & Edge-Case Matrix

| ID | Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----|----------|--------------|---------------------------|----------------|
| G-01 | Comments | `a = 1 // note` and `a = 1 # note` | `a` is `1`; a `#` inside a string is kept | — |
| G-02 | Single-quoted string | `t = TextContent('it\'s')` | renders `it's` | — |
| G-03 | Index access | `rows = [1, 2, 3]`, `x = rows[1]` | `x` is `2`; `m[k]` on an object reads key `k` | null object or index gives null; out of range gives null |
| G-04 | Multi-line statement | a `Card(...)` call whose arguments span three lines | one statement; while streaming it is not accepted until its brackets close | — |
| G-05 | Fenced and marked text | a program inside ``` fences with prose around it; a stored message with `]]>openui:` markers | the fenced block, or the last `]]>openui:content` section, is the program | text with no fence or marker is parsed as before |
| R-01 | Mutation result | `m = Mutation("t", {})` read as `m.status` | `idle` until run, then `success` with `m.data`, or `error` with `m.error` | the `error` result stays until the next run |
| R-02 | Mutation status callout | `m.status == "error" ? Callout("error", "Failed", m.error) : null` | nothing before the run; the callout after a failed run | — |
| R-03 | Button without action | `Button("Hi")` clicked | a `continue_conversation` event whose message is `Hi` and params empty | nothing fires while the stream is incomplete |
| R-04 | Form name and scope | two forms each with a field named `q`; a click inside form `b` | each field keeps its own value; the event's form name is `b` and its state holds only form `b` | a page-level field keeps its plain name |
| R-05 | Required rule | `Input("name", "n", "text", {required: true})` empty, primary button clicked | the action is not dispatched; `This field is required` replaces the hint | a `secondary` button never validates |
| R-06 | Other rules | `email`, `minLength`, `maxLength`, `min`, `max`, `pattern`, `numeric`, `url` | each message matches the reference text; all pass on an empty value | an invalid `pattern` regex passes |
| R-07 | Rule messages | the nine rules | `Please enter a valid email`, `Must be at least N`, `Must be no more than N`, `Must be at least N characters`, `Must be no more than N characters`, `Invalid format`, `Must be a number`, `Please enter a valid URL` | — |
| R-08 | Stack `gap` and `align` tokens | `Stack([...], "column", "l", "center")` | spacing and alignment follow the token; unknown tokens fall back to the default | — |
| C-01 | `AreaChart` | `AreaChart(labels, [Series(...)])` | a filled area per series | — |
| C-02 | `HorizontalBarChart` | `HorizontalBarChart(labels, [Series(...)])` | horizontal bars | — |
| C-03 | `PieChart` | `PieChart(labels, [3, 5, 2], "donut")` | a pie or donut with a legend | — |
| C-04 | `Separator` and `TextArea` | `Separator()`, `TextArea("n", "ph", 3)` | a divider; a multi-line input | — |
| C-05 | `Button` variant and type | `Button("x", null, "tertiary")`, `type` `"destructive"` | distinct look for each variant | — |
| C-06 | `Callout.visible` | `Callout("success", "Saved", "ok", $show)` | hidden while `$show` is false; auto-hides three seconds after it becomes true | unbound callout always visible |
| D-01 | Demo layout | the sample at 1280x720 after streaming | Select, summary line, form and buttons all lie inside the visible panel | — |
| D-02 | Demo recording | the sample streamed in Play mode | the text line count grows at least ten times across frames | — |

</frozen-after-approval>

## Code Map

- `Packages/com.openui.renderer/Runtime/Parser/OpenUILang.cs` -- line-oriented parser. `SplitStatements` cuts on newlines outside brackets; `Parser` is a recursive-descent expression parser; `ReadString` decodes escapes; `ParsePostfix` handles `.member`.
- `Packages/com.openui.renderer/Runtime/Parser/OpenUIRuntime.cs` -- evaluator, `$variable` state, `Form` values, `Run` (actions), `QueryValue`, `Snapshot` (event form state). No Unity dependency.
- `Packages/com.openui.renderer/Runtime/Renderer/OpenUIRenderer.cs` -- uGUI mapping in `BuildInner`; `Rebuild`, `RequestRebuild`; `BuildInput`, `BuildSelect`, `BuildTabs`, charts; `Dispatch` sends events to the host.
- `Packages/com.openui.renderer/Runtime/OpenUIDemo.cs` -- builds the Canvas and streams `DefaultSample`.
- `tests/ParserCheck/Program.cs` -- assert-style checks, exits 1 on the first failure; run by CI.
- `Packages/com.openui.renderer/Tests/Editor/OpenUIRendererTests.cs` -- 8 NUnit EditMode tests.
- Do not change: `OnEvent`, `OnAction`, `OnAssistantMessage` signatures, `SetText(text, complete)`.

## Tasks & Acceptance

**Execution:**
- [x] `Runtime/Parser/OpenUILang.cs` -- strip comments, add single-quoted strings, index access, ternary continuation across lines, fence and marker extraction -- G-01 to G-05
- [x] `Runtime/Parser/OpenUIRuntime.cs` -- index evaluation, mutation results with status, form names in state and events, validation rules and messages, gap tokens -- R-01 to R-08
- [x] `Runtime/Renderer/OpenUIRenderer.cs` -- action-less buttons, validation before dispatch, error text in FormControl, form scope, new components -- R-03 to R-07, C-01 to C-06
- [x] `Runtime/OpenUIDemo.cs` -- reorder and compact the sample; add a validation example and a query-backed table -- D-01, D-02
- [x] `tests/ParserCheck/Program.cs` -- one assertion per matrix row that runs without Unity -- G-01 to G-05, R-01, R-04 to R-07
- [x] `Packages/com.openui.renderer/Tests/Editor/OpenUIRendererTests.cs` -- one test per renderer row -- R-02, R-03, R-05, C-01 to C-06, D-01
- [x] `README.md`, `docs/bmad-review.md` -- coverage table and known gaps

**Acceptance Criteria:**
- A-01: WHEN `ParserCheck` runs, it shall exit 0 and every matrix row G-01 to G-05 and R-01, R-04 to R-07 shall have an assertion that failed before the change.
- A-02: WHEN the EditMode tests run in Unity 6000.3, all shall pass, including a test that measures the screen position of the interactive controls in the sample.
- A-03: WHEN the demo is recorded in Play mode, the line count shall grow at least ten times and screenshots after each control use shall differ from the one before it.

## Implementation Notes

Planned without the interactive approval step: the user asked for unattended work (global instructions take precedence over the skill's halt), so the choices are recorded here.
- Skipped deliberately: stored-message context restore (host job in the reference), query auto-refresh interval (needs async timing), table pagination, skeleton loading state.
- `Stack`/`Card` `justify` and `wrap` are not mapped; only `gap` and `align` tokens.

## Plan Change Log

## Review Triage Log

Second review (adversarial, edge-case-hunter, verification-gap), 2026-12-13:
- Fixed (66891b8): Callout auto-hide timer restarted on every rebuild; now one timer per bound variable.
- Fixed (22f693e): stale edit error stayed after its field was removed or lost its rules.
- Fixed (ae55592): last streamed line accepted before its newline, so a statement could change shape; `\'` ended a single-quoted string early. Hosts sending one statement per chunk pass `complete: true` on the last chunk.
- Added checks: parse leaves no state behind; unclosed-bracket statement never accepted; fence/marker precedence, ternary arms, comment arrival, single-quote escapes.
- Left alone: see "Known and left alone" in `docs/bmad-review.md`.

## Design Notes

- Comments are stripped before splitting statements, with string awareness for both quote styles, so a `#` or `//` inside a string survives.
- A statement continues past a newline inside unclosed brackets, inside an unterminated string, and while a ternary is open.
- Index nodes reuse the `Member` path: `Get` gains an index form. On a list, a numeric index selects the element; on an object, the index is read as a key.
- A mutation statement resolves to `{status, data?, error?}`. `Run` stores the result per statement name. A failed mutation keeps the remaining steps from running.
- Validation lives in `OpenUIRuntime` as a pure function of rules and value, so it is checked without Unity. The renderer calls it on a primary button click inside a form.
- Form values move from one flat `Form` map to `Form[formName][field]`. `Snapshot` keeps the existing flat shape for page-level fields so current hosts keep working, and adds the per-form object.

## Verification

**Commands:**
- `dotnet run --project tests/ParserCheck` -- expected: `PARSER OK`, exit 0
- Unity 6000.3 `-runTests -testPlatform EditMode` on a temporary project that lists `com.openui.renderer` under `testables` -- expected: all tests pass
- Unity 6000.3 Play mode recording on the same temporary project -- expected: every step passes and the screenshots show each change

**Manual checks (if no CLI):**
- View the Play mode screenshots: after the change Select, the summary line, the form and the buttons are visible without scrolling.
