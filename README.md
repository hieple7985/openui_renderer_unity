# OpenUI Renderer for Unity

Entry for the [Burn The Chat](https://www.burnthechat.com/) **Renderer** track: a renderer that reads
[OpenUI Lang](https://www.openui.com/docs/openui-lang/specification) and draws native Unity uGUI, while the answer streams in.

![sample](docs/sample.png)

Demo video (28 s, recorded from a real Play mode run): [docs/demo.mp4](docs/demo.mp4)

## Install

Unity Package Manager > Add package from git URL:

```
https://github.com/hieple7985/openui_renderer_unity.git?path=/Packages/com.openui.renderer
```

Requires Unity 2022.3+ with uGUI (`com.unity.ugui`).

## Use

```csharp
var r = gameObject.AddComponent<OpenUI.OpenUIRenderer>();   // under a Canvas
r.OnEvent += e => Debug.Log(e.Type + " " + e.Message);      // @ToAssistant, @OpenUrl, custom @Name actions
r.SetText(textReceivedSoFar);                               // call on every streamed chunk
```

If the GameObject has no layout group, the renderer adds a vertical one and a content size fitter (it fills the width and grows with its content; put it in a ScrollRect's content to scroll). Add your own layout group first to keep full control.

`SetText` takes the full text so far, and returns early when the text has not changed. Statements still open (unclosed bracket or string)
are skipped until they complete, and forward references resolve once the target statement arrives. A whole message can be passed as is:
a program inside Markdown fences, or a stored message with `]]>openui:` markers, is found automatically.

Pass `complete: true` with the last chunk. Until then a statement is accepted only once a newline ends it, so a half-arrived
line such as `a = rows[1]` never shows up and then changes shape when `.name` arrives, as in the reference renderer.

When a new assistant message replaces the old one, call `r.ResetSession()` before `SetText`. It clears field values, `$variable` changes,
mutation results, cached queries, tab and Select choices. `SetText` does not do this by itself, because a host may re-send an edited
version of the same message.

## Try it

Add `OpenUI.OpenUIDemo` to an empty GameObject in any scene and press Play. It builds a Canvas and streams a sample answer into the renderer:
a card with a table, a bar chart and a pie chart, a Select bound to a `$variable`, and a form with a validation rule whose save button runs
a `Mutation`. Actions and tool calls are logged to the Console. A title of 3 characters passes the form rule but makes the demo tool fail,
which shows the error callout; a longer title saves and shows the success callout.

## Language coverage (OpenUI Lang 1.0)

Checked against the reference implementation's source (thesysdev/openui) on 2026-12-13.

| Area | Status |
| --- | --- |
| Statements, `root` entry, forward references, last definition wins, comments (`//`, `#`) | yes |
| Strings (double and single quoted), numbers, booleans, null, arrays, objects, references | yes |
| Operators `+ - * / %`, comparisons, `&& \|\|`, `!`, unary `-`, ternary, member access, column pluck, index access `a[i]` | yes |
| Statements spanning several lines (inside brackets, or across the arms of a ternary) | yes |
| Markdown fences and stored-message `]]>openui:` markers | yes |
| `$variables` with `@Set` / `@Reset`, two-way binding on Input and Select | yes |
| Functions: Count Sum Avg Min Max First Last Filter Sort Round Abs Floor Ceil Each | yes |
| Actions: `@ToAssistant(msg, context)`, `@OpenUrl`, `Action([...])`, `@Run`, custom `@Name(...)` events; a button with no action sends its label | yes |
| `Query` / `Mutation` through a synchronous `ToolProvider`; `m.status`, `m.data`, `m.error` | yes |
| Form scope: each form keeps its own field values; events carry `FormName` and that form's state | yes |
| Validation rules: required, email, url, numeric, min, max, minLength, maxLength, pattern; a primary button validates its form first | yes |
| Components: Stack, Card, CardHeader, TextContent, Tag, Callout, Separator, Button, Buttons, Form, FormControl, Input, TextArea, Select/SelectItem, Tabs/TabItem, Table/Col, BarChart, LineChart, AreaChart, HorizontalBarChart, PieChart, Series | yes |
| Query refresh interval (fourth argument, in seconds, Play mode) | yes |
| Stack and Card `gap`, `align` and `justify` (start, center, end; between, around and evenly add spacers) | yes |

Not covered: `wrap` on Stack and Card, asynchronous queries, restoring form state from a stored message's context,
table pagination, and these library components: Accordion, Steps, Carousel, Modal, the card blocks, EditableTable, the image and icon
components, Slider, DatePicker, CheckBoxGroup, RadioGroup, SwitchGroup, Chips, OptionCards, EntityList, ListBlock, the inline card
building blocks. An unsupported component renders as a red `[Name]` placeholder.

Parser and evaluator (`Runtime/Parser`) have no Unity dependency.

## Verification

- `dotnet run --project tests/ParserCheck`: parser, streaming prefixes, operators, state, functions, actions, queries, mutation status,
  form scope, validation, layout tokens. It exits non-zero on the first failure and also runs in CI.
- Unity EditMode tests in `Packages/com.openui.renderer/Tests/Editor`: 27 tests, all passing on Unity 6000.3 and on Unity 2022.3.62 (with `com.unity.ugui` 1.0.0). They cover the sample, the
  demo's layout (every control must be inside the visible panel), validation, mutation success and failure callouts, form scope, the
  dropdown Select (open list does not overlap what follows), tabs, charts, table alignment, Stack justify, ResetSession, and a self-referencing component. Run them from the Test Runner after adding the package to `testables`,
  or with `-runTests -testPlatform EditMode`.
- One Play mode test (`Tests/Runtime`) runs the demo: it streams to the end and a Select click changes the summary after the deferred rebuild. Run it with `-testPlatform PlayMode`.
- The demo was also run in a real Play mode session: 15 scripted steps pass, each captured in a screenshot, with no exceptions logged.
  The video above is cut from that recording.
- Review notes: [docs/bmad-review.md](docs/bmad-review.md).
- Not checked: Unity versions other than 6000.3 and 2022.3, a recorded Play mode session after the latest layout changes (the Play mode test passes), and a real model producing the OpenUI Lang (the sample is written by hand in the form
  a model produces).
