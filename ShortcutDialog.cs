partial class Dictation {
    Form CreateShortcutDialog(){
        var form=new Form{
            Text="TinyDictation",Icon=waveIcon,FormBorderStyle=FormBorderStyle.FixedDialog,
            StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,MinimizeBox=false,
            TopMost=true,KeyPreview=true,ShowInTaskbar=false,BackColor=TrayAppearance.Surface,
            ForeColor=TrayAppearance.Text,AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,
            AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink
        };
        form.HandleCreated+=(_,_)=>TrayAppearance.ApplyWindowStyle(form);
        form.SuspendLayout();
        int Scale(int n)=>form.LogicalToDeviceUnits(n);
        var keyFont=new Font("Segoe UI Semibold",11);
        var titleFont=new Font("Segoe UI Semibold",14);
        form.Disposed+=(_,_)=>{keyFont.Dispose();titleFont.Dispose();};
        var body=new TableLayoutPanel{
            ColumnCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            MinimumSize=new Size(Scale(390),0),
            Margin=Padding.Empty,Padding=new Padding(Scale(18),Scale(14),Scale(18),Scale(16))
        };
        var title=new Label{
            AutoSize=true,Text="Сочетание клавиш",Font=titleFont,
            Margin=new Padding(0,0,0,6)
        };
        var info=new Label{
            AutoSize=true,ForeColor=TrayAppearance.Muted,Margin=Padding.Empty,
            Text="Нажмите Ctrl или Alt вместе с буквой, цифрой, пробелом\nили клавишей F1–F12. Можно добавить Shift."
        };
        var keys=new FlowLayoutPanel{
            AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,
            Anchor=AnchorStyles.None,Margin=new Padding(0,Scale(17),0,Scale(17))
        };
        var warning=new Label{
            AutoSize=true,Visible=false,ForeColor=Color.FromArgb(255,165,165),
            Margin=new Padding(0,0,0,14)
        };
        var reset=TrayAppearance.MakeButton("По умолчанию");
        var save=TrayAppearance.MakeButton("Сохранить",true);
        var cancel=TrayAppearance.MakeButton("Отмена");
        foreach(var button in new[]{reset,save,cancel})button.Padding=new Padding(Scale(8),Scale(3),Scale(8),Scale(3));
        var actions=new TableLayoutPanel{
            ColumnCount=4,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            Dock=DockStyle.Fill,Margin=Padding.Empty
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        reset.Margin=cancel.Margin=Padding.Empty;
        save.Margin=new Padding(Scale(22),0,Scale(6),0);
        actions.Controls.Add(reset,0,0);
        actions.Controls.Add(save,2,0);
        actions.Controls.Add(cancel,3,0);
        body.Controls.AddRange([title,info,keys,warning,actions]);
        form.Controls.Add(body);
        form.CancelButton=cancel;
        cancel.DialogResult=DialogResult.Cancel;
        form.AcceptButton=save;

        Keys next=shortcut;
        void Pick(Keys chord){
            next=chord;
            keys.SuspendLayout();
            while(keys.Controls.Count>0)keys.Controls[0].Dispose();
            string label=LabelFor(chord);
            keys.AccessibleName=label;

            foreach(string part in label.Split(" + ")){
                if(keys.Controls.Count!=0)keys.Controls.Add(new Label{
                    Text="+",AutoSize=true,Anchor=AnchorStyles.None,ForeColor=TrayAppearance.Muted,
                    Margin=new Padding(Scale(7),0,Scale(7),0)
                });
                var key=new Label{
                    Text=part,AutoSize=true,BackColor=Color.FromArgb(45,59,77),
                    Font=keyFont,ForeColor=TrayAppearance.Accent,
                    Padding=new Padding(Scale(12),Scale(7),Scale(12),Scale(7)),Margin=Padding.Empty
                };

                TrayAppearance.RoundCorners(key);
                keys.Controls.Add(key);
            }
            keys.ResumeLayout(true);
            save.Enabled=Valid(chord);
            warning.Text="Это сочетание уже назначено кнопке мыши.";
            warning.Visible=!save.Enabled;
        }
        reset.Click+=(_,_)=>Pick(DefaultChord);
        form.KeyDown+=(_,e)=>{
            if(Valid(e.KeyData)){e.SuppressKeyPress=true;Pick(e.KeyData);}
        };
        save.Click+=(_,_)=>{
            if(SaveShortcut(next))form.Close();
            else{
                warning.Text="Не удалось сохранить. Выберите другое сочетание.";
                warning.Visible=true;
            }
        };
        form.ResumeLayout(true);
        Pick(next);
        hotkeyInDialog=Pick;
        return form;
    }

    void KeyDialog(){
        using var form=CreateShortcutDialog();
        try{form.ShowDialog();}finally{hotkeyInDialog=null;}
    }
}
