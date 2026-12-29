using System;
using System.Threading;
using System.Threading.Tasks;

namespace SteamBlue {
    public sealed class ConnectionFailure : Exception {
        public ConnectionFailure(string message) : base(message) {}
    }

    // One budget for the complete tray command, including opening WebView2 and verification.
    public sealed class RetryBridge : IBridge {
        public const int Limit=5;
        readonly Func<IBridge> create;
        readonly Action<int> progress;
        readonly CancellationToken stop;
        readonly Func<int,CancellationToken,Task> delay;
        IBridge current;
        bool changeAccount;
        int used;

        public RetryBridge(Func<IBridge> factory, bool change, Action<int> onRetry, CancellationToken token,
                           Func<int,CancellationToken,Task> wait=null) {
            create=factory; changeAccount=change; progress=onRetry; stop=token;
            delay=wait ?? Task.Delay;
        }

        public async Task<State> Run(Op op) {
            bool verifyOnly=false;
            for(;;) {
                bool sent=false;
                string failure="network";
                try {
                    if(current==null) {
                        current=create();
                        var web=current as WebBridge;
                        if(web!=null) {
                            bool change=changeAccount;
                            changeAccount=false; // Never clear a newly established session on a retry.
                            await web.Open(change);
                        }
                    }
                    var request=verifyOnly ? new Op{action="read",id=op.id} : op;
                    sent=request.action=="write";
                    var result=await current.Run(request);
                    if(result==null) throw Switcher.Problem("format");
                    if(result.error!="network" && result.error!="preflight") {
                        if(verifyOnly && String.IsNullOrEmpty(result.error)) {
                            if(result.id!=op.id) throw Switcher.Problem("account");
                            if(result.game!=op.to || (op.restorePlay!=0 && result.play!=op.restorePlay))
                                throw new Exception("提交时连接中断，回读未确认目标设置。已保留备份，未重复提交。");
                        }
                        return result;
                    }
                    failure=result.error;
                } catch(ConnectionFailure) {
                    // A timeout during a write may occur after Steam has accepted it.
                }
                if(sent && failure!="preflight") verifyOnly=true;
                // Let WebView2 event handlers unwind before disposing the failed instance.
                await Task.Yield();
                Dispose();
                if(used==Limit)
                    throw new ConnectionFailure("已重试 5 次，仍无法连接 Steam 社区。请检查 steamcommunity.com 的网络连接。");
                stop.ThrowIfCancellationRequested();
                progress(++used);
                await delay(2000,stop);
                stop.ThrowIfCancellationRequested();
            }
        }

        public void Dispose() {
            if(current!=null) current.Dispose();
            current=null;
        }
    }
}
