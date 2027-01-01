using System.Windows.Automation;
using System.Windows.Automation.Text;

// В тестовой сборке нет системной отправки клавиш и регистрации сочетаний.
static class Native {
    public sealed class FocusWatch : IDisposable {
        public static FocusWatch? Active;
        public volatile bool Changed;
        public FocusWatch(int pid){Active=this;}
        public void Dispose()=>Active=null;
    }
    public static bool IsWindowEnabled(nint h)=>true;
    public static bool IsWindowVisible(nint h)=>true;
    public static bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags)=>true;
    public static bool ShowWindow(nint h,int cmd)=>true;
    public static int Pid(nint h)=>Environment.ProcessId;
    public static HashSet<int> Bound=[];
    public static bool RegisterHotKey(nint h,int id,uint mod,uint key)=>Bound.Add(id);
    public static bool UnregisterHotKey(nint h,int id)=>Bound.Remove(id);
    public static nint GetForegroundWindow()=>Window;
    public static nint Window=1;
    public static (nint window,nint focus) Target()=>(Window,2);
    public static bool HasCaret(nint h)=>false;
    public static Func<int,bool> Held=_=>false;
    public static bool Down(int key)=>Held(key);
    public struct Input { public uint type,flags; public ushort key,ch; }
    public static void Send(Input[] keys){
        var e=AutomationElement.Active;
        var added=new string(keys.Where(k=>k.flags==4).Select(k=>(char)k.ch).ToArray());
        e.Sends++;
        e.Keys+=keys.Length;
        if(e.Ignore)return;
        e.Value=e.Value.Remove(e.Pos,e.Length).Insert(e.Pos,added);
        e.Pos+=added.Length;
        e.Length=0;
        e.AfterSend?.Invoke();
    }
}

namespace System.Windows.Automation {
    enum ControlType { Edit, Document, ComboBox, Group }
    class AutomationElement {
        public static AutomationElement Active=new();
        public static AutomationElement FocusedElement {
            get {
                Active.FocusChecks++;
                Active.BeforeRead?.Invoke();
                return Active;
            }
        }
        public string Value="";
        public int Id=1,Pos,Length,Reads,FocusChecks,Sends,Keys,Units,Selects;
        public bool IsPassword,Ignore;
        public Action? BeforeRead,AfterSend,OnText,OnSelection;
        public AutomationElement Current=>this;
        public bool IsEnabled=>true;
        public bool HasKeyboardFocus=>Active==this;
        public bool IsOffscreen=>false;
        public int ProcessId=>Environment.ProcessId;
        public string FrameworkId=>"Qt";
        public ControlType ControlType=>ControlType.Edit;
        public int[] GetRuntimeId()=>[Id];
        public object GetCurrentPattern(object pattern)=>new TextPattern(this);
        public bool TryGetCurrentPattern(object pattern,out object value){
            value=GetCurrentPattern(pattern);
            return pattern==TextPattern.Pattern;
        }
    }
    class ElementNotAvailableException : Exception {}
    class TreeWalker {
        public static TreeWalker ControlViewWalker=>new();
        public AutomationElement GetParent(AutomationElement e)=>null!;
    }
    class ValuePattern {
        public static object Pattern=new();
        public ValuePattern Current=>this;
        public bool IsReadOnly=>false;
        public string Value=>"";
    }
    class TextPattern(AutomationElement e) {
        public static object Pattern=new(),IsReadOnlyAttribute=new();
        public TextPatternRange DocumentRange { get {e.Reads++;return new(e,0,e.Value.Length);} }
        public TextPatternRange[] GetSelection(){
            e.OnSelection?.Invoke();
            return [new(e,e.Pos,e.Pos+e.Length)];
        }
    }
}
namespace System.Windows.Automation.Text {
    enum TextUnit { Character }
    enum TextPatternRangeEndpoint { Start, End }
    class TextPatternRange(AutomationElement e,int begin,int end) {
        int a=begin,b=end;
        public object GetAttributeValue(object attribute)=>false;
        public bool Compare(TextPatternRange other)=>a==other.a && b==other.b;
        public TextPatternRange Clone()=>new(e,a,b);
        public void MoveEndpointByRange(TextPatternRangeEndpoint x,TextPatternRange r,TextPatternRangeEndpoint y){
            int pos=y==TextPatternRangeEndpoint.Start?r.a:r.b;
            if(x==TextPatternRangeEndpoint.Start)a=pos;else b=pos;
        }
        public void MoveEndpointByUnit(TextPatternRangeEndpoint x,TextUnit unit,int n){
            if(x==TextPatternRangeEndpoint.Start)a+=n;else b+=n;
        }
        public string GetText(int limit){
            e.OnText?.Invoke();
            int length=limit<0?b-a:Math.Min(b-a,limit);
            e.Units+=length;
            return e.Value.Substring(a,length);
        }
        public void Select(){e.Pos=a;e.Length=b-a;e.Selects++;}
    }
}
