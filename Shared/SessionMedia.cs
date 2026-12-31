using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Storage.Streams;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

internal static class SessionMedia {
    internal static System.Threading.Tasks.Task<T> Observe<T>(Windows.Foundation.IAsyncOperation<T> operation){
        var source=new System.Threading.Tasks.TaskCompletionSource<T>();
        operation.Completed=(op,status)=>{
            try{source.TrySetResult(op.GetResults());}
            catch(Exception e){source.TrySetException(e);}
        };
        return source.Task;
    }

    // Only read the thumbnail exposed by the source. Never save the user's artwork.
    internal static async System.Threading.Tasks.Task<BitmapSource> LoadArtwork(
        GlobalSystemMediaTransportControlsSessionMediaProperties item,Func<bool> stale){
        try{
            if(item.Thumbnail==null)return null;
            using(var stream=await Observe<IRandomAccessStreamWithContentType>(item.Thumbnail.OpenReadAsync())){
                if(stale()||stream.Size<1||stream.Size>2500000)return null;
                using(var reader=new DataReader(stream.GetInputStreamAt(0))){
                    uint length=await Observe<uint>(reader.LoadAsync((uint)stream.Size));
                    if(stale()||length<1)return null;
                    var bytes=new byte[length];reader.ReadBytes(bytes);
                    return await System.Threading.Tasks.Task.Run<BitmapSource>(()=>{
                        using(var memory=new MemoryStream(bytes)){
                            var image=new BitmapImage();
                            image.BeginInit();image.DecodePixelWidth=224;image.CacheOption=BitmapCacheOption.OnLoad;
                            image.StreamSource=memory;image.EndInit();image.Freeze();
                            return image.PixelHeight<=800?image:null;
                        }
                    });
                }
            }
        }catch{return null;}
    }

    internal static async Task<bool> Send(Session player,int direction){
        if(player==null)return false;
        try{
            if(direction<0)return await Observe<bool>(player.TrySkipPreviousAsync());
            if(direction>0)return await Observe<bool>(player.TrySkipNextAsync());
            var state=player.GetPlaybackInfo();
            if(state.Controls.IsPlayPauseToggleEnabled)return await Observe<bool>(player.TryTogglePlayPauseAsync());
            if(state.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                return await Observe<bool>(player.TryPauseAsync());
            return await Observe<bool>(player.TryPlayAsync());
        }catch{return false;}
    }
}
