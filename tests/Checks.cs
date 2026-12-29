using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using SteamBlue;

class Checks {
    // Synthetic fixture identifiers below the Steam individual account range.
    const string id="76561190000000001";
    static int n;
    static void Check(bool b,string m) {if(!b)throw new Exception(m); n++;Console.WriteLine("OK "+m);}
    class Mock : IBridge {
        public State data=new State{id=id,game=2,play=3};
        public int writes;
        public bool error,wrong;
        public Task<State> Run(Op op) {
            if(op.action=="write"){
                writes++;
                if(!wrong) data=new State{id=data.id,game=op.to,play=op.restorePlay>0?op.restorePlay:data.play};
                if(error)throw new IOException("offline");
            }
            return Task.FromResult(data);
        }
        public void Dispose(){}
    }
    static async Task Fails(Task t) {
        try {await t;}catch {return;} throw new Exception("expected refusal");
    }
    static async Task Unit(string dir) {
        var log=new Journal(dir);var changer=new Switcher(log,x=>true);
        foreach(int g in new[]{1,2,3})foreach(int p in new[]{1,2,3}) {
            var m=new Mock();m.data.game=g;m.data.play=p;
            await changer.Apply(m,false);
            if(g==1)Check(log.Load()==null && m.writes==0,"already private "+p);
            else {
                Check(log.Load().game==g && m.data.game==1 && m.data.play==p,"hide "+g+" / "+p);
                await changer.Apply(m,true);
                Check(log.Load()==null && m.data.game==g && m.data.play==p,"restore "+g+" / "+p);
            }
        }
        var a=new Mock{error=true};
        await Fails(changer.Apply(a,false));
        Check(log.Load().game==2 && a.data.game==1,"lost response after write");
        a.data.id="76561190000000002";a.error=false;
        await Fails(changer.Apply(a,true));
        Check(log.Load()!=null && a.writes==1,"different account blocked");
        a.data.id=id;a.data.game=3;
        await Fails(changer.Apply(a,true));
        Check(log.Load()!=null && a.writes==1,"external change protected");
        a.data.game=1;
        await new Switcher(new Journal(dir),x=>false).Apply(a,true);
        Check(log.Load()==null && a.data.game==2,"recovery after restart");
        a.wrong=true;
        await Fails(changer.Apply(a,false));
        Check(log.Load()!=null,"rejected verification");
        await changer.Apply(a,true);
        Check(log.Load()==null && a.writes==3,"no-op after failed submission");
        await Fails(new Switcher(log,x=>false).Apply(a,false));
        Check(log.Load()==null && a.writes==3,"cancel before backup");
        a.wrong=false;await changer.Apply(a,false);
        a.data.play=1; a.error=true;
        await Fails(changer.Apply(a,true));
        Check(log.Load()!=null && a.data.play==3,"failed restore retains backup");
        await changer.Apply(a,true);
        Check(log.Load()==null,"readback clears restored backup");
    }
    class Scripted : IBridge {
        public Func<Op,State> respond;
        public int calls,posts;
        public Task<State> Run(Op op) {
            calls++;
            if(op.action=="write") posts++;
            return Task.FromResult(respond(op));
        }
        public void Dispose() {}
    }
    static async Task RetryChecks(string dir) {
        var mock=new Scripted();
        var progress=new List<int>();
        var read=new Op{action="read"};
        var write=new Op{action="write",id=id,from=2,play=3,to=1};
        var success=new State{id=id,game=2,play=3};
        var net=new State{error="network"};
        var pre=new State{error="preflight"};
        Func<RetryBridge> fresh=()=>{
            mock.calls=mock.posts=0; progress.Clear();
            return new RetryBridge(()=>mock,false,progress.Add,System.Threading.CancellationToken.None,
                (ms,t)=>{if(ms!=2000)throw new Exception("retry interval");return Task.FromResult(0);});
        };
        mock.respond=op=>net;
        using(var b=fresh()) {
            await Fails(b.Run(read));
            Check(mock.calls==6 && progress.SequenceEqual(new[]{1,2,3,4,5}),"exactly five retries on persistent failure");
        }
        mock.respond=op=>{if(mock.calls<6)throw Switcher.Problem("network");return success;};
        using(var b=fresh()) Check((await b.Run(read)).game==2 && mock.calls==6,"fifth retry recovers");
        mock.respond=op=>mock.calls==1?pre:success;
        using(var b=fresh()) Check(await b.Run(read)==success && mock.calls==2,"stop on first recovery");
        foreach(string code in new[]{"login","account","denied","changed","format","rejected"}) {
            mock.respond=op=>new State{error=code};
            using(var b=fresh()) Check((await b.Run(read)).error==code && mock.calls==1,"no retry "+code);
        }
        mock.respond=op=>mock.calls==4?success:pre;
        using(var b=fresh()) {
            await b.Run(read);
            await Fails(b.Run(write));
            Check(progress.Count==5 && mock.calls==7 && mock.posts==3,"shared budget across read and pre-submit checks");
        }
        mock.respond=op=>op.action=="write"?net:new State{id=id,game=1,play=3};
        using(var b=fresh()) Check((await b.Run(write)).game==1 && mock.posts==1 && mock.calls==2,"lost POST: read only, never resubmit");
        mock.respond=op=>op.action=="write"?net:success;
        using(var b=fresh()) {
            var journal=new Journal(dir);
            await Fails(new Switcher(journal,x=>true).Apply(b,false));
            Check(mock.posts==1 && journal.Load().game==2,"uncertain write retains recovery record");
            journal.Clear();
        }
        using(var cts=new System.Threading.CancellationTokenSource()) {
            mock.respond=op=>net;mock.calls=0;
            using(var b=new RetryBridge(()=>mock,false,i=>cts.Cancel(),cts.Token)) {
                await Fails(b.Run(read));
                Check(mock.calls==1,"cancel stops next attempt");
            }
        }
    }
    static async Task NavigationRecovery(string dir) {
        int created=0,retries=0;
        using(var b=new RetryBridge(()=>{
            int attempt=++created;
            var web=new WebBridge(Path.Combine(dir,"retry"));
            web.TestSetup=core=>{
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    string html="<html><script>g_steamID='"+id+"';</script><div id='profile_edit_config' data-profile-edit='"+
                        "{\"Privacy\":{\"PrivacySettings\":{\"PrivacyProfile\":3,\"PrivacyOwnedGames\":2,\"PrivacyPlaytime\":3},\"eCommentPermission\":0}}'></div></html>";
                    bool fail=attempt<=5;
                    e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)),
                        fail?503:200,fail?"Service Unavailable":"OK","Content-Type: text/html\r\nCache-Control: no-store");
                };
            };
            return web;
        },false,i=>retries=i,System.Threading.CancellationToken.None)) {
            var result=await b.Run(new Op{action="read"});
            Check(result.game==2 && retries==5 && created==6,"WebView2 recovers on final retry after five simulated 503s");
        }
    }
    static async Task Browser(string dir) {
        var j=new JavaScriptSerializer();
        var settings=new Dictionary<string,int>{{"PrivacyOwnedGames",2},{"PrivacyPlaytime",3},{"PrivacyProfile",3},
            {"PrivacyFriendsList",2},{"PrivacyInventory",1},{"PrivacyInventoryGifts",1},{"FutureField",15}};
        int posts=0;
        string failure=null;
        using(var bridge=new WebBridge(Path.Combine(dir,"profile"))) {
            bridge.TestSetup=core=>{
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    string content="",type="text/html";
                    var req=e.Request;
                    try {
                        if(req.Uri=="https://steamcommunity.com/my/edit/settings") {
                            var data=new { Privacy=new {PrivacySettings=settings,eCommentPermission=0} };
                            content="<html><body><script>g_steamID = '"+id+"';g_sessionID='fakeSession';</script>"+
                                "<div id='profile_edit_config' data-profile-edit='"+HttpUtility.HtmlAttributeEncode(j.Serialize(data))+"'></div></body></html>";
                        } else if(req.Uri=="https://steamcommunity.com/profiles/"+id+"/ajaxsetprivacy/" && req.Method=="POST") {
                            type="application/json";posts++;
                            string raw=new StreamReader(req.Content).ReadToEnd();
                            if(!raw.Contains("fakeSession") || !raw.Contains("eCommentPermission\"\r\n\r\n0")) throw new Exception("invalid session or comment");
                            string p=raw.Substring(raw.IndexOf('{'),raw.LastIndexOf('}')-raw.IndexOf('{')+1);
                            var fresh=j.Deserialize<Dictionary<string,int>>(p);
                            foreach(var kv in settings) if(kv.Key!="PrivacyOwnedGames" && fresh[kv.Key]!=kv.Value) throw new Exception("unexpected change: "+kv.Key);
                            settings=fresh;content="{\"success\":1}";
                        }
                    } catch(Exception ex){failure=ex.Message;content="{}";}
                    e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(content)),200,"OK","Content-Type: "+type+"\r\nCache-Control: no-store");
                };
            };
            await bridge.Open(false);
            var change=new Switcher(new Journal(dir),x=>true);
            try {
                await change.Apply(bridge,false);
                Check(posts==1 && settings["PrivacyOwnedGames"]==1,"WebView2 hide with mock Steam");
                settings["PrivacyInventory"]=3;
                await change.Apply(bridge,true);
                Check(posts==2 && settings["PrivacyOwnedGames"]==2 && settings["PrivacyInventory"]==3,"WebView2 restore and preserve external inventory");
                var bad=await bridge.Run(new Op{action="write",from=2,play=3,to=1,id="76561190000000002"});
                Check(bad.error=="account" && posts==2,"JS prevents cross-account write");
                var stale=await bridge.Run(new Op{action="write",from=3,play=3,to=1,id=id});
                Check(stale.error=="changed" && posts==2,"JS prevents stale write");
            } finally {if(failure!=null) Console.WriteLine("fixture: "+failure);}
        }
    }
    [STAThread] static int Main(string[] args) {
        var dir=Path.GetFullPath("build/test-"+Guid.NewGuid().ToString("N"));
        int result=1;
        Application.EnableVisualStyles();
        var ctx=new ApplicationContext();
        var timer=new System.Windows.Forms.Timer{Interval=50};
        timer.Tick+=async (s,e)=>{
            timer.Stop();
            try {
                await Unit(dir);
                await RetryChecks(dir);
                if(args.Length==0) { await Browser(dir); await NavigationRecovery(dir); }
                Console.WriteLine("PASS "+n);
                result=0;
            } catch(Exception ex){ Console.WriteLine(ex.ToString()); }
            ctx.ExitThread();
        };
        timer.Start();
        Application.Run(ctx);
        return result;
    }
}
