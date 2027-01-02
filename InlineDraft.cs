using System.Windows.Automation;
using System.Windows.Automation.Text;
using static Native;
using static System.Windows.Automation.Text.TextPatternRangeEndpoint;

partial class Dictation {
    bool inlineEnabled=true;
    Task<InlineDraft?>? anchor;
    Task previewWrite=Task.CompletedTask;
    InlineDraft? inline;
    string lastPartial="";
    long nextPartial;

    void StartInline(){
        inline=null;
        lastPartial="";
        nextPartial=0;
        var handles=target;
        anchor=inlineEnabled && enterBound && live!=null
            ? InlineDraft.Open(startField!,handles) : null;
    }

    void UpdateInline(){
        if(live?.Unavailable==true || anchor==null || !anchor.IsCompletedSuccessfully || !previewWrite.IsCompleted ||
            Environment.TickCount64<nextPartial || cancelled || Target()!=target ||
            InlineDraft.Modified())return;
        inline=anchor.Result;
        if(inline==null || inline.Blocked || inline.AtLimit)return;
        string text=transcript.InlineText;
        if(text.Length==0 || text==lastPartial || text.Any(char.IsControl))return;
        nextPartial=Environment.TickCount64+250;
        previewWrite=WritePreview(inline,text);
    }

    async Task WritePreview(InlineDraft draft,string text){
        if(await draft.Replace(text,()=>cancelled || !recording))lastPartial=text;
    }

    // Доступ к UI Automation только из фонового потока. Следующий запрос ждёт
    // подтверждения предыдущего, иначе две гипотезы могут попасть в одно поле.
    sealed class InlineDraft(Field field,string left,string right){
        string shown="";
        enum Delivery { None, Pending, Confirmed }
        readonly object gate=new();
        volatile Delivery delivery;
        volatile bool blocked;
        public bool Touched=>delivery!=Delivery.None;
        public bool CanPaste=>delivery==Delivery.None;
        public bool Blocked=>blocked;
        public volatile bool Away;
        public bool AtLimit {get;private set;}
        public bool Matches(Field stop)=>field==stop;
        public static bool Modified()=>Down(16)||Down(17)||Down(18)||Down(91)||Down(92)||Down(1);

        record Snapshot(TextPatternRange Range,string Text,int Position,string Selected);

        sealed class FocusLostException : IOException {}

        static AutomationElement Focused(Field field){
            if(!field.Exists)throw new IOException();
            if(Target()!=field.Handles)throw new FocusLostException();
            var e=AutomationElement.FocusedElement;
            if(e==null)throw new FocusLostException();
            var info=e.Current;
            if(info.ProcessId!=field.Pid || !info.HasKeyboardFocus ||
                string.Join(".",e.GetRuntimeId())!=field.Id)throw new FocusLostException();
            if(info.IsPassword)throw new IOException();
            if(!info.IsEnabled || info.IsOffscreen)throw new EditorUnavailableException();
            return e;
        }

        static Snapshot Read(Field field,int expectedPos=0,bool beforeSend=false)=>
            ReadEditor(beforeSend?"before-send":"snapshot",()=>ReadOnce(field,expectedPos,beforeSend));

        static Snapshot ReadOnce(Field field,int expectedPos,bool beforeSend){
            var e=Focused(field);
            var pattern=(TextPattern)e.GetCurrentPattern(TextPattern.Pattern);
            // Проверяем ID перед получением актуальных диапазонов.
            if(beforeSend)Focused(field);
            var range=pattern.DocumentRange;
            if(range.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not false ||
                e.TryGetCurrentPattern(ValuePattern.Pattern,out var value) && ((ValuePattern)value).Current.IsReadOnly)
                throw new EditorUnavailableException();
            var selection=pattern.GetSelection().Single();
            string text=range.GetText(8193);
            if(text.Length>8192){InputLog.Write("snapshot too-long");throw new IOException();}
            // Проверяем всю строку. Для координаты достаточно более короткой
            // части до или после начала выделения (в единицах UTF-16).
            var side=range.Clone();
            bool suffix=expectedPos>text.Length/2;
            side.MoveEndpointByRange(suffix?Start:End,selection,Start);
            int length=side.GetText(8193).Length;
            int pos=suffix?text.Length-length:length;
            // Chromium представляет пустое поле переводом строки или объектом U+FFFC.
            if(pos==0 && e.Current.FrameworkId=="Chrome" && (text=="\n" || text=="\uFFFC") &&
                (value==null || ((ValuePattern)value).Current.Value is "" or "\n"))text="";
            if(pos<0 || pos>text.Length || text.Any(char.IsControl) ||
                Target()!=field.Handles){InputLog.Write("snapshot invalid-range");throw new IOException();}
            string selected=selection.GetText(8193);
            if(beforeSend){
                // Старый диапазон может оставаться доступным после перехода
                // в пароль. Проверяем адресата и выделение после медленных GetText.
                Focused(field);
                if(!selection.Compare(pattern.GetSelection().Single()) ||
                    !e.Current.HasKeyboardFocus || e.Current.IsPassword)throw new IOException();
            }
            return new(range,text,pos,selected);
        }

        static bool SupportedEditor(AutomationElement e){
            var info=e.Current;
            if(info.FrameworkId=="Qt")return info.ControlType==ControlType.Edit;
            if(info.FrameworkId!="Chrome" ||
                info.ControlType!=ControlType.Edit && info.ControlType!=ControlType.Group)return false;
            // У панели адреса браузера тоже есть TextPattern. Разрешаем только поля страницы.
            var walker=TreeWalker.ControlViewWalker;
            for(int i=0;i<32;i++){
                e=walker.GetParent(e);
                if(e==null || e.Current.ProcessId!=info.ProcessId)return false;
                if(e.Current.ControlType==ControlType.Document)return true;
            }
            return false;
        }

        public static async Task<InlineDraft?> Open(Task<Field> capture,(nint window,nint focus) handles){
            try{
                var field=await capture.ConfigureAwait(false);
                if(field.Kind!=FieldKind.Editor || field.Handles!=handles)return null;
                return await Task.Run(()=>{
                    if(!ReadEditor("open",()=>SupportedEditor(Focused(field)))){
                        InputLog.Write("preview unsupported-editor");
                        return null;
                    }
                    var s=Read(field);
                    if(s.Selected.Length!=0){InputLog.Write("preview selection");return null;}
                    InputLog.Write("preview inline");
                    return new InlineDraft(field,s.Text[..s.Position],s.Text[s.Position..]);
                }).ConfigureAwait(false);
            }catch(Exception e){InputLog.Write("preview unavailable",e);return null;}
        }

        internal static string Wrap(string left,string words,string right){
            if(words.Length==0)return "";
            if(left.Length>0 && char.IsLetterOrDigit(left[^1]) && char.IsLetterOrDigit(words[0]))words=" "+words;
            if(right.Length>0 && char.IsLetterOrDigit(right[0]) && (char.IsLetterOrDigit(words[^1]) || ".,!?…:;".Contains(words[^1])))words+=" ";
            return words;
        }

        internal static bool Intact(string left,string shown,string right,string text,int pos,string selected)=>
            selected.Length==0 && pos==left.Length+shown.Length && text==left+shown+right;

        public async Task<bool> Replace(string words,Func<bool> stop){
            // Для нескольких локальных правок оставляем время на подтверждение
            // каждой позиции. У обычного дописывания и отмены прежний лимит.
            string next=Wrap(left,words,right);
            bool correcting=next.Length!=0 && !next.StartsWith(shown,StringComparison.Ordinal);
            using var timeout=new CancellationTokenSource(correcting?6000:1800);
            var token=timeout.Token;
            try{
                return await Task.Run(()=>Write(next,stop,token)).WaitAsync(token);
            }catch(OperationCanceledException){
                lock(gate)blocked=true;
                InputLog.Write($"write timeout delivery={delivery}");
                return false;
            }
        }

        // Координаты относительно надиктованного фрагмента. Одинаковое начало
        // и конец не трогаем. Внутри ищем ближайшее совпадение, чтобы, например,
        // запятая в начале и точка в конце не приводили к перепечатке всей фразы.
        internal static (int Start,int Remove,string Add) NextChange(string shown,string next){
            int start=shown.AsSpan().CommonPrefixLength(next);
            if(start>0 && char.IsHighSurrogate(shown[start-1]))start--;
            int oldEnd=shown.Length,newEnd=next.Length;
            while(oldEnd>start && newEnd>start && shown[oldEnd-1]==next[newEnd-1]){
                oldEnd--;newEnd--;
            }
            if(oldEnd<shown.Length && char.IsLowSurrogate(shown[oldEnd])){
                oldEnd++;newEnd++;
            }
            int match=shown.Length<=12 && next.Length<=16?2:3;
            var remaining=next.AsSpan(start,newEnd-start);
            int limit=oldEnd-match;
            int cost=oldEnd+newEnd-2*start;
            for(int i=start;i<=limit && i-start<cost;i++){
                if(char.IsLowSurrogate(shown[i]))continue;
                int offset=remaining.IndexOf(shown.AsSpan(i,match));
                if(offset<0 || i-start+offset>=cost)continue;
                oldEnd=i;
                newEnd=start+offset;
                cost=i-start+offset;
            }
            return (start,oldEnd-start,next[start..newEnd]);
        }

        Snapshot SelectRange(Snapshot s,int pos,int length,CancellationToken token,Func<bool> stop){
            string expected=s.Text;
            string selected=expected.Substring(pos,length);
            int original=s.Position;
            // Chromium иногда игнорирует выделение сразу после ввода. Повторяем
            // только при неизменном тексте и старой позиции каретки.
            for(int i=0;i<12;i++){
                if(i==0 || i==5){
                    var r=s.Range;
                    r.MoveEndpointByRange(End,r,Start);
                    r.MoveEndpointByUnit(End,TextUnit.Character,pos+length);
                    if(r.GetText(-1)!=expected[..(pos+length)])throw new IOException();
                    r.MoveEndpointByUnit(Start,TextUnit.Character,pos);
                    if(r.GetText(-1)!=selected || Target()!=field.Handles || Modified())throw new IOException();
                    token.ThrowIfCancellationRequested();
                    if(stop())throw new OperationCanceledException();
                    r.Select();
                }
                if(i!=0)Thread.Sleep(20);
                s=Read(field,pos,beforeSend:true);
                if(s.Text!=expected)throw new IOException();
                if(s.Position==pos && s.Selected==selected)return s;
                if(s.Selected.Length!=0 || s.Position!=original)throw new IOException();
            }
            throw new IOException();
        }

        Snapshot Apply(Snapshot? s,int pos,int remove,string add,CancellationToken token,Func<bool> stop){
            string text=s?.Text??left+shown+right;
            string expected=text.Remove(pos,remove).Insert(pos,add);
            Input[] keys=add.Length==0
                ? [new(){type=1,key=8},new(){type=1,key=8,flags=2}]
                : add.SelectMany(c=>new Input[]{new(){type=1,ch=c,flags=4},
                    new(){type=1,ch=c,flags=6}}).ToArray();
            bool moved=s!=null && (pos!=s.Position || remove!=0);
            var current=moved?SelectRange(s!,pos,remove,token,stop):Read(field,pos,beforeSend:true);
            if(current.Text!=text || current.Position!=pos || current.Selected.Length!=remove){
                InputLog.Write(current.Text!=text?"before-send text-changed":"before-send caret-changed");
                throw new IOException();
            }
            if(stop()){
                // Перед Esc успели только выделить диапазон. Снимаем строго
                // собственное выделение, чтобы отмена смогла удалить черновик.
                if(moved)SelectRange(current,left.Length+shown.Length,0,token,()=>false);
                throw new OperationCanceledException();
            }
            // Истечение срока и разрешение первой отправки взаимно исключаются.
            // Поздний ответ UIA не должен обогнать обычную вставку.
            lock(gate){
                if(blocked || token.IsCancellationRequested || Target()!=field.Handles)throw new IOException();
                if(Modified()){
                    if(!moved)throw new OperationCanceledException();
                    throw new IOException();
                }
                delivery=Delivery.Pending;
            }
            Send(keys);
            // Пока редактор обрабатывает пакет клавиш, он может вернуть
            // лишь часть строки. Ждём подтверждения без повторной отправки.
            long deadline=Environment.TickCount64+1400;
            for(int i=0;Environment.TickCount64<deadline;i++){
                token.ThrowIfCancellationRequested();
                if(i!=0)Thread.Sleep(25);
                Snapshot after;
                try{after=ReadOnce(field,pos+add.Length,false);}
                catch(Exception e) when(TemporaryReadError(e)){
                    if(i==0)InputLog.Write("confirmation retry",e);
                    continue;
                }
                if(after.Text==expected && after.Position==pos+add.Length && after.Selected.Length==0){
                    delivery=Delivery.Confirmed;
                    if(i>0)InputLog.Write("confirmation recovered");
                    return after;
                }
            }
            InputLog.Write("confirmation timeout");
            throw new IOException();
        }

        bool Write(string next,Func<bool> stop,CancellationToken token){
            try{
                if(Blocked || next.Any(char.IsControl))return false;
                AtLimit=left.Length+next.Length+right.Length>8192;
                if(AtLimit)return false;
                Snapshot? s=null;
                if(next.Length>shown.Length && next.StartsWith(shown,StringComparison.Ordinal)){
                    // Позиция дописывания известна. Полный снимок нужен один раз,
                    // когда пакет уже готов к отправке.
                    ReadEditor("focus",()=>Focused(field));
                }else{
                    s=Read(field,left.Length+shown.Length);
                    if(!Intact(left,shown,right,s.Text,s.Position,s.Selected)){
                        InputLog.Write(s.Text!=left+shown+right?"draft text-changed":"draft caret-changed");
                        throw new IOException();
                    }
                    if(next==shown){Away=false;return true;}
                }
                if(token.IsCancellationRequested || stop() || Modified())return false;
                while(shown!=next){
                    var edit=NextChange(shown,next);
                    s=Apply(s,left.Length+edit.Start,edit.Remove,edit.Add,token,stop);
                    shown=shown.Remove(edit.Start,edit.Remove).Insert(edit.Start,edit.Add);
                    if(stop() && shown!=next)break;
                }
                if(s!=null && s.Position!=left.Length+shown.Length)
                    SelectRange(s,left.Length+shown.Length,0,token,()=>false);
                Away=false;
                return shown==next;
            }catch(Exception e) when((e is FocusLostException or EditorUnavailableException) && delivery!=Delivery.Pending){
                // Пока отправка не началась, можно дождаться возврата. Следующая
                // попытка заново проверит поле, весь текст, каретку и выделение.
                if(!Away)InputLog.Write("draft suspended",e);
                Away=true;
                return false;
            }catch(OperationCanceledException) when(!token.IsCancellationRequested && delivery!=Delivery.Pending){
                return false;
            }catch(Exception e){
                lock(gate)blocked=true;
                InputLog.Write($"draft blocked delivery={delivery}",e);
                return false;
            }
        }
    }
}
