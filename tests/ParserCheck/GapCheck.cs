using System;
using System.Collections.Generic;
using System.Linq;
using OpenUI;

// One check per row of the spec-gap matrix. Unlike Program.cs this reports every failure instead of stopping at the first.
static class GapCheck
{
    static int failed;
    static void A(bool ok, string id, string detail)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + id + (ok ? "" : "  :: " + detail.Replace("\n", "\\n")));
        if (!ok) failed++;
    }
    static OpenUIRuntime Load(string src) { var rt = new OpenUIRuntime(); rt.Load(OpenUILang.Parse(src, out _)); return rt; }
    // Returns "<missing id>" when a statement was not parsed, so one gap reports as a failure instead of stopping the run.
    static string S(OpenUIRuntime rt, string id) => rt.Defs.TryGetValue(id, out var n) ? OpenUIRuntime.ToStr(rt.Eval(n, null)) : "<missing " + id + ">";
    static string J(object v) { var l = v as List<object>; return l == null ? OpenUIRuntime.ToStr(v) : "[" + string.Join(",", l.Select(J)) + "]"; }
    static string Str(Dictionary<string, Node> defs, string id) => defs.TryGetValue(id, out var n) ? OpenUIRuntime.ToStr(new OpenUIRuntime().Eval(n, null)) : "<missing " + id + ">";
    // The text of a `name = TextContent("...")` statement.
    static string TextOf(Dictionary<string, Node> defs, string id)
    {
        if (!defs.TryGetValue(id, out var n) || n.Kind != NodeKind.Call || n.Arg(0) == null) return "<missing " + id + ">";
        return OpenUIRuntime.ToStr(new OpenUIRuntime().Eval(n.Arg(0), null));
    }

    public static int Run()
    {
        // G-01 comments
        A(S(Load("a = 1 // note\n"), "a") == "1", "G-01", "slash comment");
        A(S(Load("a = 1 # note\n"), "a") == "1", "G-01", "hash comment");
        A(Str(OpenUILang.Parse("a = \"a # b // c\"\n", out _), "a") == "a # b // c", "G-01", "markers inside a string are kept");

        // G-02 single-quoted strings
        A(Str(OpenUILang.Parse("a = 'it\\'s'\n", out _), "a") == "it's", "G-02", "escaped quote");
        A(Str(OpenUILang.Parse("a = 'x\\nb'\n", out _), "a") == "x\nb", "G-02", "newline escape");

        // G-03 index access
        var r3 = Load("rows = [1, 2, 3]\nm = {a: 1, b: 2}\nk = \"b\"\nx = rows[1]\ny = m[k]\nz = rows[9]\nw = nothing[0]\nv = rows[-1]\n");
        A(S(r3, "x") == "2", "G-03", "list index " + S(r3, "x"));
        A(S(r3, "y") == "2", "G-03", "object index by reference " + S(r3, "y"));
        A(S(r3, "z") == "" && S(r3, "w") == "" && S(r3, "v") == "", "G-03", "out of range / null " + S(r3, "z") + " " + S(r3, "w"));

        // G-04 multi-line statements
        var ml = "root = Card([\n  TextContent(\"a\"),\n  TextContent(\"b\"),\n])\n";
        var full = OpenUILang.Parse(ml, out _);
        A(full.Count == 1 && full["root"].Items.Count == 1 && full["root"].Arg(0).Items.Count == 2, "G-04", "full text gives one statement with two children: " + full.Count);
        // Every prefix of a multi-line statement parses without error, and the statement appears only once it is closed.
        bool held = true; int appearedAt = -1;
        for (int i = 0; i < ml.Length; i++)
        {
            var p = OpenUILang.Parse(ml.Substring(0, i), out _);
            if (p.Count > 0 && appearedAt < 0) appearedAt = i;
            if (p.Count > 0 && (p["root"].Arg(0) == null || p["root"].Arg(0).Items.Count != 2)) held = false;
        }
        A(held && appearedAt >= ml.Length - 2, "G-04", "an open multi-line statement is not accepted before its brackets close; first appeared at " + appearedAt + " of " + ml.Length);
        var ternary = "t = $show\n  ? TextContent(\"a\")\n  : null\n$show = true\n";
        var tdefs = OpenUILang.Parse(ternary, out _, true);
        A(tdefs.ContainsKey("t") && tdefs["t"].Kind == NodeKind.Ternary && tdefs.ContainsKey("$show"), "G-04", "a ternary split over lines is one statement with all three parts");
        A(!OpenUILang.Parse(ternary.Substring(0, ternary.Length - "$show = true\n".Length - 1), out _).ContainsKey("t"), "G-04", "a ternary is not accepted before its ':' arm has arrived");
        A(OpenUILang.Parse("a = 1\nb = 2\n", out _).Count == 2 && OpenUILang.Parse("a = 1\nb = 2\n", out _)["b"].Num == 2, "G-04", "two plain lines stay two statements");

        // G-05 fences and markers
        var fenced = "Sure, here you go:\n```openui\nroot = TextContent(\"in fence\")\n```\nHope that helps.";
        A(TextOf(OpenUILang.Parse(fenced, out _, true), "root") == "in fence", "G-05", "fenced block with prose around it");
        var second = "```openui\nroot = TextContent(\"one\")\n```\n```openui\nroot = TextContent(\"two\")\n```\n";
        A(TextOf(OpenUILang.Parse(second, out _, true), "root") == "two", "G-05", "last fenced block wins");
        var marked = "]]>openui:content?library=x%401.0.0\nroot = TextContent(\"old\")\n]]>openui:end\n]]>openui:content?library=x%401.0.0\nroot = TextContent(\"new\")\n]]>openui:context\n{\"formState\":{}}\n]]>openui:end\n";
        A(TextOf(OpenUILang.Parse(marked, out _, true), "root") == "new", "G-05", "last content section wins");
        // While streaming, the section whose marker has arrived is used, and text before the first content marker is not.
        var onlyFirst = "]]>openui:content?library=x%401.0.0\nroot = TextContent(\"old\")\n]]>openui:end\n";
        A(TextOf(OpenUILang.Parse(onlyFirst, out _, true), "root") == "old", "G-05", "while streaming, the section that has arrived is used");
        A(TextOf(OpenUILang.Parse("prose\n" + onlyFirst, out _, true), "root") == "old", "G-05", "text before the first content marker is dropped");
        A(TextOf(OpenUILang.Parse(marked.Substring(0, marked.IndexOf("]]>openui:context") - 1), out _, true), "root") == "new", "G-05", "a context section is not part of the program");
        A(TextOf(OpenUILang.Parse(onlyFirst.Substring(0, onlyFirst.Length - 3), out _, true), "root") == "old", "G-05", "a marker line that is still arriving does not disturb the section before it");
        A(TextOf(OpenUILang.Parse("text before ```openui\nroot = TextContent(\"mid\")\n```\n", out _, true), "root") == "mid", "G-05", "a content marker in the middle of a line");
        A(OpenUILang.Parse("root = TextContent(\"plain\")\n", out _, true).ContainsKey("root"), "G-05", "plain text still parses");

        // A call leaves nothing behind: the parser holds no state between calls, which matters because SetText runs on every chunk.
        const string tail = "root = TextContent(\"done\")\n";
        foreach (var earlier in new[] { "root = TextContent(\"unterminated\n", "x = TextContent(\"abc", "x = 1\n", "```openui\n$b = \"7\"\n```\n", "]]>openui:end\n" })
            A(OpenUILang.Parse(earlier, out _, true).Count >= 0 && OpenUILang.Parse(tail, out _, true).ContainsKey("root"), "G-05", "an earlier parse does not affect the next one: " + earlier.Replace("\n", "\\n"));
        // An unclosed bracket is an unfinished statement: it is held, not rendered, even when the stream is marked complete.
        A(!OpenUILang.Parse("root = TextContent(\"done\"\n", out _, true).ContainsKey("root"), "G-04", "an unclosed bracket is never accepted");
        A(OpenUILang.Parse(tail, out _, true).ContainsKey("root"), "G-04", "the same line with its bracket closed is accepted");

        // R-01 mutation result
        var r1 = Load("m = Mutation(\"save\", {})\ns0 = m.status\ns1 = m.error\n");
        A(S(r1, "s0") == "idle" && S(r1, "s1") == "", "R-01", "idle " + S(r1, "s0") + " " + S(r1, "s1"));
        int okRun = 0, badRun = 0;
        var r1b = Load("m = Mutation(\"save\", {})\ngo = @Run(m)\nst = m.status\ndt = m.data.id\ner = m.error\nbad = Mutation(\"boom\", {})\ngo2 = @Run(bad)\nst2 = bad.status\ner2 = bad.error\n");
        r1b.ToolProvider = (t, a) => { if (t == "boom") { badRun++; throw new Exception("nope"); } okRun++; return new Dictionary<string, object> { { "id", 7.0 } }; };
        r1b.Run(r1b.Defs["go"], null, null);
        A(S(r1b, "st") == "success" && S(r1b, "dt") == "7" && S(r1b, "er") == "", "R-01", "success " + S(r1b, "st") + " " + S(r1b, "dt"));
        r1b.Run(r1b.Defs["go2"], null, null);
        A(S(r1b, "st2") == "error" && S(r1b, "er2") == "nope", "R-01", "error " + S(r1b, "st2") + " " + S(r1b, "er2"));
        A(S(r1b, "st2") == "error" && badRun == 1, "R-01", "the error result stays until the next run");

        // R-04 form names and scope
        var r4 = Load("fa = Form(\"a\", null, [Input(\"q\")])\nfb = Form(\"b\", null, [Input(\"q\")])\nbtn = Button(\"Go\", @ToAssistant(\"go\"))\n");
        r4.SetField("a", "q", "one"); r4.SetField("b", "q", "two");
        OpenUIEvent got = null;
        r4.Run(r4.Defs["btn"], Scope.Form("b"), e => got = e);
        A(got != null && got.FormName == "b" && OpenUIRuntime.ToStr(got.FormState["q"]) == "two", "R-04", "scoped form state " + (got == null ? "no event" : got.FormName + " " + J(got.FormState)));
        A(OpenUIRuntime.ToStr(r4.Field("a", "q")) == "one", "R-04", "the other form keeps its own value");
        var r4b = Load("n = Input(\"q\")\nbtn = Button(\"Go\", @ToAssistant(\"go\"))\n");
        r4b.SetField(null, "q", "page");
        got = null; r4b.Run(r4b.Defs["btn"], null, e => got = e);
        A(got != null && got.FormName == null && OpenUIRuntime.ToStr(got.FormState["q"]) == "page", "R-04", "page-level field " + (got == null ? "no event" : got.FormName + " " + J(got.FormState)));

        // R-05 / R-06 / R-07 validation rules
        var empty = new Dictionary<string, object> { { "required", true } };
        A(OpenUIRuntime.Validate(empty, "") == "This field is required", "R-05", "required on empty");
        A(OpenUIRuntime.Validate(empty, "x") == null, "R-05", "required on a value");
        A(OpenUIRuntime.Validate(new Dictionary<string, object> { { "email", true }, { "minLength", 2.0 } }, "") == null, "R-06", "other rules pass an empty value");
        A(OpenUIRuntime.Validate(new Dictionary<string, object> { { "email", true } }, "a@b.co") == null, "R-06", "valid email");
        Func<string, string, string> V = (rules, v) => OpenUIRuntime.Validate(OpenUIRuntime.ParseRules(rules), v);
        A(V("{email: true}", "nope") == "Please enter a valid email", "R-07", "email " + V("{email: true}", "nope"));
        A(V("{minLength: 2}", "a") == "Must be at least 2 characters", "R-07", "minLength");
        A(V("{maxLength: 3}", "abcd") == "Must be no more than 3 characters", "R-07", "maxLength");
        A(V("{min: 5}", "4") == "Must be at least 5", "R-07", "min " + V("{min: 5}", "4"));
        A(V("{max: 5}", "6") == "Must be no more than 5", "R-07", "max");
        A(V("{pattern: \"^[a-z]+$\"}", "Ab") == "Invalid format", "R-07", "pattern");
        A(V("{pattern: \"([\"}", "anything") == null, "R-06", "an invalid regex passes");
        A(V("{numeric: true}", "abc") == "Must be a number", "R-07", "numeric");
        A(V("{url: true}", "not a url") == "Please enter a valid URL", "R-07", "url " + V("{url: true}", "not a url"));
        A(V("{maxLength: 3, minLength: 2}", "a") == "Must be at least 2 characters", "R-06", "rules run in key order and the first error wins");
        A(V("{required: false}", "") == null && V("{unknownRule: 1}", "") == null, "R-06", "false and unknown rules are ignored");

        // R-08 gap tokens
        A(OpenUIRuntime.GapPixels("none") == 0 && OpenUIRuntime.GapPixels("l") > OpenUIRuntime.GapPixels("s") && OpenUIRuntime.GapPixels("2xl") > OpenUIRuntime.GapPixels("xl"), "R-08", "token order");
        A(OpenUIRuntime.GapPixels("bogus") == OpenUIRuntime.GapPixels(null), "R-08", "unknown token falls back");

        Console.WriteLine(failed == 0 ? "GAPCHECK OK" : "GAPCHECK FAILED " + failed);
        return failed;
    }
}
