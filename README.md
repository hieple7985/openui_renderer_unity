# OpenUI Renderer for Unity

Entry for the [Burn The Chat](https://www.burnthechat.com/) **Renderer** track: a renderer that reads
[OpenUI Lang](https://www.openui.com/docs/openui-lang/syntax) and draws native Unity uGUI, while the answer streams in.

## Install

Unity Package Manager > Add package from git URL:

```
https://github.com/hieple7985/openui_renderer_unity.git?path=/Packages/com.openui.renderer
```

## Use

```csharp
var r = gameObject.AddComponent<OpenUI.OpenUIRenderer>(); // under a Canvas
r.OnAssistantMessage += msg => Debug.Log(msg);            // @ToAssistant("...") buttons
r.SetText(textReceivedSoFar);                             // call on every streamed chunk
```

`SetText` takes the full text so far. Statements still open (unclosed bracket or string) are skipped until they complete.

## Try it

Add `OpenUI.OpenUIDemo` to an empty GameObject in any scene and press Play. It builds a Canvas and streams a sample answer (table, tabs, bar chart, form, buttons) into the renderer; button clicks are logged to the Console.

![sample](docs/sample.png)

## Status (v0.1)

- Parser: all expression types, forward references, streaming-safe. Check: `dotnet run --project tests/ParserCheck`.
- Components: Stack, Card, TextContent, Button, Buttons, Form, FormControl, Input, Select (click to cycle), Tabs/TabItem, Table/Col, BarChart/Series. Others render as a red `[Name]` placeholder.
- Verified: the package compiles in Unity 6000.3 and the sample builds all its components in a headless Editor run. Not yet verified by eye in Play mode.
- Not yet: form values passed to actions, `@Run`/`@Set` actions, more chart types.
