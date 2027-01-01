using static ClipboardNative;
using System.Runtime.InteropServices;
using System.Text;
using static Native;
partial class Dictation {
    [DllImport("kernel32.dll")] static extern nuint GlobalSize(nint handle);
    [DllImport("kernel32.dll")] static extern nint GlobalAlloc(uint flags,nuint size);
    [DllImport("kernel32.dll")] static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] static extern nint GlobalFree(nint handle);
    static void WriteFormat(uint format,byte[] data){
        nint h=GlobalAlloc(2,(nuint)data.Length);
        try{
            nint ptr=GlobalLock(h);
            if(ptr==0)throw new IOException("Недостаточно памяти для вставки");
            try{Marshal.Copy(data,0,ptr,data.Length);}finally{GlobalUnlock(h);}
            if(SetClipboardData(format,h)==0)throw new IOException("Не удалось записать в буфер");
            h=0;
        }finally{if(h!=0)GlobalFree(h);}
    }
    static bool Snapshot(List<(uint id,byte[] data)> saved){
        long total=0;
        for(uint id=EnumClipboardFormats(0);id!=0;id=EnumClipboardFormats(id)){
            if(id==2 && IsClipboardFormatAvailable(8))continue;
            if(id is 2 or 3 or 9 or 14 or 0x80 or >=0x200 and <=0x3ff)return false;
            nint h=GetClipboardData(id);
            nuint size=GlobalSize(h);
            if(size==0||size>32*1024*1024||(total+=(long)size)>64*1024*1024)return false;
            nint ptr=GlobalLock(h);
            if(ptr==0)return false;
            try{
                var copy=new byte[(int)size];Marshal.Copy(ptr,copy,0,copy.Length);saved.Add((id,copy));
            }finally{GlobalUnlock(h);}
        }
        return true;
    }
    static void Restore(List<(uint id,byte[] data)> saved){
        if(!EmptyClipboard())throw new IOException("Не удалось вернуть буфер обмена");
        foreach(var f in saved)WriteFormat(f.id,f.data);
    }
    async Task<bool> OpenAsync(uint? expected=null){
        for(int i=0;i<(expected.HasValue?54:18);i++){
            if(expected.HasValue && GetClipboardSequenceNumber()!=expected)return false;
            if(OpenClipboard(Handle))return true;
            await Task.Delay(20);
        }
        return false;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder buffer,int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint SendMessageTimeout(nint hwnd,uint msg,nint wp,string lp,uint flags,uint timeout,out nint result);
    static string FocusClass(nint hwnd){
        var name=new StringBuilder(128);
        GetClassName(hwnd,name,name.Capacity);
        return name.ToString();
    }
    static bool IsCodex(string name)=>name.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)||
        name.Equals("Codex",StringComparison.OrdinalIgnoreCase);
    static bool UseInsert(nint window,string cls){
        if(cls.Contains("RichEdit",StringComparison.OrdinalIgnoreCase))return true;
        using var process=System.Diagnostics.Process.GetProcessById(Native.Pid(window));
        return IsCodex(process.ProcessName);
    }
    static void ReplaceSelection(nint focus,string text){
        // EM_REPLACESEL вставляет строку в стандартное поле одной операцией с возможностью отмены.
        if(SendMessageTimeout(focus,0xC2,1,text,2,1000,out _)==0)
            throw new IOException("Поле не подтвердило вставку");
    }
    async Task PasteOnce(string text,Field? field=null){
        if(field!=null)await VerifyField(field);
        string cls=FocusClass(target.focus);
        if(PlainEdit(cls)){
            if(cancelled || Target()!=target)throw new IOException("Ввод отменён");
            ReplaceSelection(target.focus,text);
            return;
        }
        bool insert=UseInsert(target.window,cls);
        var saved=new List<(uint id,byte[] data)>();
        uint seq=0;
        bool fallback=!await OpenAsync();
        if(!fallback){
            try{
                fallback=!Snapshot(saved);
                if(!fallback){
                    if(!EmptyClipboard())throw new IOException("Буфер обмена занят");
                    try{
                        WriteFormat(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"),new byte[4]);
                        WriteFormat(13,Encoding.Unicode.GetBytes(text+"\0"));

                    }catch{Restore(saved);throw;}
                }
            }finally{CloseClipboard();}
        }
        if(!fallback){seq=GetClipboardSequenceNumber();if(GetClipboardOwner()!=Handle)throw new IOException("Буфер обмена изменился");}
        try{
            // Готовим пакет до последней проверки фокуса.
            var unicode=fallback?text.SelectMany(c=>new[]{new Input{type=1,ch=c,flags=4},
                new Input{type=1,ch=c,flags=6}}).ToArray():null;
            if(field!=null)await VerifyField(field);
            if(cancelled || Target()!=target || InlineDraft.Modified() || Down(27) || Down(32))
                throw new IOException("Ввод отменён");
            if(fallback){
                // Не трогаем буфер, если в нём формат, который нельзя безопасно восстановить.
                Send(unicode!);
                return;
            }
            if(GetClipboardSequenceNumber()!=seq)throw new IOException("Буфер обмена изменился");
            // В Codex и RichEdit избегаем перехваченного Ctrl+V. Insert — расширенная клавиша.
            ushort modifier=insert?(ushort)16:(ushort)17, key=insert?(ushort)45:(ushort)86;
            uint flags=insert?1u:0u;
            Send([new Input{type=1,key=modifier},new Input{type=1,key=key,flags=flags},
                new Input{type=1,key=key,flags=flags|2},new Input{type=1,key=modifier,flags=2}]);
            ShowWindow(Handle,0);hideAt=0;
            await Task.Delay(450);
        }finally{
            if(!fallback)await RestoreIfUnchanged(seq,saved);
        }
    }
    sealed class RestoreException():IOException("Проверьте буфер обмена");

    async Task RestoreIfUnchanged(uint seq,List<(uint id,byte[] data)> saved){
        if(!await OpenAsync(seq)){
            if(GetClipboardSequenceNumber()==seq)throw new RestoreException();
            return;
        }
        try{
            if(GetClipboardSequenceNumber()==seq)Restore(saved);
        }catch(IOException){throw new RestoreException();}
        finally{CloseClipboard();}
    }
}
