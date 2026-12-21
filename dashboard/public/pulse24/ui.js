const $=id=>document.getElementById(id),fmt=n=>n.toLocaleString('de-DE',{maximumFractionDigits:2}),px=p=>(p/4).toLocaleString('de-DE',{minimumFractionDigits:2}),sign=n=>n>0?'+'+fmt(n):fmt(n),clr=n=>n>0?'up':n<0?'dn':'',green='#4fddbd',red='#ff897f',gold='#ffcc78',stamp=ms=>new Date(ms).toISOString().slice(11,23);
let t,bars,mode=4,idx=0,zoom=0,selected=-1,playing=false,anim,coords=[],epoch=0,live=false,title='',version=0;
const msg=s=>$('msg').textContent=s;
function stop(){playing=false;cancelAnimationFrame(anim);$('play').textContent='▶︎ Play'}
function detach(){$('models').hidden=true;live=false;epoch++;$('local').textContent='Recorder';stop()}
let cache={};
function series(m){
 const s=+$('scale').value;
 if(!cache[m]||cache[m].s!==s||cache[m].t!==t)cache[m]=new Bars(t,m,s);
 cache[m].extend();return cache[m]
}
function make(){stop();bars=series(mode);selected=-1;zoom=0;render()}
function use(data,label){$('workspace').hidden=false;$('empty').hidden=true;$('save').disabled=false;version++;t=data;title=label;idx=t.n-1;make()}
async function load(file){
 if(!file)return;
 detach();const id=epoch;
 try{
  let stream=file.stream();
  if(/\.gz$/i.test(file.name))stream=stream.pipeThrough(new DecompressionStream('gzip'));
  const r=stream.pipeThrough(new TextDecoderStream()).getReader(),data=new Tape;
  let rest='',line=0,csv=false,started=false;
  function read(s){
   s=s.trim();if(!s)return;line++;
   if(!started){started=true;
    if(s.startsWith('Time,')){if(s!=='Time,Instrument,Price,Volume,AggressorSide')throw Error('CSV-Überschrift prüfen');csv=true;return}
   }
   try{
    if(csv){let a=s.split(',');if(a.length!==5||!a[1])throw Error('CSV-Spalten prüfen');data.add(a[0],a[2],a[3],a[4],a[1])}
    else{let a=JSON.parse(s);data.add(a.t,a.p,a.q,a.a,a.instrument||a.symbol||'')}
   }catch(e){throw Error('Zeile '+line+': '+e.message)}
  }
  msg('Lese Tickdatei …');let last=performance.now();
  for(;;){
   let {value,done}=await r.read();if(id!==epoch){await r.cancel();return}
   if(done)break;
   let a=(rest+value).split('\n');rest=a.pop();if(rest.length>32768)throw Error('Ungültige Zeilenlänge');
   for(let s of a)read(s);
   if(performance.now()-last>150){msg(fmt(data.n)+' Trades gelesen …');await new Promise(r=>setTimeout(r,0));last=performance.now()}
  }
  read(rest);if(!data.n)throw Error('Keine Trades');msg('');use(data,file.name)
 }catch(e){if(id===epoch)msg('Import abgebrochen · '+e.message+' · Bisherige Daten bleiben sichtbar.')}
}
function seek(i){
 if(live){detach();msg('Recorder-Ansicht eingefroren · mit „Recorder“ wieder verbinden.')}
 selected=-1;idx=Math.min(t.n-1,Math.max(0,i));render()
}
function play(){
 if(playing){stop();return}
 if(live)detach();
 if(idx===t.n-1)seek(0);
 selected=-1;playing=true;$('play').textContent='Ⅱ Pause';
 let now=performance.now(),cursor=t.time(idx);
 function tick(at){
  if(!playing)return;
  cursor+=(at-now)*10000*Number($('speed').value);now=at;
  let old=idx;while(idx+1<t.n&&t.time(idx+1)<=cursor)idx++;
  if(idx!==old)render();
  if(idx===t.n-1){stop();return}
  anim=requestAnimationFrame(tick)
 }
 anim=requestAnimationFrame(tick)
}
function canvas(id){
 const c=$(id),w=c.clientWidth,h=c.clientHeight,k=window.devicePixelRatio||1;
 if(!w||!h)return null;
 if(c.width!==Math.round(w*k)||c.height!==Math.round(h*k)){c.width=Math.round(w*k);c.height=Math.round(h*k)}
 const g=c.getContext('2d');g.setTransform(k,0,0,k,0,0);g.clearRect(0,0,w,h);g.font='11px ui-monospace,Consolas,monospace';g.textBaseline='middle';
 return {g,w,h}
}
function line(g,x,y,x1,y1,c,width=1){g.strokeStyle=c;g.lineWidth=width;g.beginPath();g.moveTo(x,y);g.lineTo(x1,y1);g.stroke()}
function label(g,x,y,s,c='#9db1c5'){g.fillStyle=c;g.fillText(s,x,y)}
function plot(k,active){
 const cv=canvas('chart');if(!cv)return;let {g,w,h}=cv;
 const right=w-73,bottom=h*.63,base=h*.862,cap=zoom||Math.min(110,Math.floor(right/7)),first=Math.max(0,k+1-cap),a=bars.b.slice(first,k);a.push(active);
 const dx=right/Math.max(8,a.length+1),bw=Math.min(32,Math.max(1,dx*.64)),lo=Math.min(...a.map(b=>b.l))-2,hi=Math.max(...a.map(b=>b.h))+2;
 const y=p=>14+(hi-p)*(bottom-26)/(hi-lo),vol=Math.max(...a.map(b=>b.v)),delta=Math.max(1,...a.map(b=>Math.abs(b.d)));
 let unitY=[1,2,4,8,16,20,40,80,100,200,400,800,1600,3200,6400,12800,25600,51200,102400].find(n=>n>=(hi-lo)/6)||Math.ceil((hi-lo)/5);
 for(let p=Math.ceil(lo/unitY)*unitY;p<=hi;p+=unitY){line(g,0,y(p),right,y(p),'#213142');if(Math.abs(y(p)-y(active.c))>17)label(g,right+5,y(p),px(p))}
 line(g,0,bottom,right,bottom,'#314055');line(g,0,base,right,base,'#314055');label(g,right+5,bottom+20,'Volumen');label(g,right+5,base,'Delta');
 coords=[];let nextLabel=0;
 a.forEach((b,j)=>{
  let x=right-(a.length-j)*dx,c=b.c>=b.o?green:red;
  coords.push([x,first+j]);
  if(first+j===(selected<0?k:selected)){g.fillStyle='#749dcc19';g.fillRect(x-dx/2,0,dx,h-25)}
  if(b.gap)line(g,x+dx/2,0,x+dx/2,h-23,gold);
  if(mode===4&&!b.settled)g.globalAlpha=.52;
  line(g,x,y(b.h),x,y(b.l),c,1.3);
  g.fillStyle=c;g.fillRect(x-bw/2,y(Math.max(b.o,b.c)),bw,Math.max(1,Math.abs(y(b.o)-y(b.c))));
  g.fillStyle='#668dad';g.fillRect(x-bw/2,h*.75,bw,-b.v/vol*h*.102);
  g.fillStyle=b.d>=0?green:red;g.fillRect(x-bw/2,base,bw,-b.d/delta*h*.078);g.globalAlpha=1;
  if(x>=nextLabel){label(g,Math.max(0,x-23),h-10,stamp(b.start).slice(0,8));nextLabel=x+82}
 });
 g.setLineDash([4,5]);line(g,0,y(active.c),right,y(active.c),'#7bc6d7');g.setLineDash([]);
 g.fillStyle='#184559';g.fillRect(right,y(active.c)-10,73,20);label(g,right+5,y(active.c),px(active.c),'#e6faff')
}
let ladderKey='';
function inspect(b,i){
 let key=[version,mode,bars.s,b.i,b.j,b.end].join('-');
 if(key===ladderKey)return;ladderKey=key;
 $('ohlc').textContent='#'+(i+1)+'   O '+px(b.o)+'   H '+px(b.h)+'   L '+px(b.l)+'   C '+px(b.c);
 $('range').textContent=stamp(t.ms(b.i))+' – '+stamp(t.ms(b.j))+' · '+(b.gap?'unterbrochen':b.end?'zu':'offen');
 $('figs').innerHTML=[['Volumen',fmt(b.v)],['Delta',sign(b.d),clr(b.d)],['Min / Max Δ',sign(b.min)+' / '+sign(b.max)],['Trades',fmt(b.j-b.i+1)]].map(([a,v,c])=>'<div><small>'+a+'</small><strong class="'+(c||'')+'">'+v+'</strong></div>').join('');
 let desc=b.unknown?'Seite unbekannt: '+fmt(b.unknown)+' Kontrakte. ':'';
 desc+=b.d===0?'Ausgeglichenes bekanntes Volumen.':b.d>0?(b.c<=b.o?'Kaufüberhang ohne Kursanstieg.':'Kaufüberhang, Kurs steigt.'):(b.c>=b.o?'Verkaufsüberhang ohne Kursrückgang.':'Verkaufsüberhang, Kurs fällt.');
 if(mode===4&&!b.settled)desc+=' Kaltstart: Kerze kann abweichen.';
 $('why').textContent=desc;
 const levels=bars.levels(b),score=a=>mode===4?a[3]:a[0]+a[1]+a[2],best=levels.reduce((m,[,a])=>Math.max(m,score(a)),0);
 $('ladder').innerHTML='<table><thead><tr><th>Preis</th><th>Bid</th><th>Ask</th><th>Anz.</th></tr></thead><tbody>'+levels.map(([p,a])=>'<tr class="'+(score(a)===best?'poc':'')+'" style="background:linear-gradient(90deg,#26394b '+score(a)/best*100+'%,transparent 0)"><td>'+px(p)+'</td><td class="dn">'+fmt(a[0])+'</td><td class="up">'+fmt(a[2])+'</td><td>'+fmt(a[3])+'</td></tr>').join('')+'</tbody></table>';
 $('legend').textContent='Gold: '+(mode===4?'meiste Einzeltrades':'größtes Volumen')+' je Preisstufe. Anz. = Trades.'
}
function render(){
 if(!t||!t.n||$('lab').hidden||$('workspace').hidden)return;
 const [k,b]=bars.at(idx);
 const date=new Date(t.ms(idx)).toISOString();
 $('source').textContent=title+'  ·  '+date.slice(0,10)+'  ·  '+fmt(t.n)+' Trades gesamt';
 $('heading').textContent=(t.sym||'FOB')+'  /  '+(mode===4?'4RxV':mode+' Min')+'  ·  '+px(t.price(idx));
 $('clock').textContent=date.slice(11,23)+String(t.time(idx)%10000).padStart(4,'0')+' UTC';
 $('seek').max=t.n-1;$('seek').value=idx;$('position').textContent='Trade '+fmt(idx+1)+' / '+fmt(t.n)+'  ·  Pausen >60 s: '+b.segment;
 $('status').textContent=fmt(k-b.segment)+' geschlossen · 1 offen'+(b.segment?' · '+b.segment+' unterbrochen':'')+' · Raster '+px(bars.s);
 $('warm').textContent=mode!==4?'Randkerzen evtl. unvollständig':b.chain<0?'Kaltstart · Vorlauf fehlt':'Eingeschwungen ab Trade '+fmt(b.chain+1);
 $('warm').className=mode===4&&b.chain<0?'warn':'';
 $('back').disabled=$('start').disabled=idx===0;$('next').disabled=$('end').disabled=idx===t.n-1;
 if(selected>k)selected=-1;
 const sync=$('sync');
 if(!sync.children.length)for(const m of [4,1,5]){
  let node=document.createElement('button');node.onclick=()=>document.querySelector('[data-m="'+m+'"]').click();sync.appendChild(node)
 }
 ;[4,1,5].forEach((m,j)=>{
  let v=m===mode?b:series(m).at(idx)[1],node=sync.children[j];
  node.className=m===mode?'focus':'';
  node.innerHTML='<div class="row"><strong>'+(m===4?'4RxV':'M'+m)+' · laufend</strong><span class="'+clr(v.d)+'">Δ '+sign(v.d)+'</span></div><small>O '+px(v.o)+'　C '+px(v.c)+'　Vol. '+fmt(v.v)+'</small>'
 });
 plot(k,b);inspect(selected<0||selected===k?b:bars.b[selected],selected<0?k:selected)
}
