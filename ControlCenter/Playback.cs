using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Media.Control;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace WinDis.Controls {
 sealed partial class QuickWindow {
    Manager mediaManager;
    Session player;
    bool ended;
    int revision;
    Border artwork;
    TextBlock streamTitle,author;
    Button previousTrack,playPause,nextTrack;
    static TextBlock TrackLabel(int size,bool bold){
        var label=Ui.Text("",size,bold?Ui.Fore:Ui.Muted,bold);
        label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.Margin=new Thickness(5,0,1,0);return label;
    }
    void MediaPanel(Grid media){
        var block=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        artwork=new Border{CornerRadius=new CornerRadius(10),Width=37,Height=37,HorizontalAlignment=HorizontalAlignment.Left,
            Margin=new Thickness(5,0,0,5)};
        block.Children.Add(artwork);
        block.Children.Add(streamTitle=TrackLabel(13,true));
        block.Children.Add(author=TrackLabel(11,false));
        media.Children.Add(block);
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,4,0,0)};
        buttons.Children.Add(previousTrack=MediaButton(0xE892,0xB1,"Предыдущая композиция"));
        buttons.Children.Add(playPause=MediaButton(0xE768,0xB3,"Воспроизведение / пауза"));
        buttons.Children.Add(nextTrack=MediaButton(0xE893,0xB0,"Следующая композиция"));
        Grid.SetRow(buttons,1);media.Children.Add(buttons);
        DefaultTrack();
        if(MixerPane.Snapshot)return;
        Loaded+=delegate{ConnectPlayer();};
        Closed+=delegate{ReleasePlayer();};
    }
    void DefaultTrack(){
        streamTitle.Text="Воспроизведение";streamTitle.ToolTip=null;
        author.Visibility=Visibility.Collapsed;
        artwork.Child=Ui.Fluent(0xEC4F,21,Ui.Fore);
        artwork.Background=Liquid.Paint("#44EAEBF4","#2B9397A9","#16F6F8FF");
        Controls(false,true,true,true);
    }
    void Controls(bool running,bool toggle,bool back,bool next){
        playPause.Content=Ui.Fluent(running?0xE769:0xE768,19,Ui.Fore);
        playPause.IsEnabled=toggle;previousTrack.IsEnabled=back;nextTrack.IsEnabled=next;
        foreach(var b in new[]{previousTrack,playPause,nextTrack})b.Opacity=b.IsEnabled?1:.37;
    }
    async void ConnectPlayer(){
        try{
            var m=await SessionMedia.Observe<Manager>(Manager.RequestAsync());
            if(ended)return;
            mediaManager=m;m.CurrentSessionChanged+=SourceChanged;BindPlayer();
        }catch{}
    }
    void Unbind(){
        revision++;
        if(player!=null)try{
            player.MediaPropertiesChanged-=DetailsChanged;
            player.PlaybackInfoChanged-=TransportChanged;
        }catch{}
        player=null;
    }
    void ReleasePlayer(){
        ended=true;Unbind();
        if(mediaManager!=null)try{mediaManager.CurrentSessionChanged-=SourceChanged;}catch{}
        mediaManager=null;
    }
    void SourceChanged(Manager sender,CurrentSessionChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!ended)BindPlayer();}));
    }
    void DetailsChanged(Session sender,MediaPropertiesChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!ended&&player==sender)SetTrack();}));
    }
    void TransportChanged(Session sender,PlaybackInfoChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!ended&&player==sender)SetControls();}));
    }
    void BindPlayer(){
        Unbind();DefaultTrack();
        try{
            player=mediaManager.GetCurrentSession();if(player==null)return;
            player.MediaPropertiesChanged+=DetailsChanged;
            player.PlaybackInfoChanged+=TransportChanged;
            SetControls();SetTrack();
        }catch{Unbind();}
    }
    void SetControls(){
        try{
            var state=player.GetPlaybackInfo();var buttons=state.Controls;
            bool playing=state.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            Controls(playing,buttons.IsPlayPauseToggleEnabled||(playing?buttons.IsPauseEnabled:buttons.IsPlayEnabled),
                buttons.IsPreviousEnabled,buttons.IsNextEnabled);
        }catch{}
    }
    async void SetTrack(){
        int ticket=++revision;
        try{
            var track=await SessionMedia.Observe<GlobalSystemMediaTransportControlsSessionMediaProperties>(player.TryGetMediaPropertiesAsync());
            if(ended||ticket!=revision)return;
            DefaultTrack();SetControls();
            if(!String.IsNullOrWhiteSpace(track.Title)){
                streamTitle.Text=track.Title;
                streamTitle.ToolTip=String.IsNullOrWhiteSpace(track.Artist)?track.Title:track.Title+" · "+track.Artist;
            }
            author.Text=track.Artist??"";
            author.Visibility=author.Text==""?Visibility.Collapsed:Visibility.Visible;
            var image=await SessionMedia.LoadArtwork(track,()=>ended||ticket!=revision);
            if(image==null||ended||ticket!=revision)return;
            artwork.Child=null;artwork.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
        }catch{}
    }
    async void ControlPlayer(byte key){
        if(MixerPane.Snapshot||ended)return;
        if(player==null){MediaKey.Send(key);return;}
        var current=player;
        bool sent=await SessionMedia.Send(current,key==0xB1?-1:key==0xB0?1:0);
        if(ended||current!=player)return;
        SetControls();
        if(!sent)status.Text="Команда недоступна в плеере.";
    }
 }
}
