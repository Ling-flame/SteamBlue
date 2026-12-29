using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SteamBlue {
    public class WebBridge : IBridge {
        readonly Form window=new Form();
        readonly WebView2 browser=new WebView2();
        readonly string profile;
        const string page="https://steamcommunity.com/my/edit/settings";
        const string login="https://steamcommunity.com/login/home/?goto=%2Fmy%2Fedit%2Fsettings&l=schinese";
        readonly TaskCompletionSource<bool> ready=new TaskCompletionSource<bool>();
        TaskCompletionSource<State> answer;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        string script;
        bool disposed, loggingIn;
        public Action<CoreWebView2> TestSetup;
        public WebBridge(string dir) {
            profile=dir;
            window.Text="SteamBlue  ·  请在 steamcommunity.com 登录";
            window.StartPosition=FormStartPosition.CenterScreen;
            window.ClientSize=new Size(Math.Min(Screen.PrimaryScreen.WorkingArea.Width-48,1000),
                Math.Min(Screen.PrimaryScreen.WorkingArea.Height-80,740));
            window.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            browser.Dock=DockStyle.Fill;
            window.Controls.Add(browser);
            window.FormClosing+=(s,e)=>{if(!disposed) {e.Cancel=true;ready.TrySetCanceled();}};
            using(var reader=new StreamReader(typeof(WebBridge).Assembly.GetManifestResourceStream("bridge.js")))
                script=reader.ReadToEnd();
        }
        static bool Allowed(string url) {
            Uri u;
            return Uri.TryCreate(url,UriKind.Absolute,out u) && u.Scheme=="https" && u.IsDefaultPort &&
                (u.Host=="steamcommunity.com" || u.Host=="login.steampowered.com" || u.Host=="store.steampowered.com");
        }
        static bool Settings(string url) {
            return Allowed(url) && new Uri(url).Host=="steamcommunity.com" &&
                new Uri(url).AbsolutePath.TrimEnd('/').EndsWith("/edit/settings",StringComparison.OrdinalIgnoreCase);
        }
        public void BringLoginForward() {
            if(disposed || !loggingIn || ready.Task.IsCompleted) return;
            window.Show();
            window.WindowState=FormWindowState.Normal;
            window.BringToFront();
            window.Activate();
        }
        public async Task Open(bool changeAccount) {
            var env=await CoreWebView2Environment.CreateAsync(null,profile);
            if(disposed) throw new OperationCanceledException();
            var formHandle=window.Handle;
            var webHandle=browser.Handle;
            await browser.EnsureCoreWebView2Async(env);
            var core=browser.CoreWebView2;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.DownloadStarting+=(s,e)=>e.Cancel=true;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NavigationStarting+=(s,e)=>{
                if(!Allowed(e.Uri)) e.Cancel=true;
                if(ready.Task.IsCompleted && answer!=null) answer.TrySetException(Switcher.Problem("login"));
            };
            core.ProcessFailed+=(s,e)=>{
                ready.TrySetException(Switcher.Problem("network"));
                if(answer!=null) answer.TrySetException(Switcher.Problem("network"));
            };
            core.NavigationCompleted+=(s,e)=>{
                if(disposed || ready.Task.IsCompleted) return;
                if(!e.IsSuccess) {
                    if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)
                        ready.TrySetException(Switcher.Problem("network"));
                    return;
                }
                if(e.HttpStatusCode==408 || e.HttpStatusCode>=500) {
                    ready.TrySetException(Switcher.Problem("network"));return;
                }
                if(e.HttpStatusCode>=400) {
                    ready.TrySetException(Switcher.Problem("denied"));return;
                }
                if(Settings(core.Source)) {
                    window.Hide();
                    ready.TrySetResult(true);
                } else if(Allowed(core.Source) && new Uri(core.Source).AbsolutePath.StartsWith("/login")) {
                    loggingIn=true;
                    BringLoginForward();
                    window.BeginInvoke(new Action(()=>{
                        if(disposed || ready.Task.IsCompleted) return;
                        window.Hide();
                        BringLoginForward();
                    }));
                } else if(loggingIn && Allowed(core.Source)) {
                    core.Navigate(page);
                } else ready.TrySetException(Switcher.Problem("login"));
            };
            core.WebMessageReceived+=(s,e)=>{
                if(disposed || answer==null || !Settings(e.Source)) return;
                try {
                    var reply=json.Deserialize<Envelope>(e.WebMessageAsJson);
                    if(reply.tag==tag) answer.TrySetResult(reply.result);
                } catch {}
            };
            if(TestSetup!=null) TestSetup(core);
            if(changeAccount) await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.Cookies);
            core.Navigate(changeAccount?login:page);
            if(await Task.WhenAny(ready.Task,Task.Delay(25000))!=ready.Task && !loggingIn)
                throw Switcher.Problem("network");
            if(await Task.WhenAny(ready.Task,Task.Delay(300000))!=ready.Task)
                throw new Exception("登录超时，请重试。");
            await ready.Task;
            await Task.Yield();
        }
        class Envelope {public string tag {get;set;} public State result {get;set;}}
        string tag;
        public async Task<State> Run(Op op) {
            var core=browser.CoreWebView2;
            if(!Settings(core.Source)) throw Switcher.Problem("login");
            tag=Guid.NewGuid().ToString("N");
            answer=new TaskCompletionSource<State>();
            string js="(function(){"+script+"\nsteamBlue("+json.Serialize(op)+
                ").then(result=>window.chrome.webview.postMessage({tag:'"+tag+"',result}));})();";
            var task=answer.Task;
            await core.ExecuteScriptAsync(js);
            if(await Task.WhenAny(task,Task.Delay(17500))!=task) throw Switcher.Problem("network");
            await Task.Yield();
            return await task;
        }
        public void Dispose() {
            disposed=true;
            window.Dispose();
        }
    }

    // Edge launches this process itself. No TCP listener, browser cookies or tokens cross the pipe.
    public class EdgeBridge : IBridge {
        public const string Origin="chrome-extension://egaepghafkoappejecpjjaagalfheilb/";
        readonly Stream input=Console.OpenStandardInput(), output=Console.OpenStandardOutput();
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        TaskCompletionSource<State> pending;
        bool closed;
        public event Action Disconnected;
        byte[] Receive(int count) {
            byte[] buffer=new byte[count];
            for(int pos=0;pos<count;) {
                int n=input.Read(buffer,pos,count-pos);
                if(n==0) throw new EndOfStreamException();
                pos+=n;
            }
            return buffer;
        }
        public async void Listen() {
            try {
                while(!closed) {
                    var msg=await Task.Run(()=>{
                        int n=BitConverter.ToInt32(Receive(4),0);
                        if(n<2 || n>4096) throw new InvalidDataException();
                        return json.Deserialize<State>(Encoding.UTF8.GetString(Receive(n)));
                    });
                    if(pending!=null) pending.TrySetResult(msg);
                }
            } catch {
                closed=true;
                if(pending!=null) pending.TrySetException(Switcher.Problem("network"));
                if(Disconnected!=null) Disconnected();
            }
        }
        void Send(Op op) {
            byte[] data=Encoding.UTF8.GetBytes(json.Serialize(op));
            output.Write(BitConverter.GetBytes(data.Length),0,4);
            output.Write(data,0,data.Length);
            output.Flush();
        }
        public async Task<State> Run(Op op) {
            if(closed) throw new IOException("Edge 连接已断开，请重新启动托盘工具。");
            pending=new TaskCompletionSource<State>();
            var task=pending.Task;
            Send(op);
            if(await Task.WhenAny(task,Task.Delay(35000))!=task) {
                closed=true;
                throw new IOException("Edge 响应超时，请重新启动托盘工具。");
            }
            return await task;
        }
        public void Dispose() {
            if(!closed) try {Send(new Op{action="close"});} catch {closed=true;}
        }
    }
}
