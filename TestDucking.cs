using NAudio.Wave;

partial class Dictation {
    // Воспроизводим тишину и изменяем только громкость собственного тестового процесса.
    static int TestDucking(string log){
        using var output=new WaveOutEvent();
        output.Init(new BufferedWaveProvider(new WaveFormat(44100,16,2)){ReadFully=true});
        output.Play();
        for(int i=0;i<30 && !AudioSessions.HasTestSession();i++)Thread.Sleep(50);
        var (read,write)=AudioSessions.TestVolume();
        float initial=read();
        void Check(string name,float expected){
            float actual=read();
            File.AppendAllText(log,$"{name}: {actual:F3} / {expected:F3}\n");
            if(Math.Abs(actual-expected)>0.00001f)throw new Exception(name);
        }
        try{
            using var panel=new Dictation("test",registerKeys:false);
            void Begin(){
                panel.recording=true;
                panel.start=Environment.TickCount64;
                var elapsed=System.Diagnostics.Stopwatch.StartNew();
                panel.ducking=new AudioSessions.Ducking(Environment.ProcessId);
                File.AppendAllText(log,$"duck: {elapsed.Elapsed.TotalMilliseconds:F1} ms\n");
                Check("recording",0.15f);
            }
            write(0.75f);
            Begin();
            panel.StopRecord();
            Check("stop",0.75f);
            Begin();
            panel.cancelled=true;
            panel.StopRecord(autoStop:true);
            Check("cancel",0.75f);
            panel.cancelled=false;
            Begin();
            panel.Finish(new IOException("Проверка ошибки")).GetAwaiter().GetResult();
            Check("error",0.75f);
            Begin();
            write(0.42f);
            panel.RestorePlayback();
            Check("manual",0.42f);
            write(0.75f);
            Begin();
            panel.Dispose();
            Check("dispose",0.75f);
            AudioSessions.CheckMutedSession();
            write(0);
            using(var silence=new AudioSessions.Ducking(Environment.ProcessId))Check("silent",0);
            Check("still silent",0);
            return 0;
        }finally{write(initial);}
    }
}

static partial class AudioSessions {
    static ISimpleAudioVolume OwnVolume()=>
        (ISimpleAudioVolume)AppSessions().Single(s=>s.pid==Environment.ProcessId && s.state==1).session;
    internal static void CheckMutedSession(){
        var volume=OwnVolume();
        Guid context=Guid.Empty;
        volume.GetMute(out bool initial);
        volume.GetMasterVolume(out float before);
        try{
            volume.SetMute(true,ref context);
            using var muted=new Ducking(Environment.ProcessId);
            volume.GetMute(out bool stillMuted);
            volume.GetMasterVolume(out float after);
            if(!stillMuted||after!=before)throw new Exception("Изменён отключённый звук");
        }finally{volume.SetMute(initial,ref context);}
    }
    internal static bool HasTestSession()=>AppSessions().Any(s=>s.pid==Environment.ProcessId && s.state==1);
    internal static (Func<float> read,Action<float> write) TestVolume(){
        var volume=OwnVolume();
        return (()=>{
            volume.GetMasterVolume(out float value);
            return value;
        },value=>{
            Guid context=Guid.Empty;
            volume.SetMasterVolume(value,ref context);
        });
    }
}
