using static Native;
static class Test {
    internal static void TestTranscript(){
        using var bmp=new Bitmap(600,150);
        using var g=Graphics.FromImage(bmp);
        using var font=new Font("Segoe UI",16,GraphicsUnit.Pixel);
        var t=new Transcript();
        void Step(long ms,string s)=>t.Update(g,font,s,ms);
        Step(0,"Запусти док");Step(430,"Запусти док");
        if(t.Count!=1 || t.Last!="Запусти")throw new Exception("Преждевременный вывод");
        Step(450,"Запусти Docker Compose");Step(880,"Запусти Docker Compose");
        if(t.Count!=2||t.Last!="Docker")throw new Exception("Потеря исправления");
        Step(1320,"Запусти Docker Compose");
        if(t.Last!="Compose")throw new Exception("Потеря последнего слова");
        var text="Запусти Docker Compose"+string.Concat(Enumerable.Repeat(" проверь логи сервера и статус контейнера",9));
        Step(1400,text);Step(2300,text);Step(2450,text);
        if(t.LastLine<3 || t.Scroll<=0 || t.Scroll>=(t.LastLine-2)*23)throw new Exception("Нет плавной прокрутки");
        Step(2700,text);
        long shown=t.ShownAt(t.Count-2);int count=t.Count;
        Step(2800,"Запусти");Step(3250,"Запусти");
        if(t.Count!=count)throw new Exception("Мигание при откате");
        var fixedText="Сейчас "+text;
        Step(3300,fixedText);Step(4200,fixedText);
        if(t.Count!=count+1 || shown!=t.ShownAt(t.Count-2))throw new Exception("Повторная анимация");
    }
    public static int Run(string audio,string log){
        TestTranscript();
        using var form=new Form{Text="Проверка TinyASR",TopMost=true,StartPosition=FormStartPosition.CenterScreen,Width=480,Height=150,BackColor=Color.FromArgb(188,227,247)};
        var a=new TextBox{Dock=DockStyle.Top}; var b=new TextBox{Dock=DockStyle.Bottom};
        form.Controls.AddRange([a,b]);
        using var app=new Dictation(audio,log+".choice");
        app.CheckKeys(log);
        int changes=0;a.TextChanged+=(_,_)=>changes++;
        int rc=3;
        static void Tap(params ushort[] keys){
            Send(keys.Select(k=>new Input{type=1,key=k}).Concat(keys.Reverse().Select(k=>new Input{type=1,key=k,flags=2})).ToArray());
        }
        async Task Hold(bool change,bool escape=false){
            a.Focus();await Task.Delay(350);
            if(GetForegroundWindow()!=form.Handle||Target().focus!=a.Handle||new[]{17,18,16,32}.Any(Down)){
                File.AppendAllText(log,"No focus");form.Close();return;
            }
            void Toggle(){if(change)Tap(17,18,32);else Tap(17,18,16,121);}
            Toggle();
            if(!change&&!escape){
                using var wav=new NAudio.Wave.WaveFileReader(audio);
                byte[] buffer=new byte[wav.WaveFormat.SampleRate/20*wav.WaveFormat.BlockAlign];
                for(int i=0;i<46;i++){
                    int n=wav.Read(buffer,0,buffer.Length);
                    app.MeasureAudio(buffer.AsSpan(0,n));
                    await Task.Delay(52);
                }
                app.CheckPanel(log);
            }
            await Task.Delay(350);
            if(GetForegroundWindow()!=form.Handle){form.Close();return;}
            if(escape)Tap(27);else Toggle();
            if(change){await Task.Delay(70);b.Focus();}
        }
        int count=0;
        app.Completed+=async result=>{
            await Task.Delay(650);
            File.AppendAllText(log,$"State={app.TestStatus} Changes={changes} ASR={result} A={a.Text} B={b.Text}\n");
            if(count++==0 && changes==1 && a.Text==result && result.Contains("Docker Compose")){
                a.Clear();await Hold(true);return;
            }
            if(count==2 && (result.Contains("Docker Compose") || result=="Диктовка отменена") && a.Text=="" && b.Text==""){await Hold(false,true);return;}
            if(count==3 && result=="Диктовка отменена" && a.Text=="" && b.Text=="")rc=0;
            form.Close();
        };
        form.Shown+=async (_,_)=>{await Task.Delay(350);form.Activate();await Hold(false);};
        using var timer=new System.Windows.Forms.Timer{Interval=25000};
        timer.Tick+=(_,_)=>form.Close();timer.Start();
        Application.Run(form);return rc;
    }
}




partial class Dictation {
    internal string TestStatus=>status;
    internal static int TestCopy(){
        const string marker="TinyASR clipboard restoration check";
        if(!Clipboard.ContainsText()||Clipboard.GetText()!=marker)return 4;
        using var panel=new Dictation("test");
        var seq=ClipboardNative.GetClipboardSequenceNumber();
        Clipboard.SetText("TinyASR clipboard second copy");
        panel.RestoreIfUnchanged(seq,new()).GetAwaiter().GetResult();
        if(Clipboard.GetText()!="TinyASR clipboard second copy")return 5;
        Clipboard.Clear();
        return 0;
    }
    internal void CheckKeys(string log){
        if(!SaveShortcut(Keys.Control|Keys.Shift|Keys.F9) || !SaveShortcut(DefaultChord) || SaveShortcut(MouseChord))
            throw new Exception("Ошибка переназначения");
        File.AppendAllText(log,"Keys OK\n");
    }
    internal void CheckPanel(string log){
        using var bitmap=new Bitmap(panelSize.Width,panelSize.Height);
        using var graphics=Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(panelPos,Point.Empty,panelSize,CopyPixelOperation.SourceCopy);
        bitmap.Save(log+".png",System.Drawing.Imaging.ImageFormat.Png);
        File.AppendAllText(log,$"Size={panelSize} Position={panelPos} Peak={bars.Max()} Focus={Target()==target} Draft={live?.Text} Corners={bitmap.GetPixel(0,0)} {bitmap.GetPixel(bitmap.Width-1,bitmap.Height-1)}\n");
    }
}


partial class Dictation {
    // Только визуальная проверка. Не включает микрофон и не отправляет ввод.
    static int Preview(string audio,string log){
        using var panel=new Dictation(audio);
        panel.tick.Stop();panel.StartLive();
        panel.target=Target();
        panel.busy=true;panel.recording=true;panel.start=Environment.TickCount64;
        panel.Status("Говорите",true);
        using var wav=new NAudio.Wave.WaveFileReader(audio);
        byte[] buffer=new byte[wav.WaveFormat.SampleRate/20*wav.WaveFormat.BlockAlign];
        File.AppendAllText(log,$"Engine={NameRust}\n");
        var time=System.Diagnostics.Stopwatch.StartNew();
        float oldScroll=0,delta=0;
        for(int i=0;i<2400;i++){
            int n=wav.Read(buffer,0,buffer.Length);
            if(n==0)break;
            panel.MeasureAudio(buffer.AsSpan(0,n));panel.Animate();
            while(time.ElapsedMilliseconds<(i+1)*50L){
                Application.DoEvents();panel.Animate();Thread.Sleep(10);
                delta=Math.Max(delta,Math.Abs(oldScroll-panel.transcript.Scroll));
                oldScroll=panel.transcript.Scroll;
            }
            if(i==326||i==495)panel.CheckPanel(log+i);
        }
        for(int i=0;i<70;i++){
            Application.DoEvents();panel.Animate();Thread.Sleep(12);
        }
        File.AppendAllText(log,$"Rows={panel.transcript.LastLine+1} Scroll={panel.transcript.Scroll} MaxStep={delta} Last={panel.transcript.Last}\n");
        panel.CheckPanel(log);
        var original=panel.target;File.AppendAllText(log,$"Window={original.window} Foreground={GetForegroundWindow()}");
        return panel.target==Target()?0:1;
    }
}




