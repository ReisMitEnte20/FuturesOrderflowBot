function risk(){
 const s=+$('slip').value,rows=STUDY.rows.filter(v=>v.slip===s),a=rows[0],b=rows[3];
 $('metrics').innerHTML='<thead><tr>'+['Budget · max.','Trades','Netto','Max. DD','Schlechtester Tag','Bis Aug.','Ab Sept.','Ohne Top 5','Tage ≥350','Größter Verlust / Trade'].map(x=>'<th>'+x+'</th>').join('')+'</tr></thead><tbody>'+rows.map(v=>'<tr>'+[v.model,v.n,v.net,v.dd,v.worst,v.early,v.late,v.no5,v.goal,v.maxLoss].map(x=>'<td>'+fmt(x)+'</td>').join('')+'</tr>').join('')+'</tbody>';
 $('split').innerHTML='<h2>150 statt 125 USD</h2>'+[['Netto',sign(b.net-a.net)+' $'],['Drawdown nach Trades',sign(b.dd-a.dd)+' $'],['Schlechtester Tag',sign(b.worst-a.worst)+' $'],['Trades / 5 Tage',fmt(5*b.n/206)+' statt '+fmt(5*a.n/206)],['Tage mit Trade',b.active+' statt '+a.active],['Größter Einzelverlust',fmt(b.maxLoss)+' $']].map(([l,x])=>'<div class="row"><small>'+l+'</small>'+x+'</div>').join('');
 const safer=rows[6];
 $('guard').textContent='Guard plant 3 Ticks für den Einstieg und 3 für den Stop ein. R5 plant 2 + 3. Bei '+s+' Tick(s) simulierter Slippage verändert Guard 125 das Netto um '+sign(safer.net-a.net)+' $ und den Drawdown um '+sign(safer.dd-a.dd)+' $ gegenüber V 125. Die Reserve ist keine Garantie bei Kurslücken.';
 $('note').textContent=(s===2?'Bei 104 gemeinsamen Einstiegen bringen andere Größen 760 $ mehr. Sechs zusätzliche und ein entfallener Trade erklären weitere 680,50 $. Das mittlere 95-%-Intervall der wöchentlichen Neuziehungen für den Gesamtunterschied reicht von −14,50 bis +2.890 $. ':'')+'125 $ bleibt die Referenz. 150 $ bleibt ein Vergleichsmodell: Der schlechteste Tag fällt bei 2 und 3 Ticks schlechter aus. Das Frequenzziel von 20–40 Trades pro fünf Tage bleibt weit entfernt.';
 let {g,w,h}=canvas('curve'),keys=['V-Struktur-'+s,'V-150-5-0-'+s],lines=keys.map(key=>{let v=0;return [0,...STUDY.daily[key].map(net=>v+=net)]});
 const low=Math.min(...lines.flat()),high=Math.max(...lines.flat()),y=n=>12+(high-n)/(high-low)*(h-43);
 for(let i=0;i<5;i++){let p=Math.round((high-i*(high-low)/4)/100)*100;line(g,0,y(p),w-54,y(p),'#24354a');label(g,w-50,y(p),fmt(p))}
 label(g,0,h-10,'Januar');label(g,w-55,h-10,'November');
 lines.forEach((v,j)=>{g.beginPath();g.strokeStyle=[gold,green][j];g.lineWidth=2;v.forEach((p,i)=>g.lineTo(i*(w-58)/206,y(p)));g.stroke()})
}
function save(){
 const [k,b]=bars.at(idx);
 const utc=j=>new Date(t.ms(j)).toISOString().slice(0,-1)+String(t.time(j)%10000).padStart(4,'0')+'Z';
 const rows=['Index,FirstUtc,LastUtc,CloseEventUtc,First,Last,ClosedAt,Open,High,Low,Close,Volume,Delta,MinDelta,MaxDelta,Unknown,Status,SettledAtOpen'];
 for(let i=0;i<=k;i++){
  let a=i===k?b:bars.b[i];rows.push([i+1,utc(a.i),utc(a.j),a.end?utc(a.end):'',a.i+1,a.j+1,a.end?a.end+1:'',a.o/4,a.h/4,a.l/4,a.c/4,a.v,a.d,a.min,a.max,a.unknown,a.gap?'gap':a.end?'closed':'open',mode===4?a.settled:''].join(','))
 }
 let url=URL.createObjectURL(new Blob([rows.join('\r\n')],{type:'text/csv'})),a=document.createElement('a');a.href=url;a.download='PULSE-'+(mode===4?'4RxV':'M'+mode)+'-S'+bars.s+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),2000)
}
$('tab1').onclick=()=>{$('risk').hidden=true;$('lab').hidden=false;$('tab1').className='on';$('tab2').className='';render()};
$('tab2').onclick=()=>{stop();$('risk').hidden=false;$('lab').hidden=true;$('tab2').className='on';$('tab1').className='';risk()};
$('slip').onchange=risk;
$('chart').onclick=e=>{let x=e.clientX-$('chart').getBoundingClientRect().left;selected=coords.reduce((a,b)=>Math.abs(a[0]-x)<Math.abs(b[0]-x)?a:b)[1];render()};
$('follow').onclick=()=>{selected=-1;render()};
$('scale').onchange=make;
document.querySelectorAll('[data-m]').forEach(x=>x.onclick=()=>{mode=+x.dataset.m;document.querySelectorAll('[data-m]').forEach(z=>z.classList.toggle('on',x===z));make()});
$('save').onclick=save;$('play').onclick=play;
for(let [id,f] of Object.entries({start:()=>0,end:()=>t.n-1,back:()=>idx-1,next:()=>idx+1}))$(id).onclick=()=>{stop();seek(f())};
$('seek').oninput=e=>{stop();seek(+e.target.value)};
$('file').onchange=e=>{load(e.target.files[0]);e.target.value=''};
document.ondragover=e=>e.preventDefault();document.ondrop=e=>{e.preventDefault();$('tab1').click();load(e.dataTransfer.files[0])};
function magnify(x){zoom=x?Math.max(8,Math.min(500,Math.round((zoom||coords.length)*x))):0;selected=-1;render()}
$('minus').onclick=()=>magnify(1.6);$('plus').onclick=()=>magnify(.65);$('fit').onclick=()=>magnify(0);
window.onresize=()=>$('lab').hidden?risk():render();
$('local').onclick=()=>{if(live){detach();msg('Ansicht eingefroren.')}else connect()};
connect();
