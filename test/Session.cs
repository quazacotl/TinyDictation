using NAudio.Wave;
using static System.Windows.Automation.AutomationElement;

// Источник не открывает устройство. Событие можно задержать до следующей записи.
class WaveInEvent : IDisposable {
    public static WaveInEvent? Current;
    public static bool Missing,FailDispose,FailStart,IgnoreFirst;
    public int Stops;
    public int DeviceNumber,BufferMilliseconds;
    public WaveFormat WaveFormat=new();
    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;
    public void StartRecording(){if(FailStart)throw new IOException("Сбой старта");Current=this;}
    public void Feed(byte[] buffer)=>DataAvailable?.Invoke(this,new(buffer,buffer.Length));
    public void Late()=>RecordingStopped?.Invoke(this,new());
    public void StopRecording(){Stops++;if(!Missing && (!IgnoreFirst || Stops>1))Late();}
    public void Dispose(){if(FailDispose)throw new IOException("Сбой закрытия");}
}
static class AudioSessions {
    public static int Count;
    public class Ducking : IDisposable {
        public Ducking(){Count++;}
        public void Dispose()=>Count--;
    }
}
static class ClipboardNative {
    public static uint Sequence=1;
    public static int Attempts,Busy=int.MaxValue,Restored;
    public static bool OpenClipboard(nint owner)=>++Attempts>Busy;
    public static bool CloseClipboard()=>true;
    public static bool EmptyClipboard(){Restored++;return true;}
    public static nint GetClipboardOwner()=>0;
    public static uint GetClipboardSequenceNumber()=>Sequence;
    public static uint EnumClipboardFormats(uint previous)=>0;
    public static bool IsClipboardFormatAvailable(uint format)=>false;
    public static nint GetClipboardData(uint format)=>0;
    public static nint SetClipboardData(uint format,nint handle)=>throw new Exception();
    public static uint RegisterClipboardFormat(string name)=>0;
}

partial class Dictation {
    static int TestDucking(string log)=>throw new NotSupportedException();
    static async Task CheckSessions(Action<string,bool> check,string[] args){
        using var panel=new Dictation(null,registerKeys:false);
        Native.Window=panel.Handle;
        CheckShortcutLayout(panel,check);
        int completed=0;
        panel.Completed=_=>completed++;
        async Task Idle(){
            for(int i=0;i<300 && panel.busy;i++)await Task.Delay(10);
            if(panel.busy)throw new TimeoutException("Сеанс не завершён");
        }
        bool Released()=>!panel.busy && Native.Bound.Count==0 && AudioSessions.Count==0;
        WaveInEvent.Missing=true;
        Active=new();
        panel.BeginRecord();
        if(!panel.recording)throw new Exception(panel.status);
        var first=WaveInEvent.Current!;
        var temp=panel.folder;
        panel.StopRecord();
        await Idle();
        check("Нет события",Released() && !Directory.Exists(temp) && completed==1);
        WaveInEvent.Missing=false;
        panel.BeginRecord();
        first.Late();
        await Task.Delay(60);
        check("Позднее событие",panel.recording && completed==1);
        WaveInEvent.FailDispose=true;
        panel.StopRecord();
        await Idle();
        check("Ошибка освобождения",Released() && completed==2);
        WaveInEvent.FailDispose=false;
        Native.Bound.Add(2);
        panel.BeginRecord();
        check("Esc занят",!panel.busy && Native.Bound.SetEquals([2]));
        Native.Bound.Clear();
        panel.BeginRecord();
        panel.StopRecord();
        await Idle();
        check("Повторный запуск",Released());
        panel.BeginRecord();
        Native.Held=k=>k==13;
        panel.StopRecord();
        await Idle();
        check("Удержание Enter",Native.Bound.SetEquals([EnterId]));
        Native.Held=_=>false;
        panel.ReleaseKeys();
        check("Отпускание Enter",Released());
        WaveInEvent.IgnoreFirst=true;
        panel.BeginRecord();
        panel.StopRecord();
        await Idle();
        check("Остановлен второй попыткой",Released() && WaveInEvent.Current!.Stops==2 && panel.status=="Диктовка отменена");
        WaveInEvent.IgnoreFirst=false;
        WaveInEvent.FailStart=WaveInEvent.Missing=true;
        panel.BeginRecord();
        await Idle();
        check("Ошибка до старта",Released() && panel.status=="Сбой старта");
        WaveInEvent.FailStart=WaveInEvent.Missing=false;
        await CheckSlowWriter(panel,check);
        var clip=ClipboardNative.Sequence;
        ClipboardNative.Busy=20;
        await panel.RestoreIfUnchanged(clip,[]);
        check("Буфер после занятости",ClipboardNative.Restored==1);
        ClipboardNative.Attempts=ClipboardNative.Restored=0;
        var pending=panel.RestoreIfUnchanged(clip,[]);
        await Task.Delay(50);
        ClipboardNative.Sequence++;
        await pending;
        check("Пользователь скопировал текст",ClipboardNative.Restored==0);
        ClipboardNative.Busy=int.MaxValue;
        bool warned=false;
        try{await panel.RestoreIfUnchanged(ClipboardNative.Sequence,[]);}
        catch(IOException){warned=true;}
        check("Буфер недоступен",warned);
        if(args.Length>0){
            await CheckPauseRecording(panel,args[0],check);
            await CheckIntegration(args[0],check);
        }
    }
}
