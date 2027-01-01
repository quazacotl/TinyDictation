using static System.Windows.Automation.AutomationElement;

partial class Dictation {
    static void CheckPause(Action<string,bool> check){
        var pause=new SpeechPause();
        pause.ObservePeak(9000,100);
        check("Ждём первых слов",!pause.Finished(9000,"") && !pause.Finished(9100,"   "));
        check("Порог паузы",!pause.Finished(9200,"текст") && !pause.Finished(10699,"текст")
            && pause.Finished(10700,"текст"));
        pause.ObservePeak(436,11000);
        pause.ObservePeak(435,12000);
        check("Голос продлевает запись",!pause.Finished(12499,"текст") && pause.Finished(12500,"текст"));
        check("Уточнение продлевает запись",!pause.Finished(12510,"текст.") &&
            !pause.Finished(14009,"текст.") && pause.Finished(14010,"текст."));
    }

    static async Task CheckPauseRecording(Dictation panel,string sample,Action<string,bool> check){
        Active=new();
        string result="";
        panel.Completed=text=>result=text;
        panel.BeginRecord();
        var input=WaveInEvent.Current!;
        using(var audio=new NAudio.Wave.WaveFileReader(sample)){
            var pcm=new byte[1600];
            int n;
            while((n=audio.Read(pcm,0,pcm.Length))>0){
                input.Feed(n==pcm.Length?pcm:pcm[..n]);
                await Task.Delay(10);
            }
        }
        byte[] silence=new byte[1600];
        for(int i=0;i<110 && panel.recording;i++){
            input.Feed(silence);
            await Task.Delay(50);
        }
        bool auto=!panel.recording;
        if(!auto)panel.StopRecord();
        await panel.completion.WaitAsync(TimeSpan.FromSeconds(8));
        check("Пауза → остановка и вставка в исходное поле",auto && panel.timedOut &&
            result.Length>10 && Active.Value==result && Active.Pos==result.Length &&
            input.Stops==1 && Native.Bound.Count==0);
    }
}
