using static Native;

partial class Dictation : Form {
    readonly NotifyIcon tray=new(){Icon=SystemIcons.Application,Text="TinyASR • Ctrl + Alt + Пробел"};
    readonly System.Windows.Forms.Timer tick=new(){Interval=25};

    readonly string? fixture;
    Microphone? mic;
    AudioSessions.Ducking? ducking;
    StreamPreview? live;
    CancellationTokenSource? cancellation;
    Task completion=Task.CompletedTask;
    bool exiting,escapeBound;
    string recovery="";
    readonly ToolStripMenuItem recover=new("Скопировать сохранённую фразу"){Enabled=false};
    string folder="";
    (IntPtr window,IntPtr focus) target;
    long start,hideAt;
    volatile bool recording;
    bool busy;
    const int EnterId=7;
    bool enterBound;
    volatile bool cancelled;
    bool TargetChanged()=>!recording && Target()!=target;
    public Action<string>? Completed;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get {var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x80000|0x20|8;return p;}
    }
    public Dictation(string? sample,string? settings=null,bool registerKeys=true){
        choiceFile=settings??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TinyDictation","shortcut.txt");
        fixture=sample;
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
        Size=new Size(390,48);StartPosition=FormStartPosition.Manual;
        

        tray.ContextMenuStrip=new ContextMenuStrip();
        TrayAppearance.Style(tray.ContextMenuStrip);
        if(registerKeys)ConfigureMenu();

        recover.Click+=(_,_)=>{
            try{
                Clipboard.SetText(recovery);
                recovery="";
                recover.Enabled=false;
            }catch(System.Runtime.InteropServices.ExternalException){Status("Буфер обмена занят");}
        };
        tray.ContextMenuStrip.Items.Add(recover);
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("Выход",null,(_,_)=>{
            exiting=true;
            if(!busy)Application.Exit();
            else Cancel();
        });
        tray.Visible=registerKeys;
        tick.Tick+=(_,_)=>{
            if(!busy)ReleaseKeys();
            Animate();
            if(busy && (TargetChanged() || Down(27)))Cancel();
            if(recording)UpdateInline();
            if(recording){
                long now=Environment.TickCount64;
                if(cancelled || now-start>=120000)StopRecord(autoStop:true);
                else if(mic!=null && mic.Pause.Finished(now,live?.Text))StopRecord(afterPause:true);
            }
            if(!busy && hideAt!=0 && Environment.TickCount64>hideAt){ShowWindow(Handle,0);hideAt=0;}
        };
        tick.Start();
    }
    void Cancel(){
        if(cancelled)return;
        InputLog.Write(Target()!=target?"cancel target-changed":"cancel");
        cancelled=true;
        if(cancellation!=null)_=cancellation.CancelAsync();
    }
    void StopRecord(bool autoStop=false,bool afterPause=false){
        if(!recording)return;
        InputLog.Write(afterPause?"stop pause":autoStop?"stop timeout":"stop manual");
        // Выбор поля происходит при втором нажатии, до остановки микрофона и запуска распознавания.
        if(cancelled){completion=Finish(null);return;}
        try{
            var current=Target();
            // По тайм-ауту нельзя автоматически вставлять в новое поле.
            if(current.window==0 || (autoStop && current!=target))Cancel();
            else{
                target=current;
                // После паузы распознаём и при смене окна, но автоматически
                // вставлять разрешено только в исходное поле.
                timedOut=autoStop || afterPause;
                stopField=CaptureAnchor(current);
            }
        }catch(Exception e){completion=Finish(e);return;}
        completion=Finish(null);
    }
    void RestorePlayback(){
        var playback=ducking;
        ducking=null;
        playback?.Dispose();
    }
    void ReleaseKeys(){
        if(!IsHandleCreated)return;
        if(escapeBound && UnregisterHotKey(Handle,2))escapeBound=false;
        // Пока клавиша удерживается, автоповтор не должен отправить вставленный текст.
        if(enterBound && !Down((int)Keys.Enter) && UnregisterHotKey(Handle,EnterId))
            enterBound=false;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && m.WParam==EnterId){
            if(recording)StopRecord();
        }else if(m.Msg==0x312 && configuring){
            hotkeyInDialog?.Invoke(m.WParam==MouseId?MouseChord:shortcut);
        }else if(m.Msg==0x312){
            if(m.WParam==2 && busy)Cancel();
            else if(m.WParam==keyboardId || m.WParam==MouseId){
                if(recording){
                    StopRecord();
                }else if(!busy)BeginRecord();
            }
        }
        base.WndProc(ref m);
    }
    void StartLive(){
        try{live=new StreamPreview();}catch(System.ComponentModel.Win32Exception){live=null;}
    }
    void BeginRecord(){
        if(busy || exiting)return;
        if(!escapeBound)escapeBound=Bind(2,Keys.Escape);
        if(!escapeBound){Notify("Esc занята. Запись недоступна");return;}
        busy=true;
        InputLog.Write("start");
        cancelled=false;
        cancellation=new();
        start=Environment.TickCount64;
        try{
            if(!enterBound)enterBound=Bind(EnterId,Keys.Enter);
            target=Target();
            startField=CaptureAnchor(target);
            folder=Directory.CreateTempSubdirectory("TinyDictation-").FullName;
            StartLive();
            StartInline();
            if(fixture!=null) File.Copy(fixture,Audio);
            else{
                mic=new Microphone();
                ducking=new AudioSessions.Ducking();
                mic.Start(this);
            }
            recording=true;
            Status("Говорите",true);
        }catch(Exception e){completion=Finish(e);}
    }
    string Audio=>Path.Combine(folder,"speech.wav");
    protected override void Dispose(bool disposing){
        if(disposing && enterBound && IsHandleCreated)UnregisterHotKey(Handle,EnterId);
        if(disposing){Cancel();RestorePlayback();}
        if(disposing){live?.Dispose();tick.Dispose();tray.ContextMenuStrip?.Dispose();tray.Dispose();waveIcon.Dispose();if(IsHandleCreated){UnregisterHotKey(Handle,keyboardId);UnregisterHotKey(Handle,MouseId);UnregisterHotKey(Handle,2);}}
        base.Dispose(disposing);
    }
    [STAThread] static int Main(string[] args){
        ApplicationConfiguration.Initialize();
        if(args.Length==2 && args[0]=="--test-ducking"){
            try{return TestDucking(args[1]);}
            catch(Exception e){File.AppendAllText(args[1],e.ToString());return 2;}
        }
        if(args.Length==3 && args[0]=="--test-switch")return TestSwitch(args[1],args[2]);
        using var mutex=new Mutex(true,@"Local\TinyASR-RU-IT-Dictation",out bool first);
        if(!first)return 1;
        try{
            if(args.Length==2 && args[0]=="--copy-test")return TestCopy();
            if(args.Length==3 && args[0]=="--preview")return Preview(args[1],args[2]);
            if(args.Length==3 && args[0]=="--test")return Test.Run(args[1],args[2]);
            foreach(string name in new[]{"tiny-rust.exe","en-ru-uk.tzf","silero_vad.onnx"})
                if(!File.Exists(Path.Combine(EngineDir,name)))
                    throw new FileNotFoundException($"В папке engine отсутствует {name}. Переустановите TinyDictation.");
            using var app=new Dictation(null);
            InputLog.FileName=Path.Combine(Path.GetDirectoryName(app.choiceFile)!,"input.log");
            InputLog.Write("ready");
            app.Status("TinyDictation · "+LabelFor(app.shortcut));
            Application.Run();return 0;
        }catch(Exception e){if(args.Length==0)MessageBox.Show(e.Message,"TinyDictation",MessageBoxButtons.OK,MessageBoxIcon.Error);else File.WriteAllText(args[^1],e.ToString());return 2;}
    }
}
