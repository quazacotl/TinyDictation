using NAudio.Wave;

partial class Dictation {
    // Все события относятся к одному WAV. Даже запоздалый вызов драйвера
    // не должен обращаться к ресурсам следующей записи.
    sealed class Microphone {
        readonly WaveInEvent input=new(){DeviceNumber=-1,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=50};
        readonly TaskCompletionSource<Exception?> stopped=new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly object gate=new();
        WaveFileWriter? writer;
        public readonly SpeechPause Pause=new();
        bool started;
        volatile bool closing;

        public void Start(Dictation panel){
            writer=new WaveFileWriter(panel.Audio,input.WaveFormat);
            var preview=panel.live;
            input.DataAvailable+=(_,e)=>{
                lock(gate){
                    if(writer==null || closing)return;
                    writer.Write(e.Buffer,0,e.BytesRecorded);
                    if(!closing){
                        int peak=panel.MeasureAudio(e.Buffer.AsSpan(0,e.BytesRecorded),preview);
                        Pause.ObservePeak(peak,Environment.TickCount64);
                    }
                }
            };
            input.RecordingStopped+=(_,e)=>{
                if(!stopped.TrySetResult(e.Exception))return;
                try{
                    panel.BeginInvoke(()=>{
                        if(panel.mic==this && panel.recording)
                            panel.completion=panel.Finish(e.Exception??new IOException("Микрофон отключён"));
                    });
                }catch(InvalidOperationException){ /* Форма уже закрыта. */ }
            };
            input.StartRecording();
            started=true;
        }

        async Task StopDriver(){
            try{
                if(!started)return;
                if(!stopped.Task.IsCompleted){
                    input.StopRecording();
                    // NAudio может начать захват уже после первого StopRecording.
                    if(await Task.WhenAny(stopped.Task,Task.Delay(250))!=stopped.Task)
                        input.StopRecording();
                }
                if(await stopped.Task.WaitAsync(TimeSpan.FromSeconds(1)) is Exception error)throw error;
            }finally{
                closing=true;
                input.Dispose();
            }
        }

        public Task FileClosed {get;private set;}=Task.CompletedTask;
        public async Task Close(){
            var driver=Task.Run(StopDriver);
            FileClosed=Task.Run(async ()=>{
                // Закрываем файл независимо от зависшего драйвера. Ожидание
                // последнего блока и сброс заголовка тоже могут заблокироваться.
                await Task.WhenAny(stopped.Task,driver,Task.Delay(1400));
                closing=true;
                lock(gate){
                    var wav=writer;
                    writer=null;
                    wav?.Dispose();
                }
            });
            try{
                await Task.WhenAll(driver,FileClosed).WaitAsync(TimeSpan.FromSeconds(2));
            }catch(TimeoutException){
                throw new IOException("Запись не завершилась вовремя");
            }
        }
    }
}
