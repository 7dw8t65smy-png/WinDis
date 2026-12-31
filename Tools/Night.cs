// Static layered contours, computed once during artwork generation.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
class Night {
    static double Sat(double t){return Math.Max(0,Math.Min(1,t));}
    static byte Byte(double t){return (byte)Math.Max(0,Math.Min(255,t));}
    static double Glow(double x,double y,double width,double height){
        double u=x/width,v=y/height;
        return Math.Exp(-u*u-v*v);
    }
    static void Render(int width,string output){
        int height=width*9/16;
        byte[] pixels=new byte[width*height*4];
        Parallel.For(0,height,row=>{
            double y=row/(double)height;
            double[] lines={
                .26+.137*Math.Cos(5.78*y-1.11)-.52*y,
                .845-.815*y+.159*Math.Sin(6.34*y-1.64),
                1.15-.853*y-.094*Math.Sin(y*4+.41),
                1.366-.62*y-.094*Math.Sin(y*5+.62)
            };
            var rnd=new Random(4711+row);
            for(int col=0;col<width;col++){
                double x=col/(double)width;
                double n=Glow(x-.13,y-.36,.52,.57);
                double l=Glow(x-1.08,y-.65,.4,.7);
                double shine=0;double r=13+32*n+44*l,g=14+34*n+70*l,b=27+66*n+107*l;
                for(int j=0;j<lines.Length;j++){
                    double dx=x-lines[j];
                    double fill=Sat(.5-dx*width);
                    double bloom=Glow(dx,0,.002,1);
                    double edge=Glow(dx,0,.0007+1.0/width,1);
                    double rim=Glow(dx,0,.043,1);
                    double volume=Glow(dx+.095,y-.49+j*.025,.147,.74);
                    double a=.45+.55*Math.Pow(Math.Cos(4.5*y+1.83*j),2);
                    double shift=Glow(dx+.26,y-.95,.28,.4);
                    double lit=(j==0?.79:1)*(.27+.77*a)*volume;
                    double hue=Glow(dx,y-.34,.24,.22);
                    double rr=11+50*lit+19*rim+14*shift+10*hue;
                    double gg=12+51*lit+20*rim+18*shift+2*hue;
                    double bb=25+83*lit+37*rim+29*shift+13*hue;
                    double light=((j%2==0?1:.91)*edge*99+22*bloom)*a;
                    shine+=light;r=r*(1-fill)+rr*fill;
                    g=g*(1-fill)+gg*fill;
                    b=b*(1-fill)+bb*fill;
                    if(fill==1)break;
                }
                r+=shine*.83;g+=shine*.9;b+=shine*1.25;
                double noise=(rnd.NextDouble()+rnd.NextDouble()-1)*2.65;
                int k=(row*width+col)*4;
                pixels[k]=Byte(b+noise);pixels[k+1]=Byte(g+noise);pixels[k+2]=Byte(r+noise);pixels[k+3]=255;
            }
        });
        using(var pic=new Bitmap(width,height,PixelFormat.Format32bppArgb)){
            var surface=pic.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(pixels,0,surface.Scan0,pixels.Length);pic.UnlockBits(surface);
            pic.Save(output,ImageFormat.Png);
        }
    }
    static void Main(string[] args){Render(960,args[1]);Render(3840,args[0]);}
}
