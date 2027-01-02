using System.Windows.Automation;
using static System.Windows.Automation.AutomationElement;

class Regression {
    [STAThread] static int Main(string[] args){
        if(args is ["--stall"]){Thread.Sleep(15000);return 1;}
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        ApplicationConfiguration.Initialize();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var run=Dictation.CheckRegression(args);
        while(!run.IsCompleted){Application.DoEvents();Thread.Sleep(1);}
        return run.GetAwaiter().GetResult();
    }
}

partial class Dictation {
    internal static async Task<int> CheckRegression(string[] args){
        int failures=0;
        var log=Path.GetTempFileName();
        InputLog.FileName=log;
        void Check(string name,bool ok){
            Console.WriteLine($"{name} {(ok?"OK":"FAIL")}");
            if(!ok)failures++;
        }
        CheckPause(Check);
        CheckInlineDraft();
        Test.TestTranscript();
        var field=new Field(Native.Target(),Environment.ProcessId,FieldKind.Editor,"1");
        InlineDraft Fresh(){
            Active=new();
            return new(field,"","");
        }
        var draft=Fresh();
        await draft.Replace("Раз",()=>false);
        Active.IsEnabled=false;
        Check("Редактор временно недоступен",!await draft.Replace("Раз два",()=>false) &&
            !draft.Blocked && Active.Sends==1);
        Active.IsEnabled=true;
        Check("Редактор снова доступен",await draft.Replace("Раз два",()=>false) &&
            Active.Value=="Раз два" && Active.Sends==2);
        draft=Fresh();
        Active.AfterSend=()=>Active.BeforeRead=()=>{
            Active.BeforeRead=null;
            throw new ElementNotAvailableException();
        };
        Check("Сбой чтения после отправки без дубля",await draft.Replace("Раз",()=>false) &&
            Active.Sends==1 && Active.Value=="Раз");
        draft=Fresh();
        Active.OnSelection=()=>{
            Active.OnSelection=null;
            throw new InvalidOperationException("Скрытый текст редактора");
        };
        Check("Сбой чтения перед отправкой",await draft.Replace("Раз",()=>false) && Active.Sends==1);
        draft=Fresh();
        Active.OnSelection=()=>{
            Active=new(){Id=42};
            throw new ElementNotAvailableException();
        };
        Check("Смена редактора между попытками чтения",!await draft.Replace("Раз",()=>false) &&
            !draft.Touched && Active.Sends==0 && Active.Value=="");
        draft=Fresh();
        Active.Id=2;
        await draft.Replace("Пример",()=>false);
        Check("A → B до отправки",!draft.Touched && Active.Sends==0 && draft.CanPaste);
        foreach(var change in new Action[]{()=>Active.Id=2,()=>Active.IsPassword=true,()=>Active.Value="!"}){
            draft=Fresh();
            Active.BeforeRead=()=>{if(Active.FocusChecks==2)change();};
            await draft.Replace("Пример",()=>false);
            Check("Смена перед отправкой",Active.Sends==0);
        }
        draft=Fresh();
        await draft.Replace("Пример",()=>false);
        Active.Id=2;
        Check("A → B после отправки",!await draft.Replace("Пример.",()=>false) && draft.Touched && Active.Sends==1);
        Active.Id=1;
        Check("A → панель → A: завершение в исходном поле",
            await draft.Replace("Пример.",()=>false) && Active.Value=="Пример." && Active.Sends==2);
        draft=Fresh();
        await draft.Replace("Пример",()=>false);
        Active.Id=2;
        await draft.Replace("Пример текста",()=>false);
        Active.Id=1;
        Active.Pos=0;
        Check("После возврата каретка смещена",!await draft.Replace("Пример текста",()=>false) &&
            Active.Value=="Пример" && Active.Sends==1);
        draft=Fresh();
        Active.BeforeRead=()=>{if(Active.FocusChecks==3)Active.IsPassword=true;};
        await draft.Replace("Фокус",()=>false);
        Check("Пароль после чтения",Active.Sends==0);
        draft=Fresh();
        Active.BeforeRead=()=>{if(Active.FocusChecks==3)Active.Value="дописано";};
        await draft.Replace("Фокус",()=>false);
        Check("Дописывание извне во время проверки",Active.Sends==0);
        draft=Fresh();
        Active.Value="До";Active.Pos=2;
        draft=new(field,"До","");
        Active.BeforeRead=()=>{if(Active.FocusChecks==3){Active.Pos=0;Active.Length=2;}};
        await draft.Replace("Пример",()=>false);
        Check("Выделение после проверки ID",Active.FocusChecks>=3 && Active.Value=="До" && Active.Sends==0);
        draft=Fresh();
        await draft.Replace("да я",()=>false);
        bool escape=false;
        Active.BeforeRead=()=>{if(Active.Length>0)escape=true;};
        Check("Esc между выделением и вводом",!await draft.Replace("Да, я.",()=>escape)
            && await draft.Replace("",()=>false) && Active.Value=="" && Active.Sends==2);
        foreach(bool onText in new[]{true,false}){
            draft=Fresh();
            var source=Active;
            var password=new AutomationElement{Id=42,IsPassword=true};
            void Switch()=>Active=password;
            if(onText)source.OnText=Switch;else source.OnSelection=Switch;
            await draft.Replace("Фраза",()=>false);
            Check(onText?"Пароль при GetText":"Пароль при GetSelection",
                Active==password && source.Sends==0 && password.Sends==0);
        }
        draft=Fresh();
        Active.Ignore=true;
        await draft.Replace("Таймаут",()=>false);
        Active.Value="Таймаут";Active.Pos=7;
        Check("Позднее подтверждение",draft.Touched && !await draft.Replace("Таймаут.",()=>false) && Active.Sends==1);
        foreach(var mark in new[]{".","!","?","…"})
            Check("Пробел после "+mark,InlineDraft.Wrap("До","Да"+mark,"после")==" Да"+mark+" ");
        Check("Короткая фраза",InlineDraft.NextChange("да я","Да, я.").Remove<4);
        foreach(var pair in new[]{("пора домой","нам пора домой"),("раз два три","раз три четыре пять"),("по тому","потому что мы")}){
            using var bmp=new Bitmap(600,150);
            using var g=Graphics.FromImage(bmp);
            using var font=new Font("Segoe UI",16);
            var hidden=new Transcript();
            var t=new Transcript();
            t.Update(g,font,pair.Item1,0); t.Update(g,font,pair.Item1,1000);
            t.Update(g,font,pair.Item2,1100); t.Update(g,font,pair.Item2,2100);
            hidden.Advance(pair.Item1,0);hidden.Advance(pair.Item1,1000);
            hidden.Advance(pair.Item2,1100);hidden.Advance(pair.Item2,2100);
            Check("Сдвиг "+pair.Item1,t.InlineText==pair.Item1 && hidden.InlineText==t.InlineText);
        }
        draft=Fresh();
        Active.AfterSend=()=>Active.Id++;
        Check("Отказ при подтверждении",!await draft.Replace("Фраза",()=>false) && !draft.CanPaste && draft.Blocked);
        draft=Fresh();
        Active.BeforeRead=()=>{if(Active.FocusChecks==2)Native.Held=k=>k==17;};
        Check("Временный отказ",!await draft.Replace("Ещё",()=>false) && draft.CanPaste && !draft.Blocked);
        Native.Held=_=>false;
        Check("Повтор той же гипотезы",await draft.Replace("Ещё",()=>false) && Active.Sends==1);
        draft=Fresh();
        Active.Value=new string('x',8189)+" ";
        Active.Pos=8190;
        draft=new(field,Active.Value,"");
        Check("Граница длины",await draft.Replace("да",()=>false) && !await draft.Replace("да.",()=>false) && Active.Sends==1);
        draft=Fresh();
        Active.Value="Допосле";Active.Pos=2;
        draft=new(field,"До","после");
        Check("Отмена в середине",await draft.Replace("Фраза.",()=>false) && Active.Value=="До Фраза. после"
            && await draft.Replace("",()=>false) && Active.Value=="Допосле" && Active.Pos==2);
        draft=Fresh();
        await draft.Replace("да я",()=>false);
        bool stop=false;
        Active.AfterSend=()=>stop=true;
        Check("Прерывание между правками",!await draft.Replace("Да, я.",()=>stop) && Active.Sends==2
            && await draft.Replace("",()=>false) && Active.Value=="");
        foreach(int n in new[]{1,5,20,80}){
            draft=Fresh();
            var before=string.Join(" ",Enumerable.Repeat("Да но теперь всё предложение снова появляется",n));
            var final=string.Join(" ",Enumerable.Repeat("Да, но теперь всё предложение снова появляется.",n));
            await draft.Replace(before,()=>false);
            Active.FocusChecks=Active.Reads=Active.Sends=Active.Selects=Active.Units=Active.Keys=0;
            bool ok=await draft.Replace(final,()=>false);
            Check($"n={n} reads={Active.Reads} focus={Active.FocusChecks} sends={Active.Sends} selects={Active.Selects} units={Active.Units} keys={Active.Keys}",
                ok && Active.Value==final && Active.Pos==final.Length && Active.Length==0 && Active.Keys==4*n);
        }
        await CheckSessions(Check,args);
        InputLog.FileName=null;
        string events=File.ReadAllText(log);
        File.Delete(log);
        Check("Диагностика без текста",events.Contains("confirmation retry") &&
            events.Contains("before-send retry") && !events.Contains("Скрытый текст редактора") &&
            !events.Contains("Раз") && !events.Contains("Пример"));
        return failures;
    }
}
