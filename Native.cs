using System.Runtime.InteropServices;

static class Native {
    // EVENT_OBJECT_FOCUS только в выбранном процессе на время запроса UIA.
    internal sealed class FocusWatch : IDisposable {
        delegate void Callback(nint hook,uint evt,nint window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint module,
            Callback callback,int process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
        readonly Callback callback;
        readonly nint hook;
        public bool Changed {get;private set;}
        public FocusWatch(int pid){
            callback=(_,_,_,_,_,_,_)=>Changed=true;
            if(pid!=0)hook=SetWinEventHook(0x8005,0x8005,0,callback,pid,0,0);
            Changed=hook==0;
        }
        public void Dispose(){
            if(hook!=0)UnhookWinEvent(hook);
            GC.KeepAlive(callback);
        }
    }

    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    internal static int Pid(nint h){GetWindowThreadProcessId(h,out int pid);return pid;}
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref Gui info);
    [StructLayout(LayoutKind.Sequential)] struct Gui {
        public int size,flags; public IntPtr active,focus,capture,menu,move,caret; public Rectangle rect;
    }
    public static (IntPtr window,IntPtr focus) Target(){
        Gui g=new(){size=Marshal.SizeOf<Gui>()};
        return GetGUIThreadInfo(0,ref g)?(g.active,g.focus):default;
    }
    public static bool HasCaret(nint focus){
        Gui g=new(){size=Marshal.SizeOf<Gui>()};
        return focus!=0 && GetGUIThreadInfo(0,ref g) && g.caret==focus;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)] public struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(10)] public ushort ch;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] inputs,int size);
    public static void Send(Input[] inputs){
        if(IntPtr.Size!=8 || SendInput((uint)inputs.Length,inputs,40)!=inputs.Length)
            throw new Exception("Программа не приняла ввод. Проверьте права окна.");
    }
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd,int cmd);
    public static bool Down(int key)=>GetAsyncKeyState(key)<0;
}
