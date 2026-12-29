using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SteamBlue {
    sealed class KeysWindow : NativeWindow, IDisposable {
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        internal const Keys DefaultKey=Keys.Control|Keys.Alt|Keys.B;
        readonly string path;
        readonly Action toggle;
        int active;
        public Keys Binding {get;private set;}
        public bool Registered {get{return active!=0;}}
        public string Label {get{return Registered?Display(Binding):Binding==Keys.None?"已停用":"未注册";}}
        public KeysWindow(string folder,Action action) {
            toggle=action;
            path=Path.Combine(folder,"hotkey.txt");
            CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
            Binding=DefaultKey;
            try {
                Keys value;
                if(File.Exists(path) && Enum.TryParse<Keys>(File.ReadAllText(path).Trim(),out value) && Valid(value))
                    Binding=value;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            if(Binding!=Keys.None && Register(1,Binding)) active=1;
        }
        public static bool Valid(Keys chord) {
            if(chord==Keys.None) return true;
            var key=chord & Keys.KeyCode;
            var mods=chord & Keys.Modifiers;
            if((mods & ~(Keys.Control|Keys.Shift|Keys.Alt))!=0 || key==Keys.F12) return false;
            if(key>=Keys.F1 && key<=Keys.F24) return true;
            if(mods==Keys.None) return false;
            return (key>=Keys.A && key<=Keys.Z) || (key>=Keys.D0 && key<=Keys.D9) ||
                (key>=Keys.NumPad0 && key<=Keys.Divide) || (key>=Keys.PageUp && key<=Keys.Down) ||
                key==Keys.Insert || key==Keys.Delete || key==Keys.Space ||
                (key>=Keys.OemSemicolon && key<=Keys.Oemtilde) || (key>=Keys.OemOpenBrackets && key<=Keys.OemQuotes);
        }
        public static string Display(Keys chord) {
            if(chord==Keys.None) return "已停用";
            var key=chord & Keys.KeyCode;
            var name=(key>=Keys.D0 && key<=Keys.D9)?((int)key-(int)Keys.D0).ToString():key.ToString();
            return ((chord&Keys.Control)!=0?"Ctrl + ":"")+((chord&Keys.Alt)!=0?"Alt + ":"")+
                   ((chord&Keys.Shift)!=0?"Shift + ":"")+name;
        }
        bool Register(int slot,Keys chord) {
            uint mods=0x4000;
            if((chord&Keys.Control)!=0)mods|=2;
            if((chord&Keys.Alt)!=0)mods|=1;
            if((chord&Keys.Shift)!=0)mods|=4;
            return RegisterHotKey(Handle,slot,mods,(uint)(chord & Keys.KeyCode));
        }
        public string Save(Keys chord) {
            if(!Valid(chord))return "请选择其他快捷键。";
            if(chord==Binding && Registered)return null;
            // Reserve a second slot first, so a failed change leaves the old shortcut working.
            int next=chord==Keys.None?0:active==1?2:1;
            if(next!=0 && !Register(next,chord))return "快捷键已被占用或由系统保留，请换一组。";
            string tmp=path+".tmp";
            try {
                File.WriteAllText(tmp,chord.ToString());
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            } catch(Exception) {
                if(next!=0)UnregisterHotKey(Handle,next);
                return "无法保存快捷键，请检查本地配置目录。";
            }
            if(Registered)UnregisterHotKey(Handle,active);
            Binding=chord;
            active=next;
            return null;
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x312 && Registered && m.WParam.ToInt32()==active) toggle();
            base.WndProc(ref m);
        }
        public void Dispose(){if(Registered) UnregisterHotKey(Handle,active);active=0;DestroyHandle();}
    }

    sealed class ShortcutDialog : Form {
        readonly KeysWindow ownerKeys;
        readonly TextBox field=new TextBox();
        readonly Label hint=new Label();
        readonly Button save=new Button();
        Keys pending;
        const string help="使用 Ctrl、Alt 或 Shift 搭配字母、数字等，也可单按功能键。";
        public ShortcutDialog(KeysWindow keys) {
            ownerKeys=keys;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Microsoft YaHei UI",9F);
            Text="SteamBlue  ·  设置快捷键";
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            ClientSize=new Size(464,214);
            BackColor=SystemColors.Window;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var title=new Label{Text="切换蓝色在线",AutoSize=true,Location=new Point(20,16),Font=new Font(Font,FontStyle.Bold)};
            var current=new Label{Text="当前    "+keys.Label,ForeColor=SystemColors.GrayText,TextAlign=ContentAlignment.MiddleRight};
            current.SetBounds(160,12,284,26);
            field.ReadOnly=true;
            field.ShortcutsEnabled=false;
            field.BackColor=Color.FromArgb(244,248,253);
            field.ForeColor=Color.FromArgb(15,88,158);
            field.TextAlign=HorizontalAlignment.Center;
            field.Font=new Font("Segoe UI",14F,FontStyle.Bold);
            field.SetBounds(20,48,424,40);
            field.AccessibleName="按下新的组合键";
            field.ImeMode=ImeMode.Disable;
            hint.SetBounds(20,94,424,51);
            Controls.AddRange(new Control[]{field,title,current,hint});
            var reset=MakeButton("恢复默认",20,90);
            var disable=MakeButton("停用",118,72);
            var cancel=MakeButton("取消",272,80);
            save.Text="保存";
            save.SetBounds(360,158,84,34);
            save.BackColor=Color.FromArgb(12,101,190);
            save.ForeColor=Color.White;
            save.FlatStyle=FlatStyle.Flat;
            Controls.Add(save);
            AcceptButton=save;CancelButton=cancel;
            cancel.DialogResult=DialogResult.Cancel;
            reset.Click+=(s,e)=>SelectChord(KeysWindow.DefaultKey);
            disable.Click+=(s,e)=>SelectChord(Keys.None);
            save.Click+=(s,e)=>{
                string error=keys.Save(pending);
                if(error==null) {DialogResult=DialogResult.OK;return;}
                Warn(error);
            };
            KeyPreview=true;
            SelectChord(keys.Binding);
            Shown+=(s,e)=>{field.Focus();field.DeselectAll();};
        }
        Button MakeButton(string text,int x,int width) {
            var b=new Button{Text=text,UseVisualStyleBackColor=true};
            b.SetBounds(x,158,width,34);
            Controls.Add(b);return b;
        }
        void Warn(string message) {
            hint.Text=message;hint.ForeColor=Color.Firebrick;save.Enabled=false;field.Focus();
        }
        void SelectChord(Keys chord) {
            pending=chord;
            field.Text=KeysWindow.Display(chord);
            hint.Text=chord==Keys.None?"停用后仍可单击托盘图标切换。":"请按下新快捷键，然后点「保存」。\n"+help;
            hint.ForeColor=SystemColors.ControlText;
            save.Enabled=true;
            field.Focus();field.DeselectAll();
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData) {
            if(keyData==Keys.Escape || keyData==Keys.Return || keyData==Keys.Tab || keyData==(Keys.Shift|Keys.Tab))
                return base.ProcessCmdKey(ref msg,keyData);
            var key=keyData & Keys.KeyCode;
            if(key==Keys.ControlKey || key==Keys.ShiftKey || key==Keys.Menu) return true;
            if(KeysWindow.Valid(keyData)) SelectChord(keyData);
            else Warn(key==Keys.F12?"F12 由 Windows 保留，请换一个键。":help);
            return true;
        }
    }
}
