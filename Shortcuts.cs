using static Native;
partial class Dictation {
    const int MouseId=4;
    int keyboardId=1;
    const Keys DefaultChord=Keys.Control|Keys.Alt|Keys.Space;
    const Keys MouseChord=Keys.Control|Keys.Alt|Keys.Shift|Keys.F10;
    Keys shortcut=DefaultChord;
    bool configuring;
    Action<Keys>? hotkeyInDialog;
    static string LabelFor(Keys key)=>new KeysConverter().ConvertToInvariantString(key)?.Replace("Space","Пробел").Replace("+"," + ")??"";
    bool Bind(int id,Keys chord){
        uint mods=0x4000;
        if(chord.HasFlag(Keys.Control))mods|=2;
        if(chord.HasFlag(Keys.Alt))mods|=1;
        if(chord.HasFlag(Keys.Shift))mods|=4;
        return RegisterHotKey(Handle,id,mods,(uint)(chord&Keys.KeyCode));
    }
    static bool Valid(Keys key){
        int k=(int)(key&Keys.KeyCode);
        return (key&(Keys.Alt|Keys.Control))!=0 && key!=MouseChord &&
            (k==32||k is >=48 and <=57 or >=65 and <=90 or >=112 and <=123);
    }
    void ConfigureMenu(){
        tray.Icon=waveIcon;
        if(File.Exists(choiceFile) && int.TryParse(File.ReadAllText(choiceFile),out int saved) && Valid((Keys)saved))shortcut=(Keys)saved;
        if(!Bind(MouseId,MouseChord))throw new Exception("Сочетание мыши занято: Ctrl + Alt + Shift + F10");
        if(!Bind(keyboardId,shortcut)){
            shortcut=DefaultChord;
            if(!Bind(keyboardId,shortcut))throw new Exception("Сочетание клавиш диктовки занято.");
        }
        var menu=tray.ContextMenuStrip!;
        menu.Items.Add(NameRust).Enabled=false;
        menu.Items.Add("MX Master 3S · нижняя кнопка — диктовка").Enabled=false;
        menu.Items.Add("Нажмите для начала и ещё раз для остановки").Enabled=false;
        menu.Items.Add(new ToolStripSeparator());
        var edit=menu.Items.Add("");
        var draft=new ToolStripMenuItem("Ввод во время речи"){CheckOnClick=true,Checked=inlineEnabled};
        draft.CheckedChanged+=(_,_)=>inlineEnabled=draft.Checked;
        menu.Items.Add(draft);
        void RefreshKeys(){
            edit.Text="Диктовка…     "+LabelFor(shortcut);
            tray.Text="Диктовка · "+LabelFor(shortcut);
        }
        RefreshKeys();
        menu.Opening+=(_,_)=>draft.Enabled=edit.Enabled=!busy&&!configuring;
        void Open(){
            if(busy||configuring)return;
            configuring=true;
            try{KeyDialog();RefreshKeys();}finally{configuring=false;}
        }
        edit.Click+=(_,_)=>Open();
        menu.Items.Add(new ToolStripSeparator());
    }
    bool SaveShortcut(Keys candidate){
        if(!Valid(candidate))return false;
        int old=keyboardId;
        if(candidate==shortcut)return true;
        int other=(old==1?3:1);
        if(!Bind(other,candidate))return false;
        string file=choiceFile;
        try{
            if(Path.GetDirectoryName(file) is {Length:>0} directory)Directory.CreateDirectory(directory);
            File.WriteAllText(file+".tmp",((int)candidate).ToString());
            File.Move(file+".tmp",file,true);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            UnregisterHotKey(Handle,other);return false;
        }
        UnregisterHotKey(Handle,old);
        keyboardId=other;shortcut=candidate;
        return true;
    }
    void KeyDialog(){
        using var form=new Form{Text="Диктовка · сочетание клавиш",FormBorderStyle=FormBorderStyle.FixedDialog,
            StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,MinimizeBox=false,TopMost=true,
            AutoScaleMode=AutoScaleMode.Font,ClientSize=new Size(424,184),KeyPreview=true};
        Keys next=shortcut;
        var info=new Label{Left=16,Top=15,Width=395,Height=43,Text="Нажмите Ctrl или Alt вместе с буквой, цифрой, пробелом или F1–F12. Можно добавить Shift."};
        var value=new Label{Left=16,Top=58,Width=390,Height=38,BorderStyle=BorderStyle.FixedSingle,TextAlign=ContentAlignment.MiddleCenter,Text=LabelFor(next)};
        var warning=new Label{Left=16,Top=102,Width=396,Height=31,ForeColor=Color.Firebrick};
        var reset=new Button{Left=16,Top=137,Width=148,Height=32,Text="По умолчанию"};
        var save=new Button{Left=202,Top=137,Width=98,Height=32,Text="Сохранить"};
        var cancel=new Button{Left=308,Top=137,Width=98,Height=32,Text="Отмена",DialogResult=DialogResult.Cancel};
        form.Controls.AddRange([info,value,warning,reset,save,cancel]);form.CancelButton=cancel;
        void Pick(Keys chord){
            next=chord;value.Text=LabelFor(next);
            save.Enabled=Valid(chord);
            warning.Text=save.Enabled?"":"Это сочетание уже используется в TinyASR.";
        }
        save.Enabled=Valid(next);
        reset.Click+=(_,_)=>Pick(DefaultChord);
        form.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Escape)return;
            if(Valid(e.KeyData)){e.SuppressKeyPress=true;Pick(e.KeyData);}
        };
        save.Click+=(_,_)=>{
            if(SaveShortcut(next))form.Close();
            else warning.Text="Не удалось назначить. Попробуйте другое сочетание.";
        };
        hotkeyInDialog=Pick;
        try{form.ShowDialog();}finally{hotkeyInDialog=null;}
    }
}
