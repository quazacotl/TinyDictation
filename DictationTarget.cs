using System.Runtime.InteropServices;
using System.Windows.Automation;
using static Native;
using Handles = (nint window,nint focus);

partial class Dictation {
    [DllImport("user32.dll")] static extern int GetWindowLong(nint h,int index);
    [DllImport("user32.dll")] static extern bool IsChild(nint parent,nint child);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);

    enum FieldKind { Unknown, View, NativeEdit, Editor, Protected }
    sealed record Field(Handles Handles,int Pid,FieldKind Kind,string Id=""){
        public bool Writable=>Kind is FieldKind.NativeEdit or FieldKind.Editor;
        public bool Exists=>Pid!=0 && Native.Pid(Handles.window)==Pid &&
            IsWindowEnabled(Handles.window) && IsWindowVisible(Handles.window);
    }
    Task<Field>? startField,stopField;
    bool timedOut;

    static bool PlainEdit(string cls)=>cls.Equals("Edit",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase);
    static bool RichEdit(string cls)=>cls.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase)||
        cls.StartsWith("WindowsForms10.RichEdit",StringComparison.OrdinalIgnoreCase);

    static FieldKind NativeKind(Handles h,int pid){
        if(!IsChild(h.window,h.focus)||Native.Pid(h.focus)!=pid||
            !IsWindowVisible(h.focus)||!IsWindowEnabled(h.focus))return FieldKind.Unknown;
        int style=GetWindowLong(h.focus,-16);
        if((style&0x20)!=0)return FieldKind.Protected; // ES_PASSWORD
        return (style&0x800)!=0?FieldKind.View:FieldKind.NativeEdit; // ES_READONLY
    }

    static async Task<Field> CaptureAnchor(Handles h){
        string cls=FocusClass(h.focus);
        if(h.focus==0 || PlainEdit(cls) || RichEdit(cls))return await CaptureField(h);
        int pid=Native.Pid(h.window);
        using var watch=new FocusWatch(pid);
        // Пока фоновый поток получает RuntimeId, браузер уже мог сменить поле.
        // Подозрительный захват запрещает и вставку, и возврат в исходное окно.
        try{
            var stop=await CaptureField(h).WaitAsync(TimeSpan.FromMilliseconds(650));
            if(!watch.Changed && stop.Pid==pid){
                InputLog.Write($"capture {stop.Kind}");
                return stop;
            }
            InputLog.Write("capture focus-event");
        }catch(TimeoutException){InputLog.Write("capture timeout");}
        return new Field(h,pid,FieldKind.Unknown);
    }

    static Task<Field> CaptureField(Handles h){
        int pid=Native.Pid(h.window);
        var unknown=new Field(h,pid,FieldKind.Unknown);
        if(pid==0||Target()!=h)return Task.FromResult(unknown);
        if(h.focus==0)return Task.FromResult(unknown with {Kind=FieldKind.View});
        string cls=FocusClass(h.focus);
        if(PlainEdit(cls)||RichEdit(cls))
            return Task.FromResult(unknown with {Kind=NativeKind(h,pid),Id=cls});
        // У веб-редакторов одно окно может обслуживать несколько разных полей.
        // UI Automation работает вне потока панели и не задерживает запуск микрофона.
        bool caret=HasCaret(h.focus);
        return Task.Run(()=>{
            try{
                return ReadEditor("capture",()=>{
                    if(Target()!=h)return unknown;
                    var element=AutomationElement.FocusedElement;
                    if(element==null || element.Current.ProcessId!=pid || !element.Current.HasKeyboardFocus)return unknown;
                    if(element.Current.IsPassword)return unknown with {Kind=FieldKind.Protected};
                    if(element.Current.IsOffscreen || !element.Current.IsEnabled)throw new EditorUnavailableException();
                    var kind=Inspect(element,caret);
                    var id=string.Join(".",element.GetRuntimeId());
                    if(id.Length==0 || !element.Current.HasKeyboardFocus)return unknown;
                    if(element.Current.IsPassword)return unknown with {Kind=FieldKind.Protected};
                    return Target()==h?new Field(h,pid,kind,id):unknown;
                });
            }catch(Exception e) when(e is EditorUnavailableException or UnauthorizedAccessException or NotSupportedException){
                InputLog.Write("capture failed",e);
                return unknown;
            }
        });
    }

    static FieldKind Inspect(AutomationElement element,bool caret){
        if(element.Current.IsPassword)return FieldKind.Protected;
        if(!element.Current.IsEnabled)return FieldKind.View;
        var type=element.Current.ControlType;
        // Chromium без role="textbox" показывает contenteditable как группу.
        if(type==ControlType.Group && element.Current.FrameworkId=="Chrome" &&
            element.TryGetCurrentPattern(TextPattern.Pattern,out var groupText) &&
            ((TextPattern)groupText).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool locked)
            return locked?FieldKind.View:FieldKind.Editor;
        if(type==ControlType.Edit||type==ControlType.Document||type==ControlType.ComboBox){
            if(element.TryGetCurrentPattern(ValuePattern.Pattern,out var value))
                return ((ValuePattern)value).Current.IsReadOnly?FieldKind.View:FieldKind.Editor;
            if(element.TryGetCurrentPattern(TextPattern.Pattern,out var text) &&
                ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool readOnly)
                return readOnly?FieldKind.View:FieldKind.Editor;
            if(type==ControlType.Edit)return FieldKind.Editor;
        }
        return caret?FieldKind.Editor:FieldKind.View;
    }

    async Task VerifyField(Field expected){
        if(!expected.Exists || Target()!=expected.Handles ||
            await CaptureField(expected.Handles).WaitAsync(TimeSpan.FromMilliseconds(650))!=expected ||
            cancelled || Down(27) || Target()!=expected.Handles){
            InputLog.Write("paste verification-failed");
            throw new IOException("Поле ввода изменилось");
        }
    }

    async Task PasteDictation(string text){
        try{
            var stop=await stopField!.WaitAsync(TimeSpan.FromMilliseconds(650));
            InputLog.Write($"paste target={stop.Kind}");
            if(stop.Kind is FieldKind.Unknown or FieldKind.Protected)
                throw new IOException("Проверьте поле ввода");
            if(!timedOut && stop.Writable){
                await PasteOnce(text,stop);
                return;
            }
            var source=await startField!.WaitAsync(TimeSpan.FromMilliseconds(650));
            if(!source.Writable||!source.Exists||timedOut && stop!=source)
                throw new IOException("Исходное поле недоступно");
            if(timedOut){await PasteOnce(text,stop);return;}
            await VerifyField(stop);
            if(source.Kind==FieldKind.NativeEdit){
                var h=source.Handles;
                if(!source.Exists||FocusClass(h.focus)!=source.Id||NativeKind(h,source.Pid)!=FieldKind.NativeEdit)
                    throw new IOException("Исходное поле недоступно");
                ReplaceSelection(h.focus,text);
                return;
            }
            await PasteWithFocus(source,stop,text);
        }catch(TimeoutException){throw new IOException("Поле ввода не отвечает");}
    }

    async Task PasteWithFocus(Field source,Field stop,string text){
        // Активируем только исходное окно. Если в нём сменился редактор, ввод запрещён.
        if(source.Handles.window==stop.Handles.window||!source.Exists||
            !SetForegroundWindow(source.Handles.window))
            throw new IOException("Вернитесь в исходное поле");
        target=source.Handles;
        try{
            await Task.Delay(80);
            await PasteOnce(text,source);
        }finally{
            if(Target()==source.Handles && stop.Exists)SetForegroundWindow(stop.Handles.window);
        }
    }
}
