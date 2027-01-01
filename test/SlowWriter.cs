using NAudio.Wave;
using System.Reflection;

partial class Dictation {
    sealed class SlowStream : MemoryStream {
        internal readonly TaskCompletionSource writing=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly ManualResetEventSlim resume=new(false);
        internal bool delay;
        public override void Write(byte[] data,int offset,int size){
            if(delay){
                delay=false;
                writing.TrySetResult();
                resume.Wait(5000);
            }
            base.Write(data,offset,size);
        }
    }

    static async Task CheckSlowWriter(Dictation panel,Action<string,bool> check){
        panel.BeginRecord();
        string folder=panel.folder;
        var slot=typeof(Microphone).GetField("writer",BindingFlags.NonPublic|BindingFlags.Instance)!;
        ((WaveFileWriter)slot.GetValue(panel.mic)!).Dispose();
        using var buffer=new SlowStream();
        slot.SetValue(panel.mic,new WaveFileWriter(buffer,new WaveFormat(16000,16,1)));
        buffer.delay=true;
        var source=WaveInEvent.Current!;
        var held=Task.Run(()=>source.Feed(new byte[1600]));
        await buffer.writing.Task.WaitAsync(TimeSpan.FromSeconds(2));
        panel.StopRecord();
        await Task.WhenAny(panel.completion,Task.Delay(3200));
        check("Задержка записи WAV",!held.IsCompleted && !panel.busy && Native.Bound.Count==0);
        buffer.resume.Set();
        await held;
        await panel.completion;
        for(int i=0;i<100 && Directory.Exists(folder);i++)await Task.Delay(20);
        check("Поздняя уборка WAV",!Directory.Exists(folder));
    }
}
