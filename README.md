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

## Status (v0.1)

- Parser: all expression types, forward references, streaming-safe. Check: `dotnet run --project Packages/com.openui.renderer/Tests~/ParserCheck`.
- Components: Stack, Card, TextContent, Button, Buttons, Form, FormControl, Input, Table/Col. Others render as a red `[Name]` placeholder.
- Not yet: Select, Tabs, BarChart, form state passed to actions, `@Run`/`@Set` actions, sample scene.
- The renderer compiles against Unity 6000.3 uGUI but has not been run in the Editor yet.
