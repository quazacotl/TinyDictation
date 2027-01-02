partial class Dictation {
    static void CheckShortcutLayout(Dictation panel,Action<string,bool> check){
        using var form=panel.CreateShortcutDialog();
        form.StartPosition=FormStartPosition.Manual;
        form.Location=new Point(-16000,-16000);
        form.ShowInTaskbar=false;
        form.Show();
        static IEnumerable<Control> Children(Control parent){
            foreach(Control item in parent.Controls){
                yield return item;
                foreach(var child in Children(item))yield return child;
            }
        }
        using var larger=new Font(form.Font.FontFamily,form.Font.Size*1.35f);
        foreach(float factor in new[]{1f,1.35f}){
            if(factor>1){
                form.Font=larger;
                panel.hotkeyInDialog!(Keys.Control|Keys.Shift|Keys.Alt|Keys.Space);
            }
            form.PerformLayout();
            var controls=Children(form).Where(c=>c.Visible).ToArray();
            var buttons=controls.OfType<Button>().ToArray();
            check("Кнопки сочетания без обрезки "+factor,buttons.Length==3 &&
                buttons.All(b=>b.Width>=TextRenderer.MeasureText(b.Text,b.Font).Width+6 &&
                    b.Height>=b.Font.Height+6));
            check("Границы окна сочетания "+factor,controls.All(c=>c.Parent!.ClientRectangle.Contains(c.Bounds)));
            check("Инструкция помещается "+factor,controls.OfType<Label>().Where(c=>c.Text.Length>30)
                .All(c=>c.Height>=TextRenderer.MeasureText(c.Text,c.Font,new Size(c.Width,0),TextFormatFlags.WordBreak).Height));
        }
        panel.hotkeyInDialog!(MouseChord);
        check("Конфликт с кнопкой мыши",form.AcceptButton is Button {Enabled:false} &&
            Children(form).OfType<Label>().Any(l=>l.Visible && l.Text.Contains("кнопке мыши")));
        Children(form).OfType<Button>().Single(b=>b.Text=="По умолчанию").PerformClick();
        check("Сброс сочетания",form.AcceptButton is Button {Enabled:true} &&
            Children(form).Any(c=>c.AccessibleName==LabelFor(DefaultChord)));
        form.Close();
        panel.hotkeyInDialog=null;
    }
}
