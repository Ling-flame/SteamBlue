using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class Artwork {
    static void Main() {
        foreach(string name in new[]{"blue","off","warn","busy"}) {
            Color fill=name=="blue"?Color.FromArgb(0,149,240):name=="off"?Color.FromArgb(92,106,123):
                name=="warn"?Color.FromArgb(222,132,12):Color.FromArgb(104,93,210);
            int[] sizes={16,20,24,32,40,48,64,128,256};
            using(var w=new BinaryWriter(File.Create("build/"+name+".ico"))) {
                w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
                int offset=6+sizes.Length*16;
                using(var content=new MemoryStream()) {
                    foreach(int size in sizes) {
                        int start=(int)content.Position;
                        using(var bmp=new Bitmap(size,size))
                        using(var g=Graphics.FromImage(bmp))
                        using(var b=new SolidBrush(fill))
                        using(var p=new Pen(Color.White,1.8f)) {
                            g.SmoothingMode=SmoothingMode.AntiAlias;
                            g.ScaleTransform(size/16f,size/16f);
                            g.FillEllipse(b,0.4f,0.4f,15.2f,15.2f);
                            g.DrawEllipse(new Pen(Color.FromArgb(185,255,255,255),0.65f),0.5f,0.5f,15,15);
                            p.StartCap=p.EndCap=LineCap.Round;
                            g.DrawArc(p,3.8f,4.1f,8.4f,8.4f,-50,280);
                            g.DrawLine(p,8,3.3f,8,7.3f);
                            bmp.Save(content,ImageFormat.Png);
                        }
                        w.Write((byte)size);w.Write((byte)size);w.Write((short)0);
                        w.Write((short)1);w.Write((short)32);
                        w.Write((int)content.Position-start);w.Write(offset+start);
                    }
                    w.Write(content.ToArray());
                }
            }
        }
    }
}
