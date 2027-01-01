// Порог TinyVoice для моно PCM16: sqrt(peak / 9000) >= 0,22.
// Микрофон обновляет время звука, UI отслеживает изменения гипотезы.
sealed class SpeechPause {
    const int DelayMs=1500, VoicePeak=436;
    long lastVoice,lastWords;
    string previous="";

    public void ObservePeak(int peak,long now){
        if(peak>=VoicePeak)Volatile.Write(ref lastVoice,now);
    }

    public bool Finished(long now,string? text){
        if(!string.IsNullOrWhiteSpace(text) && text!=previous){
            previous=text;
            lastWords=now;
        }
        return previous.Length!=0 && now-Math.Max(lastWords,Volatile.Read(ref lastVoice))>=DelayMs;
    }
}
