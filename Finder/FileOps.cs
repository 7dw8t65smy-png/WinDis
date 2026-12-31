using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Microsoft.VisualBasic.FileIO;

namespace WinDis.Finder
{
    /// <summary>
    /// User-initiated Explorer-style file operations. Never deletes/replaces silently,
    /// never follows a reparse point, and preflights the entire selection before work.
    /// Execute on STA if showUi=true for native Windows progress/cancel/confirmation.
    /// </summary>
    public static class FileOps
    {
        public sealed class Result
        {
            public bool Succeeded { get; internal set; }
            public bool Cancelled { get; internal set; }
            public string Message { get; internal set; }
            public int CompletedCount { get; internal set; }
            public int TotalCount { get; internal set; }
            public string FailedSource { get; internal set; }
        }
        sealed class Job
        {
            public string Source, Target, SourceIdentity;
            public bool IsDirectory;
        }
        sealed class Plan
        {
            public string Destination, DestinationIdentity;
            public List<Job> Jobs = new List<Job>();
        }
        static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder path,uint size,uint flags);
        static string Identity(string path)
        {
            // Access 0: metadata handle only; no reading or writing user contents.
            // Final normalized name resolves ordinary short-name/drive aliases.
            using(var h=CreateFile(path,0,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero))
            {
                if(h.IsInvalid)throw new IOException("Не удалось безопасно определить реальный путь: "+path);
                var b=new StringBuilder(512);uint n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);
                if(n>=b.Capacity){b=new StringBuilder((int)n+1);n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);}
                if(n==0||n>=b.Capacity)throw new IOException("Не удалось безопасно определить реальный путь: "+path);
                string x=b.ToString();
                if(x.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))x=@"\\"+x.Substring(8);
                else if(x.StartsWith(@"\\?\",StringComparison.OrdinalIgnoreCase))x=x.Substring(4);
                return x.TrimEnd('\\');
            }
        }

        static string Canonical(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Пустой путь.");
            // Reject Win32 device paths, drive-relative paths, rooted-relative paths,
            // ADS and ambiguous Windows trailing dots/spaces. Normal UNC shares allowed.
            if (path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(@"\\.\", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Системные пути устройств не поддерживаются.");
            path = path.Replace('/', '\\');
            bool drive = path.Length >= 3 && Char.IsLetter(path[0]) && path[1]==':' && path[2]=='\\';
            bool unc = path.StartsWith(@"\\", StringComparison.Ordinal) &&
                path.Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries).Length >= 2;
            if(!drive&&!unc)throw new ArgumentException("Требуется полный путь к существующему файлу или папке.");
            if(path.IndexOf(':', drive ? 2 : 0)>=0)throw new ArgumentException("Альтернативные потоки данных не поддерживаются.");
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            if(String.IsNullOrEmpty(root))throw new ArgumentException("Некорректный корень пути.");
            string relative = full.Substring(root.Length);
            foreach(string piece in relative.Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries))
            {
                if(piece.EndsWith(".",StringComparison.Ordinal)||piece.EndsWith(" ",StringComparison.Ordinal)||
                   piece.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                    throw new ArgumentException("Некорректное имя файла или папки: "+piece);
            }
            return full.Length>root.Length?full.TrimEnd('\\'):full;
        }
        static bool Exists(string path)
        {
            // File.Exists and Directory.Exists both suppress some errors and also hide
            // broken links. Reading attributes makes existing reparse entries collisions.
            try { File.GetAttributes(path); return true; }
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
        }
        static FileAttributes CheckPath(string full, bool mustBeDirectory)
        {
            string at=full;
            FileAttributes first=File.GetAttributes(full);
            if(mustBeDirectory&&(first&FileAttributes.Directory)==0)
                throw new IOException("Место назначения не является папкой.");
            while(!String.IsNullOrEmpty(at))
            {
                var attrs=File.GetAttributes(at);
                if((attrs&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Ссылки, точки соединения и облачные заглушки не копируются автоматически: "+at);
                string parent=Path.GetDirectoryName(at);
                if(String.IsNullOrEmpty(parent)||PathComparer.Equals(parent,at))break;
                at=parent;
            }
            return first;
        }
        static bool IsInside(string child,string parent)
        {
            return child.StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        }
        static void ValidateTree(string source,CancellationToken cancel)
        {
            var pending=new Stack<string>();pending.Push(source);
            while(pending.Count>0)
            {
                cancel.ThrowIfCancellationRequested();
                string path=pending.Pop();
                var a=File.GetAttributes(path);
                if((a&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("В папке обнаружена ссылка или другая точка перенаправления: "+path);
                if((a&FileAttributes.Directory)!=0)
                    foreach(string child in Directory.EnumerateFileSystemEntries(path))pending.Push(child);
            }
        }
        static Plan Prepare(IEnumerable<string> sources,string destinationDirectory,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if(sources==null)throw new ArgumentException("Нет выбранных файлов.");
            var paths=sources.ToArray();
            if(paths.Length==0)throw new ArgumentException("Нет выбранных файлов.");
            var plan=new Plan{Destination=Canonical(destinationDirectory)};
            CheckPath(plan.Destination,true);plan.DestinationIdentity=Identity(plan.Destination);
            var unique=new HashSet<string>(PathComparer);
            var targets=new HashSet<string>(PathComparer);
            foreach(string path in paths)
            {
                cancel.ThrowIfCancellationRequested();
                string src=Canonical(path);

                bool dir=(CheckPath(src,false)&FileAttributes.Directory)!=0;string srcId=Identity(src);if(!unique.Add(srcId))throw new ArgumentException("Один объект выбран дважды: "+src);
                string leaf=Path.GetFileName(src);
                if(String.IsNullOrEmpty(leaf))throw new ArgumentException("Нельзя копировать или перемещать корень диска.");
                string dest=Canonical(Path.Combine(plan.Destination,leaf));
                string destId=plan.DestinationIdentity.TrimEnd('\\')+"\\"+leaf;if(PathComparer.Equals(srcId,destId))throw new IOException("Источник и назначение совпадают: "+leaf);
                if(dir&&(PathComparer.Equals(srcId,plan.DestinationIdentity)||IsInside(plan.DestinationIdentity,srcId)))
                    throw new IOException("Нельзя перенести папку в саму себя или её вложенную папку: "+leaf);
                if(!targets.Add(destId))throw new IOException("Несколько объектов имеют одинаковое имя в назначении: "+leaf);
                if(Exists(dest))throw new IOException("В папке назначения уже есть объект «"+leaf+"». Выбери другое место или переименуй объект; ничего не заменено.");
                plan.Jobs.Add(new Job{Source=src,Target=dest,IsDirectory=dir,SourceIdentity=srcId});
            }
            // Refuse a folder and one of its descendants in the same selection.
            foreach(Job x in plan.Jobs.Where(j=>j.IsDirectory))
                foreach(Job y in plan.Jobs)
                    if(!PathComparer.Equals(x.SourceIdentity,y.SourceIdentity)&&IsInside(y.SourceIdentity,x.SourceIdentity))
                        throw new IOException("Выбраны одновременно папка и вложенный объект: "+x.Source);
            foreach(Job x in plan.Jobs.Where(j=>j.IsDirectory))ValidateTree(x.Source,cancel);
            return plan;
        }
        static Result Fail(string message,int total,int done,bool cancelled,string failed)
        {
            return new Result{Succeeded=false,Cancelled=cancelled,Message=message,TotalCount=total,CompletedCount=done,FailedSource=failed};
        }
        // Use the Windows Shell, with a veto if a provider requests a permanent deletion.
        // The vtable slots we don't call are kept in shobjidl_core.h order.
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IProgress sink,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(); void SetProgressDialog(); void SetProperties();
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(); void ApplyPropertiesToItems();
            void RenameItem(); void RenameItems(); void MoveItem(); void MoveItems();
            void CopyItem(); void CopyItems();
            void DeleteItem(IntPtr shellItem,IntPtr sink);
            void DeleteItems(); void NewItem();
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IProgress
        {
            void StartOperations(); void FinishOperations(int hr);
            void PreRenameItem(uint flags,IntPtr item,IntPtr name);
            void PostRenameItem(uint flags,IntPtr item,IntPtr name,int hr,IntPtr result);
            void PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            void PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int hr,IntPtr result);
            void PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            void PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int hr,IntPtr result);
            [PreserveSig] int PreDeleteItem(uint flags,IntPtr item);
            void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr result);
            void PreNewItem(uint flags,IntPtr folder,IntPtr name);
            void PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attrs,int hr,IntPtr result);
            void UpdateProgress(uint total,uint completed);
            void ResetTimer(); void PauseTimer(); void ResumeTimer();
        }
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class RecycleGuard:IProgress
        {
            public bool Blocked;
            public int Completed, Error;
            public void StartOperations(){} public void FinishOperations(int hr){if(hr<0)Error=hr;}
            public void PreRenameItem(uint f,IntPtr i,IntPtr n){}
            public void PostRenameItem(uint f,IntPtr i,IntPtr n,int hr,IntPtr r){}
            public void PreMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n){}
            public void PostMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n,int hr,IntPtr r){}
            public void PreCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n){}
            public void PostCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n,int hr,IntPtr r){}
            public int PreDeleteItem(uint flags,IntPtr item)
            {
                const uint TSF_DELETE_RECYCLE_IF_POSSIBLE=0x80;
                if((flags&TSF_DELETE_RECYCLE_IF_POSSIBLE)!=0)return 0;
                Blocked=true;
                return unchecked((int)0x800704C7); // ERROR_CANCELLED
            }
            public void PostDeleteItem(uint f,IntPtr i,int hr,IntPtr r)
            {
                if(hr<0)Error=hr;
                else if(r!=IntPtr.Zero)Completed++;
            }
            public void PreNewItem(uint f,IntPtr d,IntPtr n){}
            public void PostNewItem(uint f,IntPtr d,IntPtr n,IntPtr t,uint a,int hr,IntPtr r){}
            public void UpdateProgress(uint n,uint m){}
            public void ResetTimer(){} public void PauseTimer(){} public void ResumeTimer(){}
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);

        internal static Result Recycle(string directory,string[] paths,IntPtr owner)
        {
            var guard=new RecycleGuard();
            int total=paths.Length;
            IFileOperation shell=null;
            uint cookie=0;
            const string unavailable="Перемещение в корзину недоступно. Удаление без корзины отменено.";
            try
            {
                if(total==0)throw new IOException("Сначала выберите файлы или папки.");
                string folder=Canonical(directory);
                if(folder.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(folder)).DriveType!=DriveType.Fixed)
                    throw new IOException("Для этого расположения корзина недоступна.");
                CheckPath(folder,true);
                var originals=new HashSet<string>(PathComparer);
                foreach(string path in paths)
                {
                    string full=Canonical(path);
                    if(!PathComparer.Equals(path,full)||!PathComparer.Equals(Path.GetDirectoryName(full),folder)||!originals.Add(full))
                        throw new IOException("Выберите объекты в текущей папке.");
                    var attrs=File.GetAttributes(full);
                    if((attrs&(FileAttributes.System|FileAttributes.ReparsePoint))!=0)
                        throw new IOException("Системный объект или ссылка. Перемещение отменено: "+Path.GetFileName(full));
                }
                shell=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
                const uint FOFX_RECYCLEONDELETE=0x80000,FOFX_ADDUNDORECORD=0x20000000,FOF_WANTNUKEWARNING=0x4000,FOF_NOCONFIRMATION=0x10;
                shell.SetOperationFlags(FOFX_RECYCLEONDELETE|FOFX_ADDUNDORECORD|FOF_WANTNUKEWARNING|FOF_NOCONFIRMATION);
                if(owner!=IntPtr.Zero)shell.SetOwnerWindow(owner);
                shell.Advise(guard,out cookie);
                Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                foreach(string path in paths)
                {
                    IntPtr item;
                    SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                    try{shell.DeleteItem(item,IntPtr.Zero);}
                    finally{Marshal.Release(item);}
                }
                shell.PerformOperations();
                bool aborted;
                shell.GetAnyOperationsAborted(out aborted);
                if(guard.Blocked)return Fail(unavailable,total,guard.Completed,false,null);
                if(guard.Error<0)Marshal.ThrowExceptionForHR(guard.Error);
                if(aborted||guard.Completed!=total)
                    return Fail("Перемещено в корзину: "+guard.Completed+" из "+total+". Операция прервана.",total,guard.Completed,aborted,null);
                return new Result{Succeeded=true,Message="Перемещено в корзину: "+total,CompletedCount=total,TotalCount=total};
            }
            catch(Exception e)
            {
                return Fail(guard.Blocked?unavailable:e.Message,total,guard.Completed,false,null);
            }
            finally
            {
                if(shell!=null)
                {
                    if(cookie!=0)try{shell.Unadvise(cookie);}catch(COMException){}
                    Marshal.ReleaseComObject(shell);
                }
            }
        }
        public static Result Validate(IEnumerable<string> sources,string destinationDirectory,bool move)
        {
            string[] list;
            try { list=sources==null?new string[0]:sources.ToArray(); }
            catch(Exception e){return Fail(e.Message,0,0,false,null);}
            try
            {
                var p=Prepare(list,destinationDirectory,CancellationToken.None);
                return new Result{Succeeded=true,Message="Проверено: операция не заменяет существующие объекты.",TotalCount=p.Jobs.Count};
            }
            catch(Exception e){return Fail(e.Message,list.Length,0,false,null);}
        }
        public static Result Execute(IEnumerable<string> sources,string destinationDirectory,bool move)
        {
            return Execute(sources,destinationDirectory,move,true,CancellationToken.None);
        }
        public static Result Execute(IEnumerable<string> sources,string destinationDirectory,bool move,bool showUi,CancellationToken cancel)
        {
            string[] list;
            try { list=sources==null?new string[0]:sources.ToArray(); }
            catch(Exception e){return Fail(e.Message,0,0,false,null);}
            Plan p;
            try { p=Prepare(list,destinationDirectory,cancel); }
            catch(OperationCanceledException){return Fail("Операция отменена до изменения файлов.",list.Length,0,true,null);}
            catch(Exception e){return Fail(e.Message,list.Length,0,false,null);}
            int done=0;
            foreach(Job j in p.Jobs)
            {
                try
                {
                    cancel.ThrowIfCancellationRequested();
                    // Recheck existence and ancestor safety immediately before each shell request.
                    CheckPath(p.Destination,true);CheckPath(j.Source,false);if(!PathComparer.Equals(Identity(p.Destination),p.DestinationIdentity)||!PathComparer.Equals(Identity(j.Source),j.SourceIdentity))throw new IOException("Путь изменился после проверки; операция остановлена.");
                    if(Exists(j.Target))throw new IOException("Место назначения занято: "+Path.GetFileName(j.Target)+". Замены не было.");
                    if(j.IsDirectory)
                    {
                        if(showUi)
                        {
                            if(move)FileSystem.MoveDirectory(j.Source,j.Target,UIOption.AllDialogs,UICancelOption.ThrowException);
                            else FileSystem.CopyDirectory(j.Source,j.Target,UIOption.AllDialogs,UICancelOption.ThrowException);
                        }
                        else
                        {
                            if(move)FileSystem.MoveDirectory(j.Source,j.Target,false);
                            else FileSystem.CopyDirectory(j.Source,j.Target,false);
                        }
                    }
                    else
                    {
                        if(showUi)
                        {
                            if(move)FileSystem.MoveFile(j.Source,j.Target,UIOption.AllDialogs,UICancelOption.ThrowException);
                            else FileSystem.CopyFile(j.Source,j.Target,UIOption.AllDialogs,UICancelOption.ThrowException);
                        }
                        else
                        {
                            if(move)FileSystem.MoveFile(j.Source,j.Target,false);
                            else FileSystem.CopyFile(j.Source,j.Target,false);
                        }
                    }
                    // Windows handles cross-volume transfers. A shell cancellation can leave
                    // partial directory work; never automatically remove or undo those files.
                    if(!Exists(j.Target)||move&&Exists(j.Source)||!move&&!Exists(j.Source))
                        throw new IOException("Windows не подтвердила ожидаемое итоговое расположение объекта.");
                    done++;
                }
                catch(OperationCanceledException)
                {
                    return Fail("Операция отменена. Полностью завершено: "+done+" из "+p.Jobs.Count+". Текущий объект мог быть частично обработан Windows; проверь обе папки.",p.Jobs.Count,done,true,j.Source);
                }
                catch(Exception e)
                {
                    return Fail(e.Message+"\nПолностью завершено: "+done+" из "+p.Jobs.Count+". Проверь обе папки; автоматический откат не выполнялся.",p.Jobs.Count,done,false,j.Source);
                }
            }
            return new Result{Succeeded=true,Message=(move?"Перемещено: ":"Скопировано: ")+done,CompletedCount=done,TotalCount=p.Jobs.Count};
        }
    }
}
