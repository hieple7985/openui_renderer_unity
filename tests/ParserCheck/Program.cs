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
// mutation: success is dirty and refreshes queries; failure stops later steps
int fetches=0; var rt5=Load("usage = Query(\"get\", {}, {rows: []})\nm = Mutation(\"save\", {})\ngo = Action([@Run(m), @Run(usage)])\ntotal = @Count(usage.rows)\n");
rt5.ToolProvider=(t,a)=>{if(t=="get")fetches++;return new Dictionary<string,object>{{"rows",new List<object>{1.0}}};};
S(rt5,"total"); A(fetches==1,"first fetch");
A(rt5.Run(rt5.Defs["go"],null,null),"successful mutation is dirty"); S(rt5,"total"); A(fetches==2,"mutation refreshed queries");
var rt6=Load("usage = Query(\"get\", {}, {rows: []})\nm = Mutation(\"save\", {})\ngo = Action([@Run(m), @Set($x, 1)])\n$x = 0\ntotal = @Count(usage.rows)\n");
rt6.ToolProvider=(t,a)=>{if(t=="save")throw new Exception("fail");return null;};
A(rt6.Run(rt6.Defs["go"],null,null)&&OpenUIRuntime.ToNum(rt6.GetState("x"))==0,"failed mutation stops later steps and rebuilds so the error callout can show");
// query failure falls back to defaults and is cached; nested args do not collide
int boom=0; var rt7=Load("usage = Query(\"get\", {f: {a: $a}}, {rows: [9]})\n$a = 1\ntotal = @Sum(usage.rows)\n");
rt7.ToolProvider=(t,a)=>{boom++;throw new Exception("x");};
A(S(rt7,"total")=="9"&&S(rt7,"total")=="9"&&boom==1,"query failure -> defaults, cached "+boom);
var rt8=Load("usage = Query(\"get\", {f: {a: $a}}, {rows: []})\n$a = 1\ntotal = @Sum(usage.rows)\n");
rt8.ToolProvider=(t,a)=>new Dictionary<string,object>{{"rows",new List<object>{OpenUIRuntime.ToNum(((Dictionary<string,object>)a["f"])["a"])}}};
A(S(rt8,"total")=="1","nested arg 1"); rt8.State["a"]=2.0; A(S(rt8,"total")=="2","nested arg key distinguishes values");
// operators and functions
var rt9=Load("a1 = 7 % 4\na2 = 2 < 3 && 3 <= 3 && 4 > 3 && 1 != 2\na3 = \"b\" > \"a\"\na4 = \"1\" == 1\na5 = null || \"d\"\na6 = false ? 1 : true ? 2 : 3\na7 = 1 - -2\na8 = !(1 == 2)\na9 = 1 / 0\nb1 = @Round(2.5)\nb2 = @Round(1.234, 99)\nrows = [{n: 3, k: \"a\"}, {n: 3, k: \"b\"}, {n: 1, k: \"c\"}]\nb3 = @Sort(rows, \"n\", \"desc\").k\nb4 = @Count(@Filter(rows, \"k\", \"contains\", \"B\"))\nb5 = @Filter(rows, \"n\", \"<=\", 1).k\n");
foreach(var (id,exp) in new[]{("a1","3"),("a2","true"),("a3","true"),("a4","true"),("a5","d"),("a6","2"),("a7","3"),("a8","true"),("a9",""),("b1","3"),("b2","1.234")}) A(S(rt9,id)==exp,id+" "+S(rt9,id)+" != "+exp);
A(string.Join(",",((List<object>)rt9.Eval(rt9.Defs["b3"],null)).Select(OpenUIRuntime.ToStr))=="a,b,c","sort desc keeps ties in original order");
A(S(rt9,"b4")=="1","filter contains"); A(string.Join(",",((List<object>)rt9.Eval(rt9.Defs["b5"],null)).Select(OpenUIRuntime.ToStr))=="c","filter <=");
// actions through references, cycles
var rt10=Load("a = Action([b])\nb = @Set($v, \"1\")\n$v = \"0\"\nloop = Action([loop])\nx = Action([@ToAssistant(\"m\")])\n");
A(rt10.Run(rt10.Defs["a"],null,null)&&rt10.GetState("v").Equals("1"),"action via ref");
rt10.Run(rt10.Defs["loop"],null,null);
var evs=new List<OpenUIEvent>(); A(!rt10.Run(rt10.Defs["x"],null,evs.Add)&&evs.Count==1,"event only is not dirty");
rt10.Run(rt10.Defs["x"],null,e=>throw new Exception("handler"));
// self-referencing values terminate
var rt11=Load("a = b\nb = a\nc = [c, c]\nd = @Count(c)\n"); S(rt11,"a");
// parser: nesting, escapes, root selection, last definition wins, completeness
A(OpenUILang.Parse("x = "+new string('[',5000)+new string(']',5000),out _).Count==0,"deep nesting rejected without crashing");
A(OpenUILang.Parse("x = "+new string('(',5000),out _).Count==0,"deep parens rejected");
A(S(Load("s = \"caf\\u00e9\\r\"\n"),"s")=="caf\u00e9\r","unicode and \\r escapes");
OpenUILang.Parse("q = Query(\"t\", {}, {})\na = Action([])\nx = Stack([])\n",out var r1); A(r1=="x","root skips Query/Action");
A(OpenUILang.Parse("root = Stack([])\nr = a == b\n",out _).ContainsKey("r"),"== in value");
A(OpenUILang.Parse("root = Stack([])\nroot = Card([])\n",out _)["root"].Name=="Card","last definition wins");
A(!OpenUILang.Parse("n = 12",out _).ContainsKey("n")&&OpenUILang.Parse("n = 12",out _,true).ContainsKey("n"),"bare tail needs complete");
A(OpenUILang.Parse("x = )\ny = Stack([])\n",out _).ContainsKey("y"),"stray closer does not swallow later statements");
// streaming: a definition, once present, never changes content as text grows
var fullText="root = Stack([a, b])\na = TextContent(\"hi\" + \" there\")\nb = Button(\"Go\", @Set($v, 1))\n$v = 0\n";
var finalDefs=OpenUILang.Parse(fullText,out _);
for(int i=0;i<=fullText.Length;i++){var p=OpenUILang.Parse(fullText.Substring(0,i),out _);foreach(var kv in p)A(kv.Value.Kind==finalDefs[kv.Key].Kind&&kv.Value.Items.Count==finalDefs[kv.Key].Items.Count,"stable "+kv.Key+"@"+i);}
Console.WriteLine("PARSER OK");
var gaps=GapCheck.Run(); if(gaps>0){Console.WriteLine("GAP CHECKS FAILED: "+gaps);Environment.Exit(1);}}}
