using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SteamBlue {
    class Tray : ApplicationContext {
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly ToolStripMenuItem status=new ToolStripMenuItem(),toggle=new ToolStripMenuItem(),exit=new ToolStripMenuItem();
        readonly ToolStripMenuItem account=new ToolStripMenuItem("切换网页登录账号…"), keep=new ToolStripMenuItem("保留当前设置并取消恢复…");
        readonly Switcher changer;
        readonly EdgeBridge edge;
        readonly KeysWindow keys;
        readonly ToolStripMenuItem shortcuts=new ToolStripMenuItem("设置快捷键…");
        ShortcutDialog editing;
        readonly string dir;
        readonly Icon blue=Load("blue"),off=Load("off"),warn=Load("warn"),busyIcon=Load("busy");
        bool busy,verified,disconnected,quitting;
        WebBridge activeWeb;
        int retryCount;
        CancellationTokenSource retryStop;
        readonly ToolStripMenuItem stopRetry=new ToolStripMenuItem("停止后续重试");
        static Icon Load(string id) {
            using(var s=typeof(Tray).Assembly.GetManifestResourceStream(id+".ico"))
            using(var ico=new Icon(s, SystemInformation.SmallIconSize)) return (Icon)ico.Clone();
        }
        public Tray(bool useEdge,string folder) {
            dir=folder;
            changer=new Switcher(new Journal(dir),Approve);
            if(useEdge) edge=new EdgeBridge();
            tray.ContextMenuStrip=menu;
            menu.ShowImageMargin=false;
            menu.Font=SystemFonts.MenuFont;
            status.Enabled=false;
            menu.Items.Add(status);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(toggle);
            menu.Items.Add(stopRetry);
            stopRetry.Click+=(s,e)=>{
                if(retryStop!=null) {retryStop.Cancel();Update();}
            };
            toggle.Click+=(s,e)=>Execute(false,false);
            menu.Items.Add("打开 Steam 隐私设置",null,(s,e)=>Launch("https://steamcommunity.com/my/edit/settings"));
            menu.Items.Add("将 Steam 好友状态设为在线",null,(s,e)=>Launch("steam://friends/status/online"));
            if(!useEdge) {
                menu.Items.Add("登录并检查当前设置…",null,(s,e)=>Execute(false,false,true));
                menu.Items.Add(account);
                account.Click+=(s,e)=>Execute(false,true);
            }
            menu.Items.Add(keep);
            keep.Click+=(s,e)=>Forget();
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(shortcuts);
            shortcuts.Click+=(s,e)=>EditShortcut();
            menu.Items.Add("使用说明",null,(s,e)=>Launch(Path.Combine(Application.StartupPath,"使用说明.txt")));
            menu.Items.Add(exit);
            exit.Click+=(s,e)=>Execute(true,false);
            keys=new KeysWindow(dir,()=>{if(editing==null) Execute(false,false);});
            tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left) Execute(false,false);};
            Update();
            tray.Visible=true;
            if(edge!=null) {
                edge.Disconnected+=()=>{disconnected=true;if(retryStop!=null) retryStop.Cancel();if(!busy) Quit();};
                edge.Listen();
            }
            if(changer.log.Load()!=null)
                Tip("上次未完成恢复。单击托盘图标可恢复原来的隐私设置。");
            else Tip("左键切换，右键打开菜单。"+(keys.Registered?"快捷键 "+keys.Label:keys.Binding==Keys.None?"快捷键已停用。":"快捷键被占用，请右键设置。"));
        }
        void EditShortcut() {
            if(editing!=null){editing.Activate();return;}
            if(busy || quitting)return;
            using(var dlg=new ShortcutDialog(keys)) {
                editing=dlg;
                try {
                    if(dlg.ShowDialog()==DialogResult.OK && !quitting) {
                        Update();
                        Tip(keys.Registered?"快捷键已设置为 "+keys.Label:"已停用全局快捷键。");
                    }
                } finally {editing=null;}
            }
        }
        void Launch(string target) {
            try {Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
            catch {MessageBox.Show("无法打开，请检查浏览器或 Steam 客户端。","SteamBlue");}
        }
        void Tip(string text) {
            tray.ShowBalloonTip(3200,"SteamBlue",text,ToolTipIcon.Info);
        }
        bool Approve(string id) {
            string file=Path.Combine(dir,"account.txt");
            string old=File.Exists(file)?File.ReadAllText(file):"";
            uint active=0;
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess")) {
                if(key!=null) active=unchecked((uint)Convert.ToInt32(key.GetValue("ActiveUser",0)));
            }
            if(active!=0 && (76561197960265728L+active).ToString()!=id)
                throw new Exception("Steam 客户端和网页登录的账号不同。请切换到同一账号后重试。");
            if(old==id) return true;
            if(MessageBox.Show("将隐藏此账号的游戏详情\nSteam ID  "+id+
                "\n\n好友将看不到游戏中状态、游戏列表、愿望单、成就及游戏时长。关闭模式或正常退出时会恢复原设置。\n\n请确认账号无误，并将 Steam 好友状态保持为在线。现在开启吗？",
                "SteamBlue  ·  首次确认",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                return false;
            File.WriteAllText(file,id);
            return true;
        }
        void Update() {
            State saved=changer.log.Load();
            bool pending=saved!=null;
            string connecting=retryCount==0?"正在连接 Steam…":"正在重试 "+retryCount+"/"+RetryBridge.Limit;
            if(retryStop!=null && retryStop.IsCancellationRequested) connecting="已取消后续重试";
            stopRetry.Visible=busy && retryCount>0 && retryStop!=null && !retryStop.IsCancellationRequested;
            string state=busy?connecting:!pending?"蓝色在线已关闭":verified?"蓝色在线已开启":"待恢复原设置";
            tray.Icon=busy?busyIcon:!pending?off:verified?blue:warn;
            tray.Text="SteamBlue  ·  "+state;
            status.Text=state+(edge==null?"    ·    网页版":"    ·    Edge");
            if(pending) status.Text+="    ·    原为"+Switcher.Level(saved.game);
            toggle.Text=pending?"恢复原隐私设置":"开启蓝色在线";
            toggle.ShortcutKeyDisplayString=keys.Registered?keys.Label:"";
            shortcuts.Enabled=!busy;
            shortcuts.Text=keys.Registered?"设置快捷键…":"设置快捷键…    "+keys.Label;
            toggle.Enabled=account.Enabled=keep.Enabled=exit.Enabled=!busy;
            keep.Visible=pending && !verified;
            exit.Text=pending?"恢复原设置并退出":"退出";
        }
        void Forget() {
            if(busy || MessageBox.Show("将删除本机的恢复记录，Steam 上的设置会保持现状。\n确认已手动检查或恢复隐私设置？",
                "SteamBlue",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            changer.log.Clear();verified=false;Update();
        }
        public void CheckOnly() { Execute(false,false,true); }
        async void Execute(bool quit,bool changeAccount,bool checkOnly=false) {
            if(quitting) return;
            if(editing!=null){editing.Activate();return;}
            if(busy) {if(activeWeb!=null) activeWeb.BringLoginForward();return;}
            busy=true;
            retryCount=0;
            retryStop=new CancellationTokenSource();
            bool leave=false;
            try {
                var saved=changer.log.Load();
                if(quit && saved==null){leave=true;return;}
                Update();
                using(var bridge=new RetryBridge(()=>{
                    if(edge!=null) return edge;
                    activeWeb=new WebBridge(Path.Combine(dir,"WebProfile"));
                    return activeWeb;
                }, changeAccount, n=>{retryCount=n;Update();}, retryStop.Token)) {
                    if(changeAccount || checkOnly) {
                        State who=await bridge.Run(new Op{action="read"});
                        if(who==null || !who.Valid()) throw Switcher.Problem(who==null?"format":who.error);
                        Tip("已登录账号 "+who.id+"，游戏详情为「"+Switcher.Level(who.game)+"」。未更改设置。");
                    } else {
                        string msg=await changer.Apply(bridge,saved!=null);
                        verified=changer.log.Load()!=null;
                        leave=quit;
                        if(!quit) Tip(msg);
                    }
                }
            } catch(OperationCanceledException) {
                if(!disconnected) Tip(changer.log.Load()==null?"已取消操作。":"已停止重试，保留原来的隐私备份。");
            } catch(Exception ex) {
                verified=false;
                if(!disconnected) {
                    State saved=changer.log.Load();
                    string info=ex.Message+(saved!=null?"\n\n已保留账号 "+saved.id+" 的备份，原游戏详情为「"+Switcher.Level(saved.game)+"」。":"");
                    if(quit && saved!=null)
                        leave=MessageBox.Show(info+"\n仍要退出并留待下次恢复吗？","SteamBlue  ·  恢复未完成",
                            MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                    else MessageBox.Show(info,"SteamBlue  ·  未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            } finally {
                activeWeb=null;busy=false;retryStop.Dispose();retryStop=null;
                if(disconnected || leave) Quit(); else Update();
            }
        }
        void Quit() {
            if(quitting) return;
            quitting=true;
            if(editing!=null)editing.Close();
            tray.Visible=false;
            tray.Dispose();menu.Dispose();keys.Dispose();
            blue.Dispose();off.Dispose();warn.Dispose();busyIcon.Dispose();
            ExitThread();
        }
    }
    class Program {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static void Main(string[] args) {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool edge=args.Length>0 && args[0]==EdgeBridge.Origin;
            bool check=args.Length==1 && args[0]=="--check";
            if(args.Length>0 && !edge && !check) return;
            bool first;
            using(var mutex=new Mutex(true,@"Local\SteamBlue.Privacy.Tray.v1",out first)) {
                if(!first) {MessageBox.Show("SteamBlue 已在运行，请查看任务栏右下角的隐藏图标。","SteamBlue");return;}
                try {
                    string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SteamBlue");
                    var tray=new Tray(edge,dir);
                    if(check) {
                        EventHandler once=null;
                        once=(o,e)=>{Application.Idle-=once;tray.CheckOnly();};
                        Application.Idle+=once;
                    }
                    Application.Run(tray);
                } catch(Exception e) {MessageBox.Show(e.Message,"SteamBlue",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            }
        }
    }
}
