using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SteamBlue {
    public class State {
        public string id;
        public int game, play;
        public string error;
        public bool Valid() {
            return Regex.IsMatch(id ?? "", @"^7656119[0-9]{10}$") &&
                game>=1 && game<=3 && play>=1 && play<=3;
        }
    }
    public class Op {
        public string action, id;
        public int from, to, play, restorePlay;
    }
    public interface IBridge : IDisposable {
        Task<State> Run(Op op);
    }
    public class Journal {
        readonly string file;
        public Journal(string folder) {
            Directory.CreateDirectory(folder);
            file = Path.Combine(folder,"restore.json");
        }
        public State Load() {
            if(!File.Exists(file)) return null;
            try {
                State s = new JavaScriptSerializer().Deserialize<State>(File.ReadAllText(file));
                if (s.Valid() && s.game>1) return s;
            } catch {}
            throw new InvalidDataException("恢复记录损坏，已停止操作。请在 Steam 隐私设置中手动检查。");
        }
        public void Save(State s) {
            if(!s.Valid() || s.game==1) throw new InvalidDataException();
            string tmp = file + ".tmp";
            byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(s));
            using(var fs=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)) {
                fs.Write(bytes,0,bytes.Length);
                fs.Flush(true);
            }
            File.Move(tmp,file);
        }
        public void Clear() { File.Delete(file); }
    }
    public class Switcher {
        public readonly Journal log;
        readonly Func<string,bool> approve;
        public Switcher(Journal journal, Func<string,bool> confirm) { log=journal; approve=confirm; }
        public static string Level(int n) {return new[]{"未知","私密","仅限好友","公开"}[n];}
        public static Exception Problem(string code) {
            switch(code) {
                case "login": return new Exception("请先在 Steam 社区登录，再重试操作。");
                case "account": return new Exception("登录的 Steam 账号不匹配。请切回备份对应的账号后重试。");
                case "format": return new Exception("无法识别 Steam 隐私页面，请检查登录状态或网页版本。");
                case "changed": return new Exception("隐私设置已变化，操作已暂停。请检查后重试。");
                case "rejected": return new Exception("Steam 未确认保存，请检查隐私设置后重试。");
                case "network": case "preflight": return new ConnectionFailure("未能连接 Steam 社区。");
                case "denied": return new Exception("Steam 社区拒绝了请求，请检查登录状态或稍后再试。");
                default: return new Exception("Steam 社区返回了无法识别的结果。");
            }
        }
        static async Task<State> Call(IBridge b, Op op) {
            State s=await b.Run(op);
            if(s==null || !s.Valid() || !String.IsNullOrEmpty(s.error)) throw Problem(s==null ? "format" : s.error);
            if(op.id!=null && op.id!=s.id) throw Problem("account");
            return s;
        }
        public async Task<string> Apply(IBridge b, bool restore) {
            State saved=log.Load();
            if(restore != (saved!=null)) throw Problem("changed");
            State now=await Call(b,new Op{action="read",id=restore?saved.id:null});
            if(!restore) {
                if(now.game==1) return "游戏详情原本就是私密，已保留原设置。";
                if(!approve(now.id)) throw new OperationCanceledException();
                log.Save(now);
            } else {
                if(now.game==saved.game && now.play==saved.play) {
                    log.Clear();
                    return "已确认原隐私设置，无需修改。";
                }
                if(now.game!=1) throw Problem("changed");
            }
            int target=restore?saved.game:1;
            await Call(b,new Op{action="write",id=now.id,from=now.game,to=target,
                play=now.play,restorePlay=restore?saved.play:0});
            State check=await Call(b,new Op{action="read",id=now.id});
            if(check.game!=target || (restore && check.play!=saved.play))
                throw new Exception("回读结果与目标不符。已保留备份，请检查 Steam 设置后重试。");
            if(restore) log.Clear();
            return restore ? "已恢复游戏详情为「"+Level(target)+"」，并核对了游戏时长设置。"
                : "已隐藏游戏状态。请保持 Steam 好友状态为「在线」。";
        }
    }
}
