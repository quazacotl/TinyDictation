use std::io::{self, Read, Write};
use tinyasr::{Files, Models, Options, Session, Event, Transcription, Word};

fn text(words:&[Word])->String {
    words.iter().map(|w|w.text.as_str()).collect::<Vec<_>>().join(" ").replace(['\n','\r']," ")
}
fn run()->Result<(),String>{
    let mut m=Models::load(Files{asr:&std::fs::read("en-ru-uk.tzf").unwrap(),vad:&std::fs::read("silero_vad.onnx").unwrap()})?;
    m.set_threads(4);
    let mut input=io::stdin().lock();
    let mut buf=[0u8;10240];
    let mut session=Session::new(&m,"ru",Options{beam:1,..Default::default()})?;
    let mut all=Vec::new();
    let mut done=Vec::new();
    let live=std::env::args().nth(1).as_deref()==Some("stream");
    loop {
        let mut len=0;
        while len<buf.len(){
            let n=input.read(&mut buf[len..]).unwrap();
            if n==0{break;}
            len+=n;
        }
        if len==0 {break;}
        let pcm:Vec<f32>=buf[..len].chunks_exact(2).map(|p|i16::from_le_bytes([p[0],p[1]]) as f32/32768.).collect();
        all.extend_from_slice(&pcm);
        if live {
            for event in session.push(&pcm){
                let mut current=done.clone();
                match event{
                    Event::Commit(words)=>{done.extend(words);current=done.clone();}
                    Event::Partial{open,tail}=>{current.extend(open);current.extend(tail);}
                    Event::Replace(words)=>{done=words;current=done.clone();}
                    _=>continue
                }
                if !current.is_empty(){println!("partial_text={}",text(&current));io::stdout().flush().unwrap();}
            }
        }
    }
    let mut file=Transcription::new(&m,"ru",1)?;
    file.push(&all);file.finish();
    let words=file.flatten().collect::<Vec<Word>>();
    println!("text_output={}",text(&words));
    Ok(())
}
fn main(){
    std::thread::Builder::new().stack_size(16*1024*1024).spawn(||run().unwrap()).unwrap().join().unwrap();
}
