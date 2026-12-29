using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using SteamBlue;
class KeysChecks {
    static int n;
    static void Check(bool pass,string name) {
        if(!pass)throw new Exception(name);
        Console.WriteLine("OK "+name);n++;
    }
    static void Press(ShortcutDialog form, Keys value) {
        var method=typeof(ShortcutDialog).GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        method.Invoke(form,new object[]{new Message(),value});
    }
    [STAThread] static int Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string dir=Path.GetFullPath("build/keys-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"hotkey.txt");
        string second=Directory.CreateDirectory(Path.Combine(dir,"space")).FullName;
        File.WriteAllText(file,"None");
        File.WriteAllText(Path.Combine(second,"hotkey.txt"),"None");
        Keys a=Keys.Control|Keys.Shift|Keys.F22, b=Keys.Control|Keys.Alt|Keys.F23;
        Check(KeysWindow.Display(KeysWindow.DefaultKey)=="Ctrl + Alt + B","default unchanged");
        Check(KeysWindow.Valid(Keys.Shift|Keys.D5) && KeysWindow.Display(Keys.Shift|Keys.D5)=="Shift + 5","number capture");
        Check(KeysWindow.Valid(Keys.F8) && !KeysWindow.Valid(Keys.F12) && !KeysWindow.Valid(Keys.A) && !KeysWindow.Valid(Keys.Alt),"validation");
        using(var first=new KeysWindow(dir,()=>{}))
        using(var other=new KeysWindow(second,()=>{})) {
            Check(!first.Registered && first.Binding==Keys.None,"start disabled");
            Check(first.Save(a)==null && first.Registered,"register new combination");
            Check(other.Save(b)==null,"reserve conflicting shortcut");
            string original=File.ReadAllText(file);
            Check(first.Save(b)!=null && first.Registered && first.Binding==a && File.ReadAllText(file)==original,"conflict keeps previous preference");
            Check(other.Save(a)!=null,"old binding still registered");
            Check(other.Save(Keys.None)==null && !other.Registered,"release on disable");
            Directory.CreateDirectory(file+".tmp");
            Check(first.Save(b)!=null && first.Registered && first.Binding==a,"write failure preserves old registration");
            Check(other.Save(b)==null,"write failure frees temporary registration");
            Directory.Delete(file+".tmp");
            using(var dlg=new ShortcutDialog(first)) {
                dlg.ShowInTaskbar=false;
                dlg.Opacity=0;
                dlg.Show();
                var field=dlg.Controls.OfType<TextBox>().Single();
                var save=dlg.Controls.OfType<Button>().Single(x=>x.Text=="保存");
                Press(dlg,Keys.J);
                Check(!save.Enabled,"plain letter blocked in editor");
                Press(dlg,b);
                save.PerformClick();
                Check(!save.Enabled && first.Binding==a,"editor shows conflict");
                dlg.Controls.OfType<Button>().Single(x=>x.Text=="恢复默认").PerformClick();
                Check(field.Text=="Ctrl + Alt + B" && first.Binding==a,"reset does not apply until saved");
                Press(dlg,Keys.Control|Keys.Alt|Keys.D7);
                Check(field.Text=="Ctrl + Alt + 7" && save.Enabled,"editor captures chord");
                using(var pic=new Bitmap(dlg.Width,dlg.Height)){
                    dlg.DrawToBitmap(pic,new Rectangle(Point.Empty,pic.Size));pic.Save("build/shortcut-preview.png");
                }
                other.Save(Keys.None);
                Press(dlg,b);
                save.PerformClick();
                Check(first.Binding==b && first.Registered && other.Save(a)==null,"save applies hotkey and releases old binding");
                dlg.Close();
            }
        }
        using(var first=new KeysWindow(dir,()=>{})) {
            Check(first.Registered && first.Binding==b,"saved combination survives restart");
            Check(first.Save(Keys.None)==null && !first.Registered,"disable custom hotkey");
        }
        using(var first=new KeysWindow(dir,()=>{}))Check(!first.Registered && first.Binding==Keys.None,"disabled setting survives restart");
        Console.WriteLine("PASS "+n);
        return 0;
    }
}
