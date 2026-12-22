// Read-only local projection. Never substitute example ticks for a missing feed.
function modelCard(model,index){
 const node=document.createElement('article');
 const pos=model.side?(model.side>0?'Long ':'Short ')+model.size+' MNQ · '+px(model.entry)
   +' → Stop '+px(model.stop)+' · Ziel '+px(model.target):'Keine Modellposition';
 node.innerHTML='<div class="row"><b></b><strong></strong></div><div class="position"></div><small></small><div class="reason"></div><details><summary></summary><div class="overflow"><table><thead><tr><th>UTC</th><th>MNQ</th><th>Ein</th><th>Aus</th><th>Grund</th><th>Netto $</th></tr></thead><tbody></tbody></table></div></details>';
 const q=sel=>node.querySelector(sel);
 q('b').textContent='V · '+model.budget+' $ '+(['Referenz','Versuch','Guard · 3+3','Guard · 3+3'][index]);
 q('strong').textContent=sign(model.dayNet)+' $';q('strong').className=clr(model.dayNet);
 q('.position').textContent=pos;
 q('small').textContent=model.count+' / 10 Einstiege · '+model.london+' / 3 London · '+model.blocked+' gesperrt'+
  (model.lastBlock?' ('+model.lastBlock+')':'')+' · '+fmt(Math.max(0,250+model.dayNet))+' $ bis Tagesstopp'+
  (model.side?' · geplant '+fmt(model.planned)+' $':'');
 q('.reason').textContent=model.note;
 q('summary').textContent='Modelltrades · '+model.trades.length+' abgeschlossen';
 const body=q('tbody');
 for(let trade of model.trades.slice().reverse()){
  let row=body.insertRow();
  for(let col of [stamp(1000*trade.start).slice(0,8),trade.qty,px(trade.fill),px(trade.exit),trade.reason,sign(trade.net)])row.insertCell().textContent=col;
 }
 return node
}
let lastModel='';
function models(v){
 const m=v.model;if(!m)return;
 const key=JSON.stringify([v.id,m.partial,m.gaps,m.poc,m.session,m.models]);
 const box=$('models');box.hidden=false;
 if(key===lastModel)return;
 lastModel=key;
 const open=Array.from(box.querySelectorAll('details'),n=>n.open);
 const legend=document.createElement('small');
 legend.textContent='Simulation · '+v.symbol+' · '+v.day+' · '+m.session+' · NY-POC '+(m.poc?px(m.poc):'fehlt')+
  ' · '+fmt(m.prints)+' Recorder-Trades · '+m.gaps+' Pausen >60 s · Vier getrennte Modelle: M1, Strukturstop, 2R, 2 Ticks. Keine ATAS-Fills.';
 if(m.partial){legend.className='notice';legend.textContent+=' Unvollständige Aufnahme – kein vollständiger Modellergebnistag.'}
 const pair=document.createElement('div');pair.className='pair';
 m.models.forEach((v,i)=>{const a=modelCard(v,i);a.querySelector('details').open=!!open[i];pair.append(a)});
 box.replaceChildren(legend,pair)
}
function localApi(){
 const raw=new URLSearchParams(location.search).get('api');
 const url=new URL(raw||location.origin);
 if(!['127.0.0.1','localhost','[::1]'].includes(url.hostname)||!['http:','https:'].includes(url.protocol))throw Error('Nur lokales Backend zugelassen');
 return url.origin+'/api/demo/pulse'
}
async function connect(){
 detach();live=true;const e=epoch;let id='',seq=0;
 $('local').textContent='Trennen';
 msg('Prüfe Recorder …');
 function clearView(){
  t=null;bars=null;cache={};$('workspace').hidden=true;$('save').disabled=true;$('empty').hidden=false;
  $('heading').textContent='MNQ · Tick-Chart';$('source').textContent='4RxV · M1 · M5';$('models').hidden=true
 }
 clearView();
 async function poll(){
  try{
   const r=await fetch(localApi()+'?id='+encodeURIComponent(id)+'&after='+seq,{cache:'no-store',signal:AbortSignal.timeout(7000)});
   if(!r.ok)throw Error('HTTP '+r.status);
   const v=await r.json();if(e!==epoch)return;
   if(v.error)throw Error(v.error);
   if(v.loading||!v.sequence){
    if(id){id='';seq=0;clearView()}
    msg(v.loading?'Lese Recorder und Vortagsprofil …':'Keine laufende Aufnahme für '+v.symbol+' · '+v.day+'.')
   }else{
    if(v.start+v.prints.length!==v.sequence)throw Error('Inkonsistenter Recorder-Ausschnitt');
    const changed=id!==v.id||v.start!==seq;
    if(!changed&&t.n+v.prints.length>4000000){
      id='';seq=0;clearView();setTimeout(poll,0);return
    }
    const data=changed?new Tape:t;
    for(const x of v.prints)data.add(x.t,x.p,x.q,x.a,v.symbol);
    if(changed)use(data,'Recorder · Ausschnitt ab Feed-Trade '+fmt(v.start+1));
    else if(v.prints.length){bars.extend();idx=t.n-1;render()}
    id=v.id;seq=v.sequence;models(v);
    msg((v.age>10?'VERZÖGERT · letzter bekannter Stand · ':v.age< -2?'Systemzeit prüfen · ':'')+'Letzter Tick vor '+fmt(v.age)+' s. Zurückspulen friert die Ansicht ein.')
   }
  }catch(x){if(epoch===e){detach();msg('Recorder getrennt · '+x.message+' · Kein aktueller Modellstatus.')}return}
  if(epoch===e)setTimeout(poll,1000)
 }
 poll()
}
