using System.Runtime.InteropServices;
using System.Windows.Automation;

partial class Dictation {
    // В журнал попадают только этапы, состояния и типы ошибок. Исключения
    // целиком не пишем: провайдер UI Automation может включить в них текст.
    static class InputLog {
        static readonly object gate=new();
        public static string? FileName;

        public static void Write(string state,Exception? error=null){
            if(FileName is not string path)return;
            try{
                lock(gate){
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if(File.Exists(path) && new FileInfo(path).Length>=256*1024)
                        File.Move(path,path+".1",true);
                    string code=error==null?"":$" {error.GetType().Name} 0x{error.HResult:X8}";
                    File.AppendAllText(path,$"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} {state}{code}\n");
                }
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                // Сбой диагностики не должен отменять диктовку.
            }
        }
    }

    sealed class EditorUnavailableException : IOException {}
    static bool TemporaryReadError(Exception error)=>error is EditorUnavailableException
        or ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException;

    // Только чтение в фоновом потоке. Не повторяем Send, Select или вставку.
    static T ReadEditor<T>(string stage,Func<T> read){
        long start=Environment.TickCount64;
        for(int attempt=0;;attempt++){
            try{
                var result=read();
                if(attempt>0)InputLog.Write($"{stage} recovered");
                return result;
            }catch(Exception e) when(TemporaryReadError(e) && attempt<4 && Environment.TickCount64-start<250){
                if(attempt==0)InputLog.Write($"{stage} retry",e);
                Thread.Sleep(50);
            }catch(Exception e) when(TemporaryReadError(e)){
                InputLog.Write($"{stage} unavailable",e);
                throw new EditorUnavailableException();
            }
        }
    }
}
