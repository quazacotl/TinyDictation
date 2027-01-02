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
        CreateMenu();
        tray.MouseClick+=(_,e)=>{
            if(e.Button==MouseButtons.Left && !tray.ContextMenuStrip!.Visible)
                tray.ContextMenuStrip.Show(Cursor.Position);
        };
    }
    void CreateMenu(){
        var menu=tray.ContextMenuStrip!;
        var title=new ToolStripMenuItem("TinyDictation"){Enabled=false,Font=new Font(menu.Font,FontStyle.Bold)};
        var headingFont=title.Font;
        title.Disposed+=(_,_)=>headingFont.Dispose();
        menu.Items.Add(title);
        menu.Items.Add("MX Master 3S · нижняя кнопка для диктовки").Enabled=false;
        menu.Items.Add(new ToolStripSeparator());
        var edit=new ToolStripMenuItem("Сочетание клавиш…");
        menu.Items.Add(edit);
        var draft=new ToolStripMenuItem("Ввод во время речи"){CheckOnClick=true,Checked=inlineEnabled};
        draft.CheckedChanged+=(_,_)=>inlineEnabled=draft.Checked;
        menu.Items.Add(draft);
        void RefreshKeys(){
            edit.ShortcutKeyDisplayString=LabelFor(shortcut);
            tray.Text="TinyDictation · "+LabelFor(shortcut);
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
}
