using static Native;

// Изолированная проверка двух окон. Все вставки разрешены только внутри тестовых форм.
partial class Dictation {
    static void CheckInlineDraft(){
        using var bitmap=new Bitmap(600,150);
        using var graphics=Graphics.FromImage(bitmap);
        using var font=new Font("Segoe UI",16,GraphicsUnit.Pixel);
        var transcript=new Transcript();
        string previous="";
        void Step(long ms,string partial){
            transcript.Update(graphics,font,partial,ms);
            var next=transcript.InlineText;
            if(!next.StartsWith(previous,StringComparison.Ordinal))
                throw new Exception($"Повторный ввод черновика на {ms} мс");
            previous=next;
        }
        Step(0,"В течение.");
        Step(320,"В Телеграм.");
        Step(640,"В Телеграме.");
        Step(960,"В Телеграме всё.");
        Step(1400,"В Телеграме всё предложил.");
        Step(1720,"В Телеграме всё предложение.");
        Step(2600,"В Телеграме всё предложение.");
        if(previous!="В Телеграме всё предложение")throw new Exception("Пропуск слов черновика");
        Step(2700,"В Телеграме.");
        Step(3800,"В Телеграме.");
        Step(3900,"В телеграме всё предложение целиком.");
        Step(4900,"В телеграме всё предложение целиком.");
        if(previous!="В Телеграме всё предложение целиком")throw new Exception("Потеря продолжения после отката");
        static void Correct(string draft,string final,int maxRemoved,int maxAdded){
            int removed=0,added=0;
            while(draft!=final){
                var edit=InlineDraft.NextChange(draft,final);
                removed+=edit.Remove;
                added+=edit.Add.Length;
                if(removed>maxRemoved || added>maxAdded || edit.Remove+edit.Add.Length==0)
                    throw new Exception($"Лишняя правка при остановке: удалено {removed}, введено {added}");
                draft=draft.Remove(edit.Start,edit.Remove).Insert(edit.Start,edit.Add);
            }
        }
        Correct("Да но теперь всё предложение снова появляется",
                "Да, но теперь всё предложение снова появляется.",0,2);
        Correct("текст остаётся на месте и дальше", "Текст остаётся на месте и дальше.",1,2);
        Correct("Всё, уже написано", "Всё уже написано",1,0);
        Correct("Первая фраза вторая фраза", "Первая фраза. Вторая фраза.",2,4);
        Correct("Черновик","",8,0);
        Correct("Слово и слово и слово", "Слово, и слово, и слово.",0,3);
        Correct("Пишем текст в середине", "Пишем другой текст в середине",0,7);
        const string left="До ", right="после";
        string shown=InlineDraft.Wrap(left,"слово",right);
        string text=left+shown+right;
        int pos=left.Length+shown.Length;
        bool Matches(string current,int caret,string selected="")=>
            InlineDraft.Intact(left,shown,right,current,caret,selected);
        if(text!="До слово после" || !Matches(text,pos) || Matches(text,pos-1) ||
            Matches(text,pos,"п") || Matches(text+"!",pos) || Matches("До слева после",pos) ||
            InlineDraft.Wrap("До","слово",",")!=" слово" || InlineDraft.Wrap(left,"",right)!="")
            throw new Exception("Ошибка проверки черновика");
    }

    static int TestSwitch(string sample,string log){
        CheckInlineDraft();
        using var first=new Form{Text="TinyDictation · проверка переключения",Width=500,Height=150,StartPosition=FormStartPosition.CenterScreen};
        using var second=new Form{Text="TinyDictation · проверка вставки",Width=490,Height=155,StartPosition=FormStartPosition.CenterScreen};
        var a=new TextBox{Dock=DockStyle.Fill,Multiline=true};
        var b=new RichTextBox{Dock=DockStyle.Fill};
        var view=new Button{Dock=DockStyle.Bottom,Text="Просмотр"};
        first.Controls.Add(a);second.Controls.AddRange([b,view]);
        using var panel=new Dictation(sample,log+".choice",false);
        string result="";
        panel.Completed=value=>result=value;
        int failures=0;
        void Log(string value)=>File.AppendAllText(log,value+"\n");
        void Check(string name,bool ok){
            Log(name+" "+(ok?"OK":"FAIL"));
            if(!ok)failures++;
        }
        async Task SelectField(Form window,Control box){
            window.Show();window.Activate();box.Focus();
            await Task.Delay(150);
            if(Target()!=(window.Handle,box.Handle))throw new Exception("Нет фокуса тестового поля");
        }
        async Task WaitIdle(){
            for(int i=0;i<200&&panel.busy;i++)await Task.Delay(40);
            if(panel.busy)throw new TimeoutException();
        }
        void StopAt(Form window,Control box){
            if(Target()!=(window.Handle,box.Handle))throw new Exception("Потеря фокуса тестового окна");
            panel.StopRecord();
        }
        first.Shown+=async (_,_)=>{
            try{
                await Task.Delay(300);
                for(int i=0;i<40 && GetForegroundWindow()!=first.Handle;i++)await Task.Delay(300);
                await SelectField(first,a);
                Check("codex-process",IsCodex("ChatGPT")&&IsCodex("codex")&&!IsCodex("chrome"));
                await panel.TestEnter(first,a,Check);
                await SelectField(first,a);
                // Проверяем только отображение. Между установкой и сбросом
                // тестового редактора нет записи или отправки ввода.
                panel.target=Target();
                var field=new Field(panel.target,Environment.ProcessId,FieldKind.Editor);
                panel.anchor=Task.FromResult<InlineDraft?>(new InlineDraft(field,"",""));
                panel.Status("Говорите",true);
                var (pos,area,size)=(panel.panelPos,panel.panelArea,panel.panelSize);
                Check("wave-only",panel.mode==PanelMode.Wave && panel.width==48 && panel.height==32 &&
                    pos.Y>=area.Top && pos.Y<area.Top+size.Height && pos.X==area.Left+(area.Width-size.Width)/2 &&
                    Target()==panel.target);
                panel.anchor=null;
                ShowWindow(panel.Handle,0);panel.hideAt=0;
                await SelectField(first,a);
                panel.BeginRecord();
                using(var wave=new NAudio.Wave.WaveFileReader(sample)){
                    var buffer=new byte[1600];
                    int count;
                    while((count=wave.Read(buffer,0,buffer.Length))>0)panel.MeasureAudio(buffer.AsSpan(0,count));
                    panel.MeasureAudio(new byte[32000]);
                }
                var draft=panel.transcript;
                for(int i=0;i<80&&draft.Count==0;i++)await Task.Delay(50);
                Check("preview-before",draft.Count>0);
                await SelectField(second,b);
                await Task.Delay(2700);
                Check("recording-after-switch",panel.recording&&panel.mode==PanelMode.Preview&&panel.hideAt!=0);
                Check("preview-after",draft==panel.transcript&&draft.Count>0);
                if(panel.recording)StopAt(second,b);
                await WaitIdle();
                Check("paste-at-stop",a.TextLength==0&&result.Length>3&&b.Text==result);
                b.Clear();
                const string phrase="Тестовая фраза 753, ещё одна строка.";
                int good=0,single=0;
                for(int i=0;i<6;i++){
                    if(Target()!=(second.Handle,b.Handle))throw new Exception("Потеря фокуса тестового окна");
                    panel.cancelled=false;panel.target=(second.Handle,b.Handle);
                    await panel.PasteOnce(phrase);await Task.Delay(130);
                    if(b.Text==phrase)good++;
                    if(b.TextLength==1)single++;
                    b.Clear();
                }
                Log($"editor full={good}/6 single={single}/6");
                Check("complete-phrase",good==6);
                b.Text="До | после";b.Select(3,1);
                await panel.PasteOnce("Текст с English words");await Task.Delay(130);
                Check("selection",b.Text=="До Текст с English words после");
                b.Clear();
                await SelectField(first,a);
                panel.BeginRecord();await Task.Delay(320);StopAt(first,a);
                second.Activate();b.Focus();
                await WaitIdle();
                Check("late-focus",a.TextLength==0&&b.TextLength==0);
                await SelectField(first,a);
                panel.BeginRecord();
                await SelectField(second,b);
                panel.start=Environment.TickCount64-120001;
                await WaitIdle();
                Check("timeout-after-switch",panel.cancelled&&a.TextLength==0&&b.TextLength==0);
                await SelectField(first,a);
                a.Text="До | после";a.Select(3,1);
                panel.BeginRecord();await Task.Delay(320);
                await SelectField(second,view);
                bool stolen=false;
                void Activated(object? sender,EventArgs e)=>stolen=true;
                first.Activated+=Activated;
                StopAt(second,view);await WaitIdle();
                first.Activated-=Activated;
                Check("background-edit",!stolen&&Target()==(second.Handle,view.Handle)&&
                    result.Length>3&&a.Text=="До "+result+" после"&&b.TextLength==0);
                a.Clear();
                await SelectField(second,b);
                b.Text="До | после";b.Select(3,1);
                panel.BeginRecord();await Task.Delay(320);
                a.ReadOnly=true;
                await SelectField(first,a);
                second.Activated+=Activated;
                StopAt(first,a);await WaitIdle();
                second.Activated-=Activated;
                Check("background-rich",!stolen&&Target()==(first.Handle,a.Handle)&&
                    result.Length>3&&b.Text=="До "+result+" после"&&a.TextLength==0);
                b.Clear();a.Clear();a.ReadOnly=false;
                await SelectField(first,a);
                panel.BeginRecord();await Task.Delay(320);
                await SelectField(second,view);StopAt(second,view);
                a.ReadOnly=true;await WaitIdle();
                Check("source-locked",a.TextLength==0&&b.TextLength==0);
                a.ReadOnly=false;
                await SelectField(first,a);
                panel.BeginRecord();await Task.Delay(320);
                await SelectField(second,view);StopAt(second,view);
                b.Focus();await WaitIdle();
                Check("late-editor",a.TextLength==0&&b.TextLength==0);
                using(var temp=new Form()){
                    var box=new TextBox();
                    temp.Controls.Add(box);
                    await SelectField(temp,box);
                    panel.BeginRecord();await Task.Delay(320);
                    await SelectField(second,view);temp.Close();
                    StopAt(second,view);await WaitIdle();
                    Check("closed-source",result=="Исходное поле недоступно"&&b.TextLength==0);
                }
            }catch(Exception e){Log(e.ToString());failures++;}
            finally{
                if(panel.recording){panel.cancelled=true;panel.StopRecord();}
                first.Close();
            }
        };
        Application.Run(first);
        return failures==0?0:3;
    }
}
