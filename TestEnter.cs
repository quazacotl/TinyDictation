using static Native;

partial class Dictation {
    async Task TestEnter(Form form,TextBox editor,Action<string,bool> check){
        using var submit=new Button{Text="Отправить",Dock=DockStyle.Bottom};
        int sent=0,shiftEnter=0;
        submit.Click+=(_,_)=>{sent++;editor.Focus();};
        form.Controls.Add(submit);
        form.AcceptButton=submit;
        void OnKey(object? sender,KeyEventArgs e){
            if(e.KeyData!=(Keys.Shift|Keys.Enter))return;
            shiftEnter++;
            e.SuppressKeyPress=true;
        }
        editor.KeyDown+=OnKey;
        void Press(params ushort[] keys){
            // Обе тестовые формы и панель работают в одном потоке WinForms.
            if(IsHandleCreated && GetForegroundWindow()==Handle){form.Activate();editor.Focus();}
            if(Target()!=(form.Handle,editor.Handle))throw new Exception($"Потерян фокус редактора, своё окно={Native.Pid(Target().window)==Environment.ProcessId}");
            if(new[]{13,16,17,18,91,92}.Any(Down))throw new Exception("Клавиша уже нажата");
            Send(keys.Select(k=>new Input{type=1,key=k})
                .Concat(keys.Reverse().Select(k=>new Input{type=1,key=k,flags=2})).ToArray());
        }
        try{
            await Task.Delay(150);
            Press(13);await Task.Delay(100);
            check("enter-idle",sent==1);
            editor.Text="До | после";editor.Select(3,1);
            BeginRecord();await Task.Delay(320);
            editor.AcceptsReturn=true;
            Press(16,13);await Task.Delay(100);
            editor.AcceptsReturn=false;
            check($"shift-enter (recording={recording}, shift={shiftEnter}, sent={sent})",recording && shiftEnter==1 && sent==1);
            Press(13);Press(13);
            for(int i=0;i<200 && busy && (i<15||!recording);i++)await Task.Delay(40);
            check($"enter-stop (sent={sent}, length={editor.TextLength})",!busy && sent==1 && editor.Text.StartsWith("До ") &&
                editor.Text.EndsWith(" после") && editor.TextLength>15);
            if(busy)throw new Exception("Enter не остановил диктовку");
            Press(13);await Task.Delay(100);
            check("enter-restored",sent==2);
            BeginRecord();await Task.Delay(250);
            Press(27);await Task.Delay(150);
            Press(13);await Task.Delay(100);
            check("enter-after-escape",!busy && sent==3);
        }finally{
            form.AcceptButton=null;
            editor.KeyDown-=OnKey;
            editor.Clear();
        }
    }
}
