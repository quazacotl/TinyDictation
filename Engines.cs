using System.Diagnostics;
using System.Text;
using System.Threading.Channels;
using NAudio.Wave;

partial class Dictation {
    static readonly string EngineDir=Path.Combine(AppContext.BaseDirectory,"engine");
    const string NameRust="TinyASR RU-IT · Rust";
    readonly string choiceFile;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(nint icon);
    static Icon WaveIcon(){
        using var bitmap=new Bitmap(64,64);
        using var g=Graphics.FromImage(bitmap);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var bg=new SolidBrush(Color.FromArgb(36,32,42));
        g.FillEllipse(bg,0,0,64,64);
        using var pen=new Pen(accent,6){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
        int[] heights=[6,12,18,10,5];
        for(int i=0;i<5;i++)g.DrawLine(pen,12+i*10,32-heights[i],12+i*10,32+heights[i]);
        var h=bitmap.GetHicon();
        try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
    }
    readonly Icon waveIcon=WaveIcon();
    internal static ProcessStartInfo NativeInfo(bool stream){
        return new ProcessStartInfo(Path.Combine(EngineDir,"tiny-rust.exe")){
            WorkingDirectory=EngineDir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,ArgumentList={stream?"stream":"file"}};
    }
    Task<string> Recognize(CancellationToken cancel){
        string path=Audio;
        // Если ОС задержит даже завершение процесса, не удерживаем клавиши.
        return Task.Run(()=>RunEngine(NativeInfo(false),path,cancel),cancel)
            .WaitAsync(TimeSpan.FromSeconds(62),cancel);
    }

    static async Task<string> RunEngine(ProcessStartInfo info,string path,CancellationToken cancel){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(60000);
        var token=timeout.Token;
        token.ThrowIfCancellationRequested();
        using var proc=Process.Start(info)!;
        // Анонимный канал Windows может заблокироваться ещё на записи PCM.
        // Закрываем процесс также при отмене до WaitForExitAsync.
        void Stop(){
            try{if(!proc.HasExited)proc.Kill(true);}
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        }
        using var registration=token.Register(Stop);
        var stdout=proc.StandardOutput.ReadToEndAsync(token);
        try{
            using(var wav=new WaveFileReader(path))
                await wav.CopyToAsync(proc.StandardInput.BaseStream,token).ConfigureAwait(false);
            proc.StandardInput.Close();
            await proc.WaitForExitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(proc.ExitCode!=0)throw new IOException("Ошибка движка диктовки");
            return (await stdout.ConfigureAwait(false)).Split('\n').LastOrDefault(x=>x.StartsWith("text_output="))?[12..]
                ?? throw new IOException("Нет ответа от движка");
        }catch(Exception) when(cancel.IsCancellationRequested){
            throw new OperationCanceledException(cancel);
        }catch(Exception) when(token.IsCancellationRequested){
            throw new IOException("Движок не ответил за минуту");
        }finally{Stop();}
    }
}

sealed class StreamPreview : IDisposable {
    readonly Process worker;
    readonly Channel<byte[]> queue=Channel.CreateBounded<byte[]>(160);
    volatile bool closed;
    public bool Unavailable=>closed;
    volatile string draft="";
    public string Text=>draft;
    public StreamPreview(ProcessStartInfo? info=null){
        worker=Process.Start(info??Dictation.NativeInfo(true))!;
        worker.OutputDataReceived+=(_,e)=>{
            const string prefix="partial_text=";
            if(e.Data?.StartsWith(prefix)!=true)return;
            string part=e.Data[prefix.Length..];
            draft=part;
        };
        try{
            worker.BeginOutputReadLine();
            _=Pump(worker.StandardInput.BaseStream);
        }catch{Dispose();throw;}
    }
    async Task Pump(Stream input){
        try{
            await foreach(var block in queue.Reader.ReadAllAsync().ConfigureAwait(false))
                await input.WriteAsync(block).ConfigureAwait(false);
        }catch(Exception e) when(e is IOException or ObjectDisposedException){}
        finally{Complete();}
    }
    void Complete(){
        closed=true;
        queue.Writer.TryComplete();
    }
    public void Add(ReadOnlySpan<byte> data){
        if(!closed && !queue.Writer.TryWrite(data.ToArray()))Complete();
    }
    public void Dispose(){
        Complete();
        try{if(!worker.HasExited)worker.Kill();}
        catch(InvalidOperationException){}
        finally{worker.Dispose();}
    }
}
