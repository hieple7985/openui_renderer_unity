# OpenUI Renderer for Unity

Entry for the [Burn The Chat](https://www.burnthechat.com/) **Renderer** track: a renderer that reads
[OpenUI Lang](https://www.openui.com/docs/openui-lang/specification) and draws native Unity uGUI, while the answer streams in.

![sample](docs/sample.png)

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

`SetText` takes the full text so far. Statements still open (unclosed bracket or string) are skipped until they complete,
and forward references resolve once the target statement arrives.

## Try it

Add `OpenUI.OpenUIDemo` to an empty GameObject in any scene and press Play. It builds a scrollable Canvas and streams a sample answer
(table, tabs, chart, reactive Select, Each, form, buttons) into the renderer; actions are logged to the Console.

## Language coverage (OpenUI Lang 1.0)

| Area | Status |
| --- | --- |
| Statements, `root` entry, forward references, last definition wins | yes |
| Strings, numbers, booleans, null, arrays, objects, references | yes |
| Operators `+ - * / %`, comparisons, `&& ||`, `!`, unary `-`, ternary, member access, column pluck | yes |
| `$variables` with `@Set` / `@Reset`, two-way binding on Input and Select | yes |
| Functions: Count Sum Avg Min Max First Last Filter Sort Round Abs Floor Ceil Each | yes |
| Actions: `@ToAssistant(msg, context)`, `@OpenUrl`, `Action([...])`, `@Run`, custom `@Name(...)` events | yes |
| `Query` / `Mutation` through a synchronous `ToolProvider` callback | yes |
| Components: Stack, Card, CardHeader, TextContent, Tag, Callout, Button, Buttons, Form, FormControl, Input, Select/SelectItem, Tabs/TabItem, Table/Col, BarChart/LineChart/Series | yes |
| Other library components (PieChart, ...) | red `[Name]` placeholder |
| Validation rules on inputs, Query refresh interval, stored-message markers | not yet |

Select is a click-to-cycle button rather than a dropdown. Parser and evaluator (`Runtime/Parser`) have no Unity dependency.

## Verification

- `dotnet run --project tests/ParserCheck`: parser, streaming prefixes, operators, state, functions, actions, queries (also run by CI).
- Unity EditMode tests in `Packages/com.openui.renderer/Tests/Editor` (8 tests, passing on 6000.3): sample rendering, Select/state, typed input surviving rebuilds, `@ToAssistant` context and form state, tabs, self-referencing components, blocked URL schemes, Query via ToolProvider. Run them from the Test Runner after adding the package to `testables`.
- Review notes: [docs/bmad-review.md](docs/bmad-review.md).
- The package compiles in Unity 6000.3, and a headless Editor run drives the sample through streaming, a Select change updating a `$variable`,
  typed input surviving rebuilds, `@ToAssistant` context and form state, and `@Reset`.
- Not yet verified by eye in Play mode; the screenshot above is a render of the sample in the Editor.
