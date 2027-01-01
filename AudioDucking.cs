using System.Runtime.InteropServices;

static partial class AudioSessions {
    // Уровень хранится для конкретного сеанса, даже если пользователь сменит устройство вывода.
    internal sealed class Ducking : IDisposable {
        const float Factor=0.2f;
        readonly List<(ISimpleAudioVolume volume,float original,float lowered)> changed=new();
        Guid context=Guid.NewGuid();

        internal Ducking(int? onlyProcess=null){
            try{
                foreach(var (session,pid,state) in AppSessions()){
                    if(state!=1 || (onlyProcess.HasValue && pid!=onlyProcess.Value))continue;
                    try{
                        var volume=(ISimpleAudioVolume)session;
                        volume.GetMute(out bool muted);
                        if(muted)continue;
                        volume.GetMasterVolume(out float level);
                        if(level<=0)continue;
                        float lowered=level*Factor;
                        volume.SetMasterVolume(lowered,ref context);
                        changed.Add((volume,level,lowered));
                    }catch(Exception e) when(Unavailable(e)){
                        // Закрытие одного проигрывателя не должно помешать остальным.
                    }
                }
            }catch(Exception e) when(Unavailable(e)){
                // Микрофон может работать и без устройства воспроизведения.
            }
        }

        static bool Unavailable(Exception e)=>e is COMException or InvalidCastException
            or InvalidComObjectException or UnauthorizedAccessException or System.IO.FileNotFoundException;

        public void Dispose(){
            foreach(var (volume,original,lowered) in changed){
                try{
                    volume.GetMasterVolume(out float current);
                    // Сохраняем сделанное во время записи ручное изменение громкости.
                    if(Math.Abs(current-lowered)<0.00001f)
                        volume.SetMasterVolume(original,ref context);
                }catch(Exception e) when(Unavailable(e)){
                    // Сеанс или устройство уже отключены.
                }
            }
            changed.Clear();
        }
    }
}
