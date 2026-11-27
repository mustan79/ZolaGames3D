const dialog=document.getElementById('howto-dialog');
let continuation=null,focus=null;
const data=fetch('/howto.json').then(response=>{if(!response.ok)throw Error('Kılavuz yüklenemedi.');return response.json();});
export function closeGuide(advance=false){
  const next=advance?continuation:null;continuation=null;
  window.speechSynthesis?.cancel();if(dialog.open)dialog.close();focus?.focus();next?.();
}
export async function showGuide(next=null){
  if(dialog.open)return;
  try{
    const guide=await data;continuation=next;focus=document.activeElement;
    document.getElementById('howto-title').textContent=guide.title;
    const content=document.getElementById('howto-content');content.replaceChildren();
    for(const section of guide.sections){const heading=document.createElement('h3'),paragraph=document.createElement('p');heading.textContent=section.title;paragraph.textContent=section.text;content.append(heading,paragraph);}
    document.getElementById('howto-continue').textContent=next?'Okudum, devam et':'Anladım, geri dön';
    dialog.showModal();document.getElementById('howto-title').focus();
  }catch{document.getElementById('connection').textContent='Kılavuz yüklenemedi; sayfayı yenileyip yeniden dene.';}
}
document.getElementById('howto-continue').onclick=()=>closeGuide(true);
document.getElementById('howto-back').onclick=()=>closeGuide();
document.getElementById('howto-stop').onclick=()=>window.speechSynthesis?.cancel();
document.getElementById('howto-read').onclick=()=>{
  if(!window.speechSynthesis)return;window.speechSynthesis.cancel();
  for(const p of document.querySelectorAll('#howto-content p')){const speech=new SpeechSynthesisUtterance(p.textContent);speech.lang='tr-TR';speech.rate=.95;window.speechSynthesis.speak(speech);}
};
dialog.addEventListener('cancel',event=>{event.preventDefault();closeGuide();});
