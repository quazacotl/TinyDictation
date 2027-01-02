using System.Diagnostics;
using static System.Windows.Automation.AutomationElement;

partial class Dictation {
    static async Task CheckIntegration(string sample,Action<string,bool> check){
        using var panel=new Dictation(sample,registerKeys:false);
        Native.Window=panel.Handle;
        string result="";
        panel.Completed=value=>result=value;
        async Task<InlineDraft> Begin(string value=""){
            Active=new(){Value=value,Pos=value.Length};
            panel.BeginRecord();
            panel.start-=500;
            panel.inline=await panel.anchor!;
            if(panel.inline==null)throw new Exception("Нет тестового редактора");
            return panel.inline;
        }
        async Task End(){
            panel.StopRecord();
            await panel.completion.WaitAsync(TimeSpan.FromSeconds(10));
            if(panel.busy || Native.Bound.Count!=0)throw new Exception("Остались занятые клавиши");
        }
        Active=new();
        Active.BeforeRead=()=>{
            Active=new(){Id=42};
            if(Native.FocusWatch.Active is {} watch)watch.Changed=true;
        };
        panel.BeginRecord();
        check("Смена при захвате исходного поля",await panel.anchor! == null);
        panel.Cancel();
        await End();
        var draft=await Begin();
        Active.Id++;
        await draft.Replace("Тест",()=>false);
        await End();
        check("TinyASR → B",result.Length>10 && Active.Value==result && Active.Sends==1);
        string expected=Active.Value;
        draft=await Begin();
        await draft.Replace(expected[..3],()=>false);
        Active.BeforeRead=()=>{
            Active.BeforeRead=null;
            throw new System.Windows.Automation.ElementNotAvailableException();
        };
        panel.recovery="";
        await End();
        check("Сбой UIA при остановке",Active.Value==expected && panel.recovery=="");
        draft=await Begin();
        panel.Status("Говорите",true);
        check("Волна не пропускает клик и не активируется",
            (GetWindowLong(panel.Handle,-20)&0x08000020)==0x08000000);
        await draft.Replace("Начало",()=>false);
        var editor=Active;
        Active=new(){Id=42};
        await draft.Replace("Начало фразы",()=>false);
        check("Панель без ввода",Active.Sends==0 && panel.recording &&
            panel.RecordingMode(Environment.TickCount64)==PanelMode.Preview);
        panel.nextRaise=0;
        panel.Animate();
        check("Предпросмотр пропускает клики",(GetWindowLong(panel.Handle,-20)&0x20)!=0);
        Active=editor;
        panel.recovery="";
        var hotkey=Message.Create(panel.Handle,0x312,panel.keyboardId,0);
        panel.WndProc(ref hotkey);
        await panel.completion.WaitAsync(TimeSpan.FromSeconds(10));
        check("Возврат и остановка горячей клавишей",!panel.recording && !panel.busy &&
            Active.Value==expected && panel.recovery=="" && Native.Bound.Count==0);
        panel.inlineEnabled=false;
        foreach(bool switchField in new[]{false,true}){
            Active=new();
            panel.BeginRecord();
            panel.start-=500;
            await panel.startField!;
            if(switchField)Active.Id++;
            panel.recovery="";
            panel.StopRecord(afterPause:true);
            await panel.completion.WaitAsync(TimeSpan.FromSeconds(8));
            if(switchField)check("Пауза после смены поля",Active.Sends==0 && panel.recovery==expected);
            else check("Обычная вставка после паузы",Active.Sends==1 && Active.Value==expected);
        }
        panel.inlineEnabled=true;
        draft=await Begin();
        Active.BeforeRead=()=>{
            Active.BeforeRead=null;
            Active.Id++;
            if(Native.FocusWatch.Active is {} watch)watch.Changed=true;
        };
        await End();
        check("Смена при захвате поля остановки",Active.Sends==0 && panel.recovery==expected);
        draft=await Begin();
        using(var audio=new NAudio.Wave.WaveFileReader(sample)){
            var pcm=new byte[1600];
            int n;
            while((n=audio.Read(pcm,0,pcm.Length))>0)panel.MeasureAudio(pcm.AsSpan(0,n));
            panel.MeasureAudio(new byte[32000]);
        }
        for(int i=0;i<200 && Active.Sends==0;i++)await Task.Delay(20);
        check("Живой stream и волна",Active.Sends>0 && panel.mode==PanelMode.Wave);
        await End();
        check("Финал stream → file",Active.Value==expected && Active.Pos==expected.Length && panel.hideAt==0);
        draft=await Begin();
        Active.Ignore=true;
        await draft.Replace("Не подтверждено",()=>false);
        panel.recovery="";
        await End();
        check("Не повторять без подтверждения",panel.recovery==expected && Active.Sends==1);
        draft=await Begin();
        Active.Id++;
        panel.start-=120000;
        panel.StopRecord(autoStop:true);
        await panel.completion;
        check("Автостоп не переносит фразу",Active.Sends==0);
        draft=await Begin();
        panel.transcript.Advance("повтор",0);
        panel.transcript.Advance("повтор",1000);
        Active.BeforeRead=()=>Native.Held=k=>k==17;
        panel.UpdateInline();
        await panel.previewWrite;
        Active.BeforeRead=null;
        Native.Held=_=>false;
        panel.nextPartial=0;
        panel.UpdateInline();
        await panel.previewWrite;
        check("Повтор без новой гипотезы",Active.Value=="повтор" && Active.Sends==1);
        panel.Cancel();
        await End();
        draft=await Begin();
        await draft.Replace("Начало",()=>false);
        Active.Id++;
        panel.recovery="";panel.recover.Enabled=false;
        await End();
        check("Без переноса в B",Active.Sends==1 && panel.recovery==expected && panel.recover.Enabled);
        draft=await Begin(new string('x',8189)+" ");
        await draft.Replace("да",()=>false);
        panel.recovery="";panel.recover.Enabled=false;
        await End();
        check("Восстановление при лимите",Active.Sends==1 && panel.recovery==expected && panel.status.Contains("Лимит"));
        draft=await Begin();
        Active.IsPassword=true;
        await draft.Replace("Пароль",()=>false);
        await End();
        check("Пароль при остановке",Active.Sends==0 && Active.Value=="");
        draft=await Begin();
        await draft.Replace("Начало",()=>false);
        Active.Value+="!";
        panel.Cancel();
        await End();
        check("Esc после ручной правки",Active.Value=="Начало!" && Active.Sends==1);
        draft=await Begin();
        await draft.Replace("Начало",()=>false);
        Native.Held=k=>k==17;
        var stop=End();
        for(int i=0;i<500 && !panel.cancelled;i++)await Task.Delay(10);
        Native.Held=_=>false;
        await stop;
        check("Удержание Ctrl",panel.cancelled && Active.Value=="");
        draft=await Begin();
        panel.previewWrite=Task.Delay(500);
        var watch=Stopwatch.StartNew();
        await End();
        check($"Ожидание черновика и обычная вставка {watch.ElapsedMilliseconds} мс",Active.Value==expected);
        draft=await Begin();
        panel.StopRecord();
        await Task.Delay(25);
        panel.Cancel();
        await panel.completion.WaitAsync(TimeSpan.FromSeconds(3));
        check("Отмена file",!panel.busy && Active.Sends==0 && Native.Bound.Count==0);
        var info=NativeInfo(false);
        info.FileName=Environment.ProcessPath!;
        info.ArgumentList.Clear();
        info.ArgumentList.Add("--stall");
        using var cancel=new CancellationTokenSource(150);
        bool stopped=false;
        try{await Task.Run(()=>RunEngine(info,sample,cancel.Token)).WaitAsync(TimeSpan.FromSeconds(3));}
        catch(OperationCanceledException){stopped=true;}
        check("Зависший движок",stopped);
        using(var stream=new StreamPreview(info)){
            var pcm=new byte[1600];
            for(int i=0;i<240;i++)stream.Add(pcm);
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<200;i++)stream.Add(pcm);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            check($"Переполнение, ещё 200 блоков, {bytes} Б",stream.Unavailable && bytes==0);
        }
        draft=await Begin();
        string dir=panel.folder;
        using(var locked=File.OpenRead(panel.Audio)){
            panel.Cancel();
            await End();
            check("Запрет удаления WAV",panel.status.Contains("удалить") && File.Exists(Path.Combine(dir,"speech.wav")));
        }
        await DeleteRecording(dir);
    }
}
