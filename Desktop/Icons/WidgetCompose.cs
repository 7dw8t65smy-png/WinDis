using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Entry=ApplicationWindows.Entry;
using Command=ApplicationWindows.Action;

internal sealed partial class WidgetBoard {
    static bool IsChatPackage(Entry window){
        if(window==null||window.Service!="chatgpt"||window.Exe!="chatgpt")return false;
        return EqualsId(window.Id,"OpenAI.Codex_2p2nqsd0c76g0!App")||EqualsId(window.Id,"OpenAI.ChatGPT_2p2nqsd0c76g0!App");
    }
    // Only the explicit Insert command uses UI Automation. Never synthesize keystrokes,
    // enumerate chat text, replace a non-empty draft, or invoke a Send control.
    static bool InsertDraft(Entry window,string text,CancellationToken cancel){
        if(!IsChatPackage(window)||!ApplicationWindows.Valid(window)||cancel.IsCancellationRequested)return false;
        return InsertIntoComposer(window.Handle,text,cancel,()=>ApplicationWindows.Valid(window));
    }
    // Window captions determine whether to offer the command. A write requires
    // the browser's own top-level document URL, never a title or a link.
    static bool ChatOrigin(string address){
        Uri url;
        return Uri.TryCreate(address,UriKind.Absolute,out url)&&url.Scheme==Uri.UriSchemeHttps&&
            url.IsDefaultPort&&url.UserInfo.Length==0&&String.Equals(url.Host,"chatgpt.com",StringComparison.OrdinalIgnoreCase);
    }
    static bool ChromePage(Entry page){
        return page!=null&&page.Site=="chatgpt"&&(page.Browser=="chrome"||page.Browser=="msedge"||page.Browser=="brave");
    }
    static bool TrustedDocument(AutomationElement doc){
        object pattern;
        if(doc==null||doc.Current.IsOffscreen||doc.Current.AutomationId!="RootWebArea"||
           !doc.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)||!ChatOrigin(((ValuePattern)pattern).Current.Value))return false;
        // A chatgpt.com frame inside an unrelated page is not a trusted target.
        var parent=TreeWalker.ControlViewWalker.GetParent(doc);
        for(int i=0;i<36&&parent!=null;i++,parent=TreeWalker.ControlViewWalker.GetParent(parent)){
            if(parent.Current.ControlType==ControlType.Document)return false;
            if(parent.Current.ControlType==ControlType.Window)return true;
        }
        return false;
    }
    static bool InsertWebDraft(Entry page,string text,CancellationToken cancel){
        try{
            if(!ChromePage(page)||cancel.IsCancellationRequested||!ApplicationWindows.StillOnSite(page))return false;
            var browser=AutomationElement.FromHandle(page.Handle);
            var docs=browser.FindAll(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
                new PropertyCondition(AutomationElement.AutomationIdProperty,"RootWebArea"),
                new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
            if(docs.Count!=1||!TrustedDocument(docs[0]))return false;
            var doc=docs[0];
            return FillComposer(doc,text,cancel,()=>ApplicationWindows.StillOnSite(page)&&TrustedDocument(doc),true);
        }catch{return false;}
    }
    static bool InsertIntoComposer(IntPtr handle,string text,CancellationToken cancel,Func<bool> valid){
        try{
            if(handle==IntPtr.Zero||String.IsNullOrWhiteSpace(text)||cancel.IsCancellationRequested||!valid())return false;
            return FillComposer(AutomationElement.FromHandle(handle),text,cancel,valid,false);
        }catch{return false;}
    }
    static bool FillComposer(AutomationElement app,string text,CancellationToken cancel,Func<bool> valid,bool web){
        try{
            if(String.IsNullOrWhiteSpace(text)||cancel.IsCancellationRequested||!valid())return false;
            var field=app.FindAll(TreeScope.Descendants,new OrCondition(
                new PropertyCondition(AutomationElement.AutomationIdProperty,"prompt-textarea"),
                new PropertyCondition(AutomationElement.AutomationIdProperty,"mobile-composer-prompt")));
            if(field.Count!=1||cancel.IsCancellationRequested)return false;
            var item=field[0];
            if(!item.Current.IsEnabled||item.Current.IsPassword||item.Current.IsOffscreen)return false;
            if(web){
                var p=TreeWalker.ControlViewWalker.GetParent(item);
                for(int i=0;i<32&&p!=null&&p.Current.ControlType!=ControlType.Document;i++)p=TreeWalker.ControlViewWalker.GetParent(p);
                if(p==null||!Automation.Compare(p,app))return false;
            }
            object pattern;
            if(!item.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))return false;
            var value=(ValuePattern)pattern;
            if(value.Current.IsReadOnly||!valid()||!String.IsNullOrEmpty(value.Current.Value)||cancel.IsCancellationRequested)return false;
            value.SetValue(text);
            // Chromium acknowledges SetValue before its accessibility tree is updated.
            // Re-read briefly on the worker, never repeat the write or block the UI.
            string expected=text.Replace("\r\n","\n");
            for(int i=0;i<6&&!cancel.IsCancellationRequested;i++){
                if(i!=0&&(cancel.WaitHandle.WaitOne(22*i)||!valid()))return false;
                string result=value.Current.Value;
                if(!String.IsNullOrEmpty(result))return result.Replace("\r\n","\n")==expected;
            }
            return false;
        }catch{return false;}
    }
    static string DraftAddress(string name,string draft){
        string link=ChatAddress(name,true);
        if(link==null||draft==null||draft.Length>1000)return null;
        return draft==""?link:link+"&text="+Uri.EscapeDataString(draft.StartsWith("@")?" "+draft:draft);
    }
    static bool PutOnClipboard(string text,TextBlock status){
        try{Clipboard.SetText(text);return true;}
        catch{status.Text="Не удалось скопировать. Повторите ещё раз.";status.Foreground=Red;return false;}
    }
    void Compose(string key,string template){
        bool tg=key=="telegram",native=tg&&!test&&HasHandler("tg");
        var chat=LiveService("chatgpt");
        var page=tg?null:BrowserPage("chatgpt");
        bool desktop=!tg&&IsChatPackage(chat),web=ChromePage(page),canInsert=desktop||web;
        double h=tg?375:canInsert?355:307;
        Canvas c;var win=Popup(key,tg?"Telegram · Черновик":"Запрос для ChatGPT",h,out c);
        TextBox target=null;
        if(tg){
            target=At(c,Field(template,33,351),20,56);
            var hint=At(c,Text("@имя пользователя или чата",13,Sub,315),31,63);
            hint.IsHitTestVisible=false;
            target.TextChanged+=delegate{hint.Visibility=target.Text.Length>0?Visibility.Hidden:Visibility.Visible;};
            hint.Visibility=target.Text.Length>0?Visibility.Hidden:Visibility.Visible;
        }
        int y=tg?102:56;
        var body=At(c,Field(tg?"":template,tg?1000:LimitFor(key),351),20,y);
        body.TextWrapping=TextWrapping.Wrap;body.AcceptsReturn=true;body.Height=119;
        body.VerticalContentAlignment=VerticalAlignment.Top;body.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var placeholder=At(c,Text(tg?"Текст сообщения, если нужен":"Введите запрос",13,Sub,320),31,y+8);
        placeholder.IsHitTestVisible=false;
        placeholder.Visibility=body.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        string help=tg?(native?"Текст откроется в Telegram как черновик, если чат разрешает писать. Отправьте его самостоятельно.":"Если добавить текст, он скопируется. В открытом чате вставьте его через Ctrl + V."):
            web?"Покажите вкладку chatgpt.com. Вставка доступна только в пустое поле. Отправьте запрос сами.":
            canInsert?"Вставка доступна только в пустое поле приложения. Проверьте текст и отправьте его сами.":
            "Скопируйте запрос и вставьте в ChatGPT через Ctrl + V. Отправка остаётся за вами.";
        var status=At(c,Text(help,13,Sub,350),21,y+132);
        status.TextWrapping=TextWrapping.Wrap;
        var token=new CancellationTokenSource();
        win.Closed+=delegate{token.Cancel();token.Dispose();};
        bool busy=false;
        Action submit=()=>{
            if(busy)return;
            string q=body.Text.Trim();
            if(tg){
                string url=native?DraftAddress(target.Text,q):ChatAddress(target.Text,false);
                if(url==null){status.Text="Укажите @имя без пробелов, номера или ссылки.";status.Foreground=Red;return;}
                if(!test&&!native&&q!=""&&!PutOnClipboard(q,status))return;
                if(!test)try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
                    catch{status.Text="Telegram недоступен. Черновик остался в форме.";status.Foreground=Red;return;}
                win.Close();return;
            }
            if(q==""){body.Focus();return;}
            if(!test&&!PutOnClipboard(q,status))return;
            win.Close();OpenService(key);
        };
        At(c,ActionButton("Отменить","Отменить",win.Close,100,34,Fog,13),20,h-56);
        var proceed=At(c,ActionButton(tg?"Открыть чат":"Копировать и открыть","Продолжить",submit,238,34,canInsert?GrayGlass:Blue,13),133,h-56);
        body.TextChanged+=delegate{
            placeholder.Visibility=body.Text.Length>0?Visibility.Hidden:Visibility.Visible;
            if(tg)((TextBlock)proceed.Content).Text=String.IsNullOrWhiteSpace(body.Text)?"Открыть чат":native?"Открыть с черновиком":"Копировать и открыть чат";
        };
        if(canInsert){
            var targets=new System.Collections.Generic.List<Button>();
            Action<bool,string,double,double> addTarget=(useBrowser,label,x,width)=>{
                var insert=At(c,ActionButton(label,useBrowser?"Вставить в chatgpt.com без отправки":"Вставить без отправки",()=>{},width,34,web&&!useBrowser?Fog:Blue,14),x,h-99);
                targets.Add(insert);
                insert.Click+=async delegate{
                    if(test||busy)return;
                    if(String.IsNullOrWhiteSpace(body.Text)){body.Focus();return;}
                    string q=body.Text.Trim();
                    var ct=token.Token;
                    busy=true;body.IsReadOnly=true;proceed.IsEnabled=false;
                    foreach(var b in targets)b.IsEnabled=false;
                    status.Text="Проверяем поле ввода…";
                    using(var attempt=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                        var limit=attempt.Token;
                        var write=Task.Run(()=>useBrowser?InsertWebDraft(page,q,limit):InsertDraft(chat,q,limit));
                        bool ok=await Task.WhenAny(write,Task.Delay(3200,ct))==write&&write.Status==TaskStatus.RanToCompletion&&write.Result;
                        attempt.Cancel();
                        if(editor!=win||disposed)return;
                        if(ok){win.Close();DoWindow(useBrowser?page:chat,Command.Show);return;}
                        busy=false;body.IsReadOnly=false;proceed.IsEnabled=true;
                        foreach(var b in targets)b.IsEnabled=true;
                        status.Text=useBrowser?"Проверьте поле на chatgpt.com. Если текст не появился, скопируйте его и нажмите Ctrl + V.":
                            "Проверьте пустое поле в ChatGPT. Можно повторить вставку или скопировать запрос.";
                    }
                };
            };
            if(desktop)addTarget(false,web?"В приложение":"Вставить в ChatGPT",20,web?171:351);
            if(web)addTarget(true,desktop?"В браузер":"Вставить в chatgpt.com",desktop?200:20,desktop?171:351);
        }
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;submit();}};
        ShowEditor(win,tg&&template==""?target:body);
    }
    void ChatActions(Canvas c,double w,double h,string key,bool installed){
        bool gpt=key=="chatgpt";var active=LiveService(key);
        var page=gpt?BrowserPage(key):null;
        double bottom=h-48;
        if(active!=null||page!=null){
            At(c,new Border{Background=Green,Width=9,Height=9,CornerRadius=new CornerRadius(5),IsHitTestVisible=false},w-105,26);
            if(!ShowBookmarks(c,key,w,h)){
                At(c,Text(page!=null?(active==null?"Вкладка · ":"Приложение и ")+PlayerLabel(page.Exe):active.Unread>0?"Непрочитанных  "+active.Unread:active.Minimized?"Окно свёрнуто":"Приложение запущено",13,Ink,w-33),17,h*.49-12);
            }
            At(c,ActionButton(gpt?"Написать":"Черновик",gpt?"Подготовить текст":"Открыть чат",()=>QueryService(key),
                w-117,32,gpt?Solid("#FF187B67"):Solid("#FF157ECE"),13),16,bottom);
            if(active!=null)WindowActions(c,active,Names[key],w-82,bottom+1,false);
            else At(c,ActionButton("К вкладке","Показать вкладку ChatGPT",()=>OpenService(key),75,32,GrayGlass,12),w-91,bottom);
        }else{
            if(!ShowBookmarks(c,key,w,h)){
                var detail=At(c,Text(gpt?"Подготовьте запрос или выберите сохранённый шаблон.":"Начните черновик для пользователя или чата по @имени.",13,Sub,w-32),17,h*.51-22);
                detail.TextWrapping=TextWrapping.Wrap;detail.MaxHeight=41;
            }
            double bw=(w-42)*.5;
            At(c,ActionButton(gpt?"Написать":"Черновик",gpt?"Подготовить текст":"Открыть чат",()=>QueryService(key),bw,32,gpt?Solid("#FF187B67"):Solid("#FF157ECE"),13),16,bottom);
            At(c,ActionButton(installed?"Открыть":"Веб-версия","Открыть "+Names[key],()=>OpenService(key),bw,32,GrayGlass,13),26+bw,bottom);
        }
    }
}
