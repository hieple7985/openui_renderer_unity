using System; using System.Collections.Generic; using System.Linq; using OpenUI;
class T{
static void A(bool c,string m){if(!c){Console.WriteLine("FAIL "+m);Environment.Exit(1);}}
static OpenUIRuntime Load(string src){var d=OpenUILang.Parse(src,out _);var rt=new OpenUIRuntime();rt.Load(d);return rt;}
static string S(OpenUIRuntime rt,string id)=>OpenUIRuntime.ToStr(rt.Eval(rt.Defs[id],null));
static void Main(){
var full="root = Stack([title, form])\ntitle = TextContent(\"Sign up\", \"large-heavy\")\nform = Form(\"signup\", actions, [f1])\nf1 = FormControl(\"Name\", Input(\"name\", \"Your \\\"name\\\"\", \"text\", {required: true}))\nactions = Buttons([ok], \"row\")\nok = Button(\"Submit\", @ToAssistant(\"Sign me up\"), \"primary\")\n";
var d=OpenUILang.Parse(full,out var root);
A(root=="root"&&d.Count==6,"count "+d.Count);
A(d["root"].Arg(0).Items[1].Name=="form","ref");
A(d["f1"].Arg(1).Arg(1).Str=="Your \"name\"","escape");
A(d["f1"].Arg(1).Arg(3).Fields[0].Value.Bool,"obj");
A(d["ok"].Arg(1).Name=="@ToAssistant","action");
int prev=0;for(int i=0;i<=full.Length;i++){var p=OpenUILang.Parse(full.Substring(0,i),out _);A(p.Count>=prev,"monotonic@"+i);prev=p.Count;}
A(OpenUILang.Parse(full.Substring(0,full.IndexOf("title")+20),out _).ContainsKey("title")==false,"partial stmt dropped");

// expressions, state, functions
var rt=Load("$days = \"7\"\n$show = false\nrows = [{s: \"open\", n: 3}, {s: \"closed\", n: 5}, {s: \"open\", n: 4}]\nt1 = \"Last \" + $days + \" days\"\nt2 = 1 + 2 * 3 - 4 / 2\nt3 = @Count(@Filter(rows, \"s\", \"==\", \"open\"))\nt4 = @Sum(rows.n)\nt5 = $show ? \"yes\" : \"no\"\nt6 = @Round(@Avg(rows.n), 1)\nt7 = !false && 2 >= 2\nt8 = @First(@Sort(rows, \"n\", \"desc\")).n\nt9 = @Nope(1)\nt10 = -rows.n\n");
A(S(rt,"t1")=="Last 7 days","t1 "+S(rt,"t1"));
A(S(rt,"t2")=="5","t2 "+S(rt,"t2"));
A(S(rt,"t3")=="2","t3");
A(S(rt,"t4")=="12","t4");
A(S(rt,"t5")=="no","t5");
A(S(rt,"t6")=="4","t6 "+S(rt,"t6"));
A(S(rt,"t7")=="true","t7");
A(S(rt,"t8")=="5","t8 "+S(rt,"t8"));
A(S(rt,"t9")=="","t9");
// actions
var rt2=Load("$days = \"7\"\n$title = \"x\"\nq = Action([@Set($days, \"30\"), @ToAssistant(\"hi\", {id: 42}), @Copy(\"abc\", 2), @OpenUrl(\"http://e\")])\nr = @Reset($days)\n");
var ev=new List<OpenUIEvent>();
A(rt2.Run(rt2.Defs["q"],null,ev.Add),"dirty");
A(rt2.GetState("days").Equals("30"),"set");
A(ev.Count==3&&ev[0].Message=="hi"&&((Dictionary<string,object>)ev[0].Params)["id"].Equals(42.0),"toassistant ctx");
A(ev[0].FormState["$days"].Equals("30"),"formstate");
A(ev[1].Type=="Copy"&&((List<object>)ev[1].Params)[0].Equals("abc"),"custom action");
A(ev[2].Type=="open_url","openurl");
rt2.Run(rt2.Defs["r"],null,null);A(rt2.GetState("days").Equals("7"),"reset");
// each + tools
var rt3=Load("rows = [{p: \"a\"}, {p: \"b\"}]\nlist = @Each(rows, \"r\", Tag(r.p))\nusage = Query(\"get\", {days: $d}, {rows: []})\n$d = \"1\"\ntotal = @Count(usage.rows)\nm = Mutation(\"save\", {x: 1})\n");
var lst=(List<object>)rt3.Eval(rt3.Defs["list"],null);
A(lst.Count==2&&OpenUIRuntime.ToStr(rt3.Eval(((Bound)lst[1]).Node.Arg(0),((Bound)lst[1]).Scope))=="b","each");
A(S(rt3,"total")=="0","query default");
int calls=0; rt3.ToolProvider=(t,a)=>{calls++;return new Dictionary<string,object>{{"rows",new List<object>{1.0,2.0,3.0}}};};
A(S(rt3,"total")=="3"&&S(rt3,"total")=="3"&&calls==1,"query cached "+calls);
rt3.State["d"]="2"; A(S(rt3,"total")=="3"&&calls==2,"refetch on var change");
var rt4=Load("usage = Query(\"get\", {}, {rows: []})\nm = Mutation(\"save\", {})\ngo = Action([@Run(m), @Run(usage)])\n");
int muts=0; rt4.ToolProvider=(t,a)=>{if(t=="save"){muts++;throw new Exception("fail");}return null;};
rt4.Run(rt4.Defs["go"],null,null); A(muts==1,"mutation ran");
Console.WriteLine("PARSER OK");}}
