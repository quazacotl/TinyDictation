using System.Drawing.Drawing2D;
using System.Drawing.Text;

// Разметка остаётся привязана к началу фразы. Новые слова двигают окно только по вертикали.
sealed class Transcript {
    const int LineHeight=23, Lines=3;
    const float Room=532;
    record Token(string Text,long Since);
    record Piece(string Text,float X,int Line,long Shown);
    readonly List<Token> draft=new();
    readonly List<Piece> visible=new();
    string previous="";
    float scroll,from,to;
    long motion;
    int stable;
    long changed;
    internal long ShownAt(int i)=>visible[i].Shown;
    readonly List<string> inserted=new();
    int laidOut,aligned;
    internal string InlineText {get;private set;}="";
    internal float Scroll=>scroll;
    internal int Count=>visible.Count;
    internal string Last=>visible.Count==0?"":visible[^1].Text;
    internal int LastLine=>visible.Count==0?0:visible[^1].Line;

    static readonly char[] punctuation=".,!?:;…".ToCharArray();
    static string Key(string s)=>s.TrimEnd(punctuation);
    void Receive(string value,long now){
        if(previous==value)return;
        previous=value;changed=now;
        var words=value.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        int same=0;
        while(same<Math.Min(draft.Count,words.Length)&&draft[same].Text==words[same])same++;
        // Если модель исправила начало, сохраняем время появления совпадающего хвоста.
        int tail=0;
        while(tail<Math.Min(draft.Count,words.Length)-same &&
              draft[^(tail+1)].Text==words[^(tail+1)])tail++;
        draft.RemoveRange(same,draft.Count-same-tail);
        for(int i=same;i<words.Length-tail;i++)draft.Insert(i,new(words[i],now));
        stable=Math.Min(stable,same);
        aligned=Math.Min(aligned,same);
    }

    internal void Update(Graphics g,Font font,string value,long now){
        Advance(value,now);
        Layout(g,font,now);
    }

    internal void Advance(string value,long now){
        Receive(value,now);
        int ready=stable;
        while(ready<draft.Count){
            int wait=ready==draft.Count-1?820:390;
            if(now-draft[ready].Since<wait)break;
            ready++;
        }
        // Не стираем конец фразы из-за промежуточного отката декодера.
        if(ready>stable && (ready>=visible.Count || (ready==draft.Count && now-changed>=950))){
            int oldCount=visible.Count;
            int suffix=0;
            while(suffix<Math.Min(oldCount,ready)-stable &&
                  Key(visible[oldCount-1-suffix].Text)==Key(draft[ready-1-suffix].Text))suffix++;
            var next=new List<Piece>();
            for(int i=stable;i<ready;i++){
                long shown=i>=ready-suffix?visible[oldCount-ready+i].Shown:
                    i<oldCount?visible[i].Shown:now+Math.Min(120,36*(i-oldCount));
                next.Add(new(draft[i].Text,0,0,shown));
            }
            laidOut=Math.Min(laidOut,stable);
            if(visible.Count>stable)visible.RemoveRange(stable,visible.Count-stable);
            visible.AddRange(next);
            stable=ready;
            AppendStable();
        }
    }

    void AppendStable(){
        if(stable<=inserted.Count)return;
        // Изменение границ слов делает старый индекс ненадёжным. Если начало
        // не совпало, ждём согласованного продолжения или финальной правки.
        for(int i=aligned;i<inserted.Count;i++)
            if(!visible[i].Text.AsSpan().TrimEnd(punctuation)
                .Equals(inserted[i].AsSpan(),StringComparison.OrdinalIgnoreCase))return;
        string extra=Key(string.Join(" ",visible.Skip(inserted.Count).Select(p=>p.Text))).TrimEnd();
        if(extra.Length==0)return;
        if(InlineText.Length>0)InlineText+=" "+extra;
        else InlineText=extra;
        while(inserted.Count<stable)inserted.Add(Key(visible[inserted.Count].Text));
        aligned=inserted.Count;
    }

    internal void Layout(Graphics g,Font font,long now){
        if(laidOut<visible.Count){
            using var fmt=StringFormat.GenericTypographic;
            fmt.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
            float Measure(string s)=>g.MeasureString(s,font,10000,fmt).Width;
            int line=0;float x=0;
            if(laidOut>0){
                Piece last=visible[laidOut-1];line=last.Line;x=last.X+Measure(last.Text+" ");
            }
            for(;laidOut<visible.Count;laidOut++){
                var word=visible[laidOut];
                if(x>0 && x+Measure(word.Text)>Room){line++;x=0;}
                visible[laidOut]=word with {X=x,Line=line};
                x+=Measure(word.Text+" ");
            }
            float target=Math.Max(0,line+1-Lines)*LineHeight;
            if(target!=to){from=scroll;to=target;motion=now;}
        }
        float t=Math.Clamp((now-motion)/300f,0,1);
        scroll=from+(to-from)*t*t*(3-2*t);
    }

    internal void Draw(Graphics g,Font font,long now){
        var saved=g.Save();
        g.SetClip(new RectangleF(22,41,Room+2,Lines*LineHeight));
        g.TextRenderingHint=TextRenderingHint.AntiAlias;
        using var fmt=StringFormat.GenericTypographic;
        foreach(var word in visible){
            float y=word.Line*LineHeight-scroll;
            if(y<=-LineHeight||y>=Lines*LineHeight)continue;
            float t=Math.Clamp((now-word.Shown)/185f,0,1);
            float alpha=t*t*(3-2*t)*Math.Clamp((y+LineHeight)/LineHeight,0,1);
            using var ink=new SolidBrush(Color.FromArgb((int)(255*alpha),249,248,251));
            g.DrawString(word.Text,font,ink,22+word.X,42+y,fmt);
        }
        g.Restore(saved);
    }
}
