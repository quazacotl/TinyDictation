using static Native;

partial class Dictation {
    void Notify(string message){
        try{Status(message);}
        catch(Exception){status=message;}
    }
    void SavePhrase(string text,string reason){
        recovery=text;
        recover.Enabled=true;
        Notify(reason+" · Фраза в трее");
    }

    enum Outcome { Cancel, Delivered, Recover }

    async Task Finish(Exception? error){
        recording=false;
        bool tooShort=Environment.TickCount64-start<200;
        var input=mic;
        mic=null;
        string result="";
        var outcome=Outcome.Cancel;
        string? warning=null;
        try{
            var closing=input?.Close()??Task.CompletedTask;
            var stream=live;
            live=null;
            var closeStream=stream==null?Task.CompletedTask:Task.Run(stream.Dispose);
            try{await closing;}catch(Exception e){error??=e;}
            try{RestorePlayback();}catch(Exception){warning="Проверьте громкость";}
            try{await closeStream.WaitAsync(TimeSpan.FromSeconds(1));}
            catch(Exception){warning="Ошибка остановки черновика";}
            if(error!=null)throw error;
            if(cancelled || tooShort){Notify("Диктовка отменена");return;}
            Status("Распознаю…");
            // Финальный процесс читает уже закрытый WAV. Редактор по-прежнему
            // обслуживает только один писатель, включая подтверждение черновика.
            result=(await Recognize(cancellation!.Token)).Replace('\n',' ').Replace('\r',' ').Trim();
            await previewWrite;
            if(result.Length==0){Notify("Не расслышал речь");return;}
            for(int i=0;i<120 && !cancelled && (InlineDraft.Modified() || Down(32));i++)await Task.Delay(25);
            if(cancelled || TargetChanged() || InlineDraft.Modified() || Down(32) || Down(27)){
                Cancel();
                Notify("Ввод отменён");
                return;
            }
            if(inline==null || inline.CanPaste){
                InputLog.Write("finish paste");
                await PasteDictation(result);
            }else{
                var stop=await stopField!.WaitAsync(TimeSpan.FromMilliseconds(650));
                if(!inline.Matches(stop) || !await inline.Replace(result,()=>cancelled)){
                    if(!cancelled){
                        InputLog.Write(!inline.Matches(stop)?$"finish target-mismatch {stop.Kind}":
                            inline.AtLimit?"finish limit":"finish draft-unconfirmed");
                        outcome=Outcome.Recover;
                        SavePhrase(result,inline.AtLimit?"Лимит поля":"Проверьте текст");
                    }
                    return;
                }
            }
            if(cancelled)return;
            outcome=Outcome.Delivered;
            ShowWindow(Handle,0);hideAt=0;
        }catch(OperationCanceledException) when(cancelled){
            Notify("Диктовка отменена");
        }catch(Exception e){
            InputLog.Write("finish failed",e);
            if(result.Length>0 && !cancelled){
                outcome=Outcome.Recover;
                SavePhrase(result,e is RestoreException?"Сбой буфера":"Сбой вставки");
            }
            else Notify(e.Message);
            result=e.Message;
        }finally{
            try{
                await previewWrite;
                if(outcome==Outcome.Cancel && inline?.Touched==true){
                    for(int i=0;i<40 && InlineDraft.Modified();i++)await Task.Delay(25);
                    if(!await inline.Replace("",()=>false))Notify("Проверьте черновик");
                }
            }catch(Exception){Notify("Проверьте черновик");}
            try{
                if(folder.Length>0){
                    string directory=folder;
                    var fileClosed=input?.FileClosed??Task.CompletedTask;
                    var cleanup=Task.Run(async ()=>{
                        try{await fileClosed;}catch(Exception){ /* Всё равно пробуем удалить WAV. */ }
                        await DeleteRecording(directory);
                    });
                    await cleanup.WaitAsync(TimeSpan.FromMilliseconds(600));
                }
            }catch(Exception){warning="Не удалось удалить запись";}
            finally{
                folder="";
                startField=stopField=null;
                anchor=null;inline=null;
                previewWrite=Task.CompletedTask;
                cancellation?.Dispose();cancellation=null;
                busy=false;
                ReleaseKeys();
            }
            if(warning!=null)Notify(warning);
            InputLog.Write($"end {outcome}");
            Completed?.Invoke(result.Length>0?result:status);
            if(exiting)Application.Exit();
        }
    }

    static async Task DeleteRecording(string directory){
        for(int attempt=0;;attempt++){
            try{
                File.Delete(Path.Combine(directory,"speech.wav"));
                Directory.Delete(directory);
                return;
            }catch(Exception e) when(attempt<2 && e is IOException or UnauthorizedAccessException){
                await Task.Delay(100);
            }
        }
    }
}
