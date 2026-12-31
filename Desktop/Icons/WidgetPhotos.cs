using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

internal sealed partial class WidgetBoard {
    const int AlbumLimit=24;
    static readonly string[] PhotoFormats={".jpg",".jpeg",".png",".bmp"};
    int photoIndex,photoPixels;
    string photoPath="";
    BitmapSource currentPhoto;
    DateTime photoDue;
    bool photoBusy;
    static List<string> CleanAlbum(IEnumerable<string> paths){
        var result=new List<string>();
        if(paths==null)return result;
        foreach(var p in paths){
            try{
                if(String.IsNullOrEmpty(p)||p.Length>512||p.Length<4||p[1]!=':'||p[2]!='\\'||p.IndexOf(':',2)!=-1||p.Any(Char.IsControl))continue;
                if(!PhotoFormats.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase))continue;
                string path=Path.GetFullPath(p);
                if(!result.Contains(path,StringComparer.OrdinalIgnoreCase))result.Add(path);
                if(result.Count>=AlbumLimit)break;
            }catch{}
        }
        return result;
    }
    static BitmapSource DecodePhoto(string path,int pixels){
        try{
            if(CleanAlbum(new[]{path}).Count!=1||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return null;
            // Do not hydrate cloud placeholders, resolve links or traverse network shares.
            for(string part=path;!String.IsNullOrEmpty(part);part=Path.GetDirectoryName(part)){
                var flags=File.GetAttributes(part);
                if((flags&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)return null;
            }
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(f.Length>32L*1024*1024||f.Length<16)return null;
                var header=BitmapFrame.Create(f,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                int w=header.PixelWidth,h=header.PixelHeight;
                if(w<1||h<1||(long)w*h>60000000)return null;
                int turn=1;
                try{
                    var meta=header.Metadata as BitmapMetadata;
                    if(meta!=null&&meta.ContainsQuery("/app1/ifd/{ushort=274}"))turn=Convert.ToInt32(meta.GetQuery("/app1/ifd/{ushort=274}"));
                }catch{}
                f.Position=0;
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                if(w>=h)bitmap.DecodePixelWidth=Math.Min(w,pixels);else bitmap.DecodePixelHeight=Math.Min(h,pixels);
                bitmap.Rotation=turn==6||turn==5?Rotation.Rotate90:turn==8||turn==7?Rotation.Rotate270:turn==3||turn==4?Rotation.Rotate180:Rotation.Rotate0;
                bitmap.StreamSource=f;bitmap.EndInit();bitmap.Freeze();
                if(turn==2||turn==4||turn==5||turn==7){
                    var mirror=new TransformedBitmap(bitmap,new ScaleTransform(turn==2||turn==5?-1:1,turn==4||turn==7?-1:1));
                    mirror.Freeze();return mirror;
                }
                return bitmap;
            }
        }catch{return null;}
    }
    bool HasPhoto{get{return HasCards&&tiles.ContainsKey("photos")&&settings.Album.Count>0;}}
    bool Slides{get{return HasPhoto&&settings.Album.Count>1&&settings.Slides;}}
    void PrimeSlide(){
        photoDue=Slides?DateTime.UtcNow.AddMinutes(5):DateTime.MinValue;
    }
    void StepPhoto(int change){
        if(!HasPhoto||Dragging)return;
        int n=settings.Album.Count;
        photoIndex=(photoIndex+change+n)%n;
        PrimeSlide();
        SyncPhoto();
    }
    void ClearPhoto(){
        currentPhoto=null;photoPixels=0;photoPath="";photoDue=DateTime.MinValue;
    }
    async void SyncPhoto(){
        if(disposed||(test&&!photoTest))return;
        if(!HasPhoto){
            bool clear=currentPhoto!=null;
            ClearPhoto();
            if(clear)Paint("photos");
            return;
        }
        if(Slides&&photoDue==DateTime.MinValue)PrimeSlide();
        if(photoBusy)return;
        photoBusy=true;
        try{
            // A single decoder follows the most recent request, even with rapid wheel input.
            while(HasPhoto&&!disposed){
                photoIndex=Math.Min(settings.Album.Count-1,photoIndex);
                var tile=tiles["photos"];
                double target=Math.Max(tile.Width,tile.Height)*1.6;
                int pixels=target<=512?512:target<=1024?1024:1600;
                string path=settings.Album[photoIndex];
                if(photoPath==path&&photoPixels==pixels)break;
                var frame=await Task.Run(()=>DecodePhoto(path,pixels));
                if(disposed||!HasPhoto)return;
                if(photoIndex>=settings.Album.Count||path!=settings.Album[photoIndex])continue;
                bool fade=photoPath!=path&&frame!=null&&Motion&&!Dragging;
                photoPath=path;currentPhoto=frame;photoPixels=pixels;Paint("photos");
                if(fade&&hosts["photos"].Children.Count>0)
                    hosts["photos"].Children[0].BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,TimeSpan.FromMilliseconds(190)){FillBehavior=FillBehavior.Stop});
            }
        }finally{photoBusy=false;}
    }
    void PhotoFace(Canvas c,double w,double h,double scale){
        int count=settings.Album.Count;
        if(count==0||currentPhoto==null){
            double x=(w-44)*.5,cy=h*.5-54;
            var mark=new Canvas{Width=44,Height=44};
            At(c,mark,x,cy);
            var petals=new[]{Red,Warm,Gold,Green,Blue,Accent,Solid("#FFAB79ED"),Solid("#FFFA6CA4")};
            for(int i=0;i<8;i++){
                var petal=new System.Windows.Shapes.Ellipse{Width=13,Height=22,Fill=petals[i],Opacity=.9,RenderTransform=new RotateTransform(i*45,6.5,22)};
                At(mark,petal,15.5,0);
            }
            At(c,Text(count==0?"Фото":photoPath==""?"Загрузка…":"Файл недоступен",14,Ink,w-8,true,true),4,cy+48);
            At(c,ActionButton(count>0&&photoPath!=""?"Заменить":"Выбрать фото","Выбрать фотографии",()=>Edit("photos"),124,32,GrayGlass,13),w*.5-62,cy+79);
        }else{
            At(c,new Border{CornerRadius=new CornerRadius(25/scale),Width=w,Height=h,IsHitTestVisible=false,
                Background=new ImageBrush(currentPhoto){Stretch=settings.FitPhoto?Stretch.Uniform:Stretch.UniformToFill}},0,0);
        }
        if(count>1){
            c.MouseWheel+=(s,e)=>{if(e.Delta!=0){StepPhoto(-Math.Sign(e.Delta));e.Handled=true;}};
            if(currentPhoto!=null){
                var shade=Solid("#91000000");
                double x=w*.5-51, y=h-44;
                At(c,new Border{Width=102,Height=30,CornerRadius=new CornerRadius(15),Background=shade},x,y);
                IconControl(c,"\uE76B","Предыдущее фото",()=>StepPhoto(-1),x+1,y+1,28,null,12);
                At(c,Text((photoIndex+1)+" / "+count,11,Ink,44,true,true),x+29,y+7);
                IconControl(c,"\uE76C","Следующее фото",()=>StepPhoto(1),x+73,y+1,28,null,12);
            }
        }
    }
    void TogglePhotoFit(){settings.FitPhoto=!settings.FitPhoto;Save();Paint("photos");}
    void ToggleSlides(){settings.Slides=!settings.Slides;Save();PrimeSlide();Tick(DateTime.UtcNow);}
    void OpenPhoto(){
        if(settings.Album.Count==0||currentPhoto==null)Edit("photos");
        else if(settings.Album.Count>1)StepPhoto(1);
        else TogglePhotoFit();
    }
}
