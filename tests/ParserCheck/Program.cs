using System; using OpenUI;
class T{static void A(bool c,string m){if(!c){Console.WriteLine("FAIL "+m);Environment.Exit(1);}}
static void Main(){
var full="root = Stack([title, form])\ntitle = TextContent(\"Sign up\", \"large-heavy\")\nform = Form(\"signup\", actions, [f1])\nf1 = FormControl(\"Name\", Input(\"name\", \"Your \\\"name\\\"\", \"text\", {required: true}))\nactions = Buttons([ok], \"row\")\nok = Button(\"Submit\", @ToAssistant(\"Sign me up\"), \"primary\")\n";
var d=OpenUILang.Parse(full,out var root);
A(root=="root"&&d.Count==6,"count "+d.Count);
A(d["root"].Arg(0).Items[1].Name=="form","ref");
A(d["f1"].Arg(1).Arg(1).Str=="Your \"name\"","escape");
A(d["f1"].Arg(1).Arg(3).Fields[0].Value.Bool,"obj");
A(d["ok"].Arg(1).Name=="@ToAssistant","action");
// streaming: every prefix must parse without throwing and be monotonic
int prev=0;for(int i=0;i<=full.Length;i++){var p=OpenUILang.Parse(full.Substring(0,i),out _);A(p.Count>=prev,"monotonic@"+i);prev=p.Count;}
A(OpenUILang.Parse(full.Substring(0,full.IndexOf("title")+20),out _).ContainsKey("title")==false,"partial stmt dropped");
Console.WriteLine("PARSER OK");}}
