using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

internal sealed partial class WidgetBoard {
    // User-created only. Do not retain search or clipboard history.
    public sealed class Bookmark {
        public string App,Label,Value;
        public bool Valid(){
            if(!AppKey(App)||App=="activity"||App=="favorites"||App=="mixer"||String.IsNullOrWhiteSpace(Label)||Label.Length>42||
                String.IsNullOrWhiteSpace(Value)||Value.Length>LimitFor(App))return false;
            return App!="telegram"||ChatAddress(Value,false)!=null;
        }
    }
    static int LimitFor(string key){return key=="chatgpt"?4000:key=="telegram"?33:256;}
    static string CollectionName(string key){
        return key=="telegram"?"Закреплённые чаты":key=="chatgpt"?"Шаблоны запросов":"Сохранённые запросы";
    }
    void UseBookmark(Bookmark item){
        if(!item.Valid())return;
        if(item.App=="chatgpt"){QueryService(item.App,item.Value);return;}
        if(test)return;
        if(item.App=="telegram"){OpenLink(ChatAddress(item.Value,HasHandler("tg")));return;}
        OpenLink(SearchLink(item.App,item.Value));
    }
    bool ShowBookmarks(Canvas c,string key,double w,double h){
        var items=settings.Bookmarks.Where(i=>i.App==key).ToList();
        if(items.Count==0)return false;
        int rows=Math.Max(1,(int)((h-108)/36));
        int cols=Math.Min(items.Count,Math.Max(1,(int)((w-25)/121)));
        double width=(w-25)/cols;
        for(int i=0;i<Math.Min(cols*rows,items.Count);i++){
            var item=items[i];
            var button=At(c,ActionButton(item.Label,item.Label,()=>UseBookmark(item),width-7,30,GrayGlass,13),
                16+(i%cols)*width,56+(i/cols)*36);
            ((TextBlock)button.Content).Width=width-24;
            button.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;BookmarkEditor(key,item);};
        }
        return true;
    }
    void Bookmarks(string key){
        Canvas c;var win=Popup(key,CollectionName(key),417,out c);
        var items=settings.Bookmarks.Where(i=>i.App==key).ToList();
        bool gpt=key=="chatgpt";
        string info=gpt?"Выберите шаблон, чтобы отредактировать и вставить запрос в ChatGPT.":key=="telegram"?
            "Закрепите чат по @имени. Контакты из Telegram не считываются.":"Нажмите сохранённый запрос для поиска в "+Names[key]+".";
        var hint=At(c,Text(info,13,Sub,350),20,56);hint.TextWrapping=TextWrapping.Wrap;
        for(int i=0;i<items.Count;i++){
            Bookmark item=items[i];double y=107+39*i;
            var open=At(c,ActionButton(item.Label,item.Label,()=>{win.Close();UseBookmark(item);},304,33,GrayGlass,14),20,y);
            ((TextBlock)open.Content).Width=271;
            IconControl(c,"\uE70F","Изменить "+item.Label,()=>{win.Close();BookmarkEditor(key,item);},337,y,33,GrayGlass,14);
        }
        if(items.Count==0){
            AppBadge(c,key,170,155,52);
            At(c,Text(gpt?"Добавьте собственный шаблон":key=="telegram"?"Добавьте первый чат":"Добавьте первый запрос",15,Ink,350,true,true),21,227);
        }
        At(c,Text(items.Count+" из 6   ·   "+Names[key],13,Sub,205),21,368);
        var add=At(c,ActionButton("Добавить","Добавить",()=>{win.Close();BookmarkEditor(key,null);},137,34,Solid("#FF197EED"),14),234,359);
        if(items.Count==6){add.IsEnabled=false;add.Opacity=.4;}
        ShowEditor(win,add);
    }
    void BookmarkEditor(string key,Bookmark prior){
        Canvas c;
        bool gpt=key=="chatgpt",tg=key=="telegram";
        double h=gpt?422:337;
        var win=Popup(key,Names[key]+(prior==null?"  ·  Добавить":"  ·  Изменить"),h,out c);
        At(c,Text("Название на виджете",13,Sub,340),21,59);
        var label=At(c,Field(prior==null?"":prior.Label,42,350),20,82);
        At(c,Text(tg?"@имя чата или канала":gpt?"Текст шаблона":"Что найти",13,Sub,348),21,132);
        var value=At(c,Field(prior==null?"":prior.Value,LimitFor(key),350),20,154);
        if(gpt){
            value.TextWrapping=TextWrapping.Wrap;value.AcceptsReturn=true;value.Height=121;
            value.VerticalContentAlignment=VerticalAlignment.Top;value.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        }
        var hint=At(c,Text("Хранится на этом компьютере. На рабочем столе видно только название.",13,Sub,347),21,h-129);
        hint.TextWrapping=TextWrapping.Wrap;
        if(prior!=null){
            Button remove=null;bool confirm=false;
            remove=At(c,ActionButton("Удалить","Удалить",()=>{
                if(!confirm){confirm=true;((TextBlock)remove.Content).Text="Точно удалить?";return;}
                settings.Bookmarks.Remove(prior);Save();win.Close();Paint(key);
            },119,33,Solid("#78483138"),13),20,h-58);
        }
        Action save=()=>{
            var item=new Bookmark{App=key,Label=label.Text.Trim(),Value=value.Text.Trim()};
            if(!item.Valid()){
                hint.Foreground=Red;
                hint.Text=item.Label==""?"Введите название.":tg?"Проверьте @имя. Номера и ссылки не подходят.":"Добавьте текст запроса.";
                return;
            }
            if(prior!=null)settings.Bookmarks[settings.Bookmarks.IndexOf(prior)]=item;
            else if(settings.Bookmarks.Count(x=>x.App==key)<6)settings.Bookmarks.Add(item);
            else return;
            Save();win.Close();Paint(key);
        };
        At(c,ActionButton("Отменить","Отменить",win.Close,99,33,Fog,13),148,h-58);
        At(c,ActionButton("Сохранить","Сохранить",save,114,33,Solid("#FF197EED"),13),256,h-58);
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&(!gpt||Keyboard.Modifiers==ModifierKeys.Control)){e.Handled=true;save();}};
        ShowEditor(win,label);
    }
}
