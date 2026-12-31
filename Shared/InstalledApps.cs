using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Shell.Application supplies classic shortcuts and packaged application IDs.
// Enumerate on demand. All COM objects are released on the creating thread.
internal static class InstalledApps {
    internal sealed class Target {
        internal string Name,Path;
    }
    static object Call(object owner,string name,BindingFlags method,params object[] args){
        return owner.GetType().InvokeMember(name,method,null,owner,args);
    }
    static void Release(object value){
        if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
    }
    internal static List<Target> Read(){
        var result=new List<Target>();
        object shell=null,folder=null,items=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder=Call(shell,"NameSpace",BindingFlags.InvokeMethod,"shell:AppsFolder");
            items=Call(folder,"Items",BindingFlags.InvokeMethod);
            int count=Convert.ToInt32(Call(items,"Count",BindingFlags.GetProperty));
            for(int i=0;i<count;i++){
                object item=null;
                try{
                    item=Call(items,"Item",BindingFlags.InvokeMethod,i);
                    string name=Call(item,"Name",BindingFlags.GetProperty) as string;
                    string path=Call(item,"Path",BindingFlags.GetProperty) as string;
                    if(!String.IsNullOrWhiteSpace(name)&&!String.IsNullOrWhiteSpace(path)&&path.IndexOfAny(new[]{'\r','\n','"'})<0)
                        result.Add(new Target{Name=name,Path=path});
                }catch{}finally{Release(item);}
            }
        }finally{Release(items);Release(folder);Release(shell);}
        return result;
    }
    internal static Task<List<Target>> ReadAsync(){
        var reply=new TaskCompletionSource<List<Target>>();
        var worker=new Thread(delegate(){
            try{reply.TrySetResult(Read());}catch(Exception e){reply.TrySetException(e);}
        });
        worker.SetApartmentState(ApartmentState.STA);worker.IsBackground=true;worker.Start();
        return reply.Task;
    }
}
