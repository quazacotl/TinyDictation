using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

partial class Dictation {
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint hwnd,nint screen,ref Point pos,ref Size size,nint src,ref Point origin,int key,ref int blend,int flags);
    [DllImport("user32.dll")] static extern int SetWindowLong(nint hwnd,int index,int value);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    string status="";
    readonly float[] levels=new float[5];
    readonly float[] bars=new float[5];
    int peak;
    long nextFrame,nextRaise;
    Size panelSize;
    Transcript transcript=new();
    enum PanelMode { Notice, Preview, Wave }
    PanelMode mode;
    float width,height;
    Point panelPos;
    static readonly Color accent=TrayAppearance.Accent;

    // Уровень звука из тех же 16-битных отсчётов, которые получает распознаватель.
    internal void MeasureAudio(ReadOnlySpan<byte> data)=>MeasureAudio(data,live);
    int MeasureAudio(ReadOnlySpan<byte> data,StreamPreview? preview){
        preview?.Add(data);
        int value=0;
        foreach(short sample in MemoryMarshal.Cast<byte,short>(data))value=Math.Max(value,Math.Abs((int)sample));
        Interlocked.Exchange(ref peak,value);
        return value;
    }
    void Raise(){
        Native.SetWindowPos(Handle,-1,panelPos.X,panelPos.Y,panelSize.Width,panelSize.Height,0x10|0x40|0x200);
        nextRaise=Environment.TickCount64+200;
    }
    Rectangle panelArea;
    PanelMode RecordingMode(long now){
        if(live?.Unavailable==true || anchor==null || Native.Target()!=target)return PanelMode.Preview;
        // До ответа UI Automation показываем значок, чтобы панель не мигала.
        if(!anchor.IsCompleted)return now-start<650?PanelMode.Wave:PanelMode.Preview;
        return anchor.IsCompletedSuccessfully && anchor.Result is {Blocked:false,AtLimit:false,Away:false}
            ? PanelMode.Wave : PanelMode.Preview;
    }
    void PlacePanel(Rectangle a){
        // Щелчок по волне не должен попадать в заголовок или вкладку под ней.
        // Большая панель по-прежнему пропускает мышь. WS_EX_NOACTIVATE сохраняется.
        const int exStyle=-20, transparent=0x20;
        int style=GetWindowLong(Handle,exStyle);
        int desired=mode==PanelMode.Wave?style&~transparent:style|transparent;
        if(style!=desired)SetWindowLong(Handle,exStyle,desired);
        if(a.Width<=16 || a.Height<=0)a=SystemInformation.WorkingArea;
        if(hideAt==0||a!=panelArea)Native.SetWindowPos(Handle,-1,a.Left+a.Width/2,a.Bottom-150,1,1,0x10|0x200);
        panelArea=a;
        float scale=DeviceDpi/96f;
        (width,height)=mode switch {
            PanelMode.Wave=>(48f,32f),
            PanelMode.Preview=>(576f,122f),
            _=>(NoticeWidth(),56f)
        };
        scale=Math.Min(scale,(a.Width-16)/width);
        panelSize=new Size((int)Math.Round(width*scale),(int)Math.Round(height*scale));
        int y=mode==PanelMode.Wave?a.Top+(int)(8*scale):a.Bottom-panelSize.Height-(int)(64*scale);
        panelPos=new Point(a.Left+(a.Width-panelSize.Width)/2,y);
    }
    float NoticeWidth(){
        using var font=new Font("Segoe UI Semibold",14,GraphicsUnit.Pixel);
        int length=TextRenderer.MeasureText(status,font,Size.Empty,TextFormatFlags.NoPrefix).Width;
        return Math.Clamp(length+84,240,576);
    }
    void Status(string text,bool live=false){
        status=text;
        if(live){
            mode=RecordingMode(Environment.TickCount64);
            transcript=new();
        }else if(!busy || text!="Распознаю…")mode=PanelMode.Notice;
        PlacePanel(Screen.FromHandle(target.window==0?Native.GetForegroundWindow():target.window).WorkingArea);
        if(live){Array.Clear(levels);Array.Clear(bars);peak=0;}
        hideAt=Environment.TickCount64+2600;
        DrawPanel();Raise();
    }
    void Animate(){
        if(hideAt==0)return;
        long now=Environment.TickCount64;
        if(now>=nextRaise){
            if(recording){
                nint h=Native.GetForegroundWindow();
                if(h!=0){
                    var area=Screen.FromHandle(h).WorkingArea;
                    var nextMode=RecordingMode(now);
                    if(area!=panelArea || mode!=nextMode){
                        mode=nextMode;
                        PlacePanel(area);
                    }
                }
            }
            Raise();
        }
        if(!busy || now<nextFrame)return;
        nextFrame=now+23;
        Array.Copy(levels,1,levels,0,4);
        levels[4]=Math.Clamp((float)(Math.Log10(Math.Max(1,Interlocked.Exchange(ref peak,0))/32768.0)*.43+1.12),0,1);
        for(int i=0;i<5;i++){
            float v=recording?levels[i]*(1-.19f*Math.Abs(i-2)):.28f+.24f*MathF.Sin((now-start)*.009f-i*.95f);
            bars[i]+=(v-bars[i])*(v>bars[i]?.84f:.44f);
        }
        if(recording)transcript.Advance(live?.Text??"",now);
        DrawPanel();
    }
    void DrawPanel(){
        using var bitmap=new Bitmap(panelSize.Width,panelSize.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bitmap)){
            g.ScaleTransform(panelSize.Width/width,panelSize.Height/height);
            g.Clear(Color.Transparent);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using var shape=new GraphicsPath();
            bool preview=mode==PanelMode.Preview;
            bool wave=mode==PanelMode.Wave;
            float d=preview?44f:height-1.2f;
            shape.AddArc(.6f,.6f,d,d,180,90);
            shape.AddArc(width-d-.6f,.6f,d,d,270,90);
            shape.AddArc(width-d-.6f,height-d-.6f,d,d,0,90);
            shape.AddArc(.6f,height-d-.6f,d,d,90,90);
            shape.CloseFigure();
            using var tint=new LinearGradientBrush(new Point(0,0),new Point(0,(int)height),Color.FromArgb(249,39,48,62),Color.FromArgb(252,TrayAppearance.Surface));
            using var rim=new Pen(Color.FromArgb(82,255,255,255),1);
            g.FillPath(tint,shape);g.DrawPath(rim,shape);
            var color=wave && !recording?TrayAppearance.Muted:accent;
            using var stroke=new Pen(color,preview?2.8f:3.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
            float cy=preview?22:height/2;
            for(int i=0;i<5;i++){
                float h=mode==PanelMode.Notice?new[]{4,8,11,6,3}[i]:1+9*bars[i];
                float x=wave?12+6*i:preview?24+4.8f*i:20+5.8f*i;
                g.DrawLine(stroke,x,cy-h,x,cy+h);
            }
            long now=Environment.TickCount64;
            if(!wave){
                using var body=new Font("Segoe UI",16,GraphicsUnit.Pixel);
                if(preview)transcript.Layout(g,body,now);
                DrawText(g,body,rim,now);
            }
        }
        Present(Handle,bitmap,panelPos);
    }
    void DrawText(Graphics g,Font body,Pen rim,long now){
        using var font=new Font("Segoe UI Semibold",mode==PanelMode.Preview?13:14,GraphicsUnit.Pixel);
        using var muted=new SolidBrush(TrayAppearance.Muted);
        using var format=new StringFormat{LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        if(mode==PanelMode.Notice){
            g.DrawString(status,font,Brushes.White,new RectangleF(58,0,width-76,56),format);
        }else{
            string heading=recording?(live?.Unavailable==true?"Без предпросмотра":"TinyDictation"):status;
            if(recording && inline?.Touched==true && (inline.Away || Native.Target()!=target))
                heading="Вернитесь в исходное поле для завершения";
            else if(recording)
                heading+=enterBound?"   ·   Enter — вставить":"   ·   Enter недоступен";
            g.DrawString(heading,font,muted,new RectangleF(55,0,350,44),format);
            format.Alignment=StringAlignment.Center;
            var time=TimeSpan.FromMilliseconds(now-start);
            g.DrawString($"{(int)time.TotalMinutes:00}:{time.Seconds:00}",font,muted,new RectangleF(458,0,50,44),format);
            using var key=new GraphicsPath();
            key.AddArc(517,12,10,10,180,90);key.AddArc(544,12,10,10,270,90);
            key.AddArc(544,22,10,10,0,90);key.AddArc(517,22,10,10,90,90);key.CloseFigure();
            g.DrawPath(rim,key);
            using var small=new Font("Segoe UI",11,GraphicsUnit.Pixel);
            g.DrawString("Esc",small,muted,new RectangleF(517,0,37,44),format);
            if(transcript.Count==0)g.DrawString("Говорите…",body,muted,22,42,StringFormat.GenericTypographic);
            else transcript.Draw(g,body,now);
        }
    }
    static bool Present(nint window,Bitmap bitmap,Point position){
        var dc=CreateCompatibleDC(0);var bmp=bitmap.GetHbitmap(Color.FromArgb(0));var old=SelectObject(dc,bmp);
        var size=bitmap.Size;
        Point origin=default;int blend=0x01ff0000;
        bool ok=UpdateLayeredWindow(window,0,ref position,ref size,dc,ref origin,0,ref blend,2);
        SelectObject(dc,old);DeleteObject(bmp);DeleteDC(dc);
        return ok;
    }
}




