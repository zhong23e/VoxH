using System.Drawing.Imaging;
if(args.Length!=1)throw new ArgumentException("Specify the output directory");
var dir=Directory.CreateDirectory(args[0]).FullName;
Art.IconFile(Path.Combine(dir,"VoxH.ico"));
Art.IconFile(Path.Combine(dir,"VoxH-Inverse.ico"),true);
foreach(int n in new[]{16,20,24,32,40,48,64,128,256,512}){
 using var b=Art.Logo(n);b.Save(Path.Combine(dir,$"VoxH-{n}.png"),ImageFormat.Png);
 using var inv=Art.Logo(n,true);inv.Save(Path.Combine(dir,$"VoxH-Inverse-{n}.png"),ImageFormat.Png);
}
using var board=new Bitmap(540,180);
using var g=Graphics.FromImage(board);
foreach(int i in new[]{0,1}){
 int x=270*i;
 using var bg=new SolidBrush(Art.C(i==0?0xf5f5f5:0x202020));
 g.FillRectangle(bg,x,0,270,180);
 foreach(var (n,left,top) in new[]{(128,20,26),(48,174,34),(32,162,105),(16,216,113)}){
  using var mark=Art.Logo(n,i==1);g.DrawImageUnscaled(mark,x+left,top);
 }
}
board.Save(Path.Combine(dir,"VoxH-preview.png"),ImageFormat.Png);
