"use strict";
// UTC, elapsed 100 ns from integer epoch second. Ties stay in file order.
const N=65536,unit=10000000;
class Tape {
 constructor(){this.n=0;this.parts=[];this.sym='';this.gaps=[]}
 add(t,p,q,a,sym=''){
  const m=String(t).match(/^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.(\d{1,7}))?(Z|[+-]\d\d:\d\d)$/);
  if(!m)throw Error('Zeitformat: ISO 8601 mit Zeitzone erforderlich');
  const sec=Date.parse(m[1]+m[3])/1000;
  if(!Number.isFinite(sec))throw Error('Datum ungültig');
  if(!this.n)this.base=sec;
  const dt=(sec-this.base)*unit+Number((m[2]||'').padEnd(7,'0'));
  if(!Number.isSafeInteger(dt)||this.n&&dt<this.prev)throw Error('Zeit rückläufig oder außerhalb der Präzision');
  if(this.n&&dt-this.prev>60*unit)this.gaps.push(this.n);
  if(sym){if(!/^#?MNQ(?:[HMUZ]\d{1,2})?(?:@CME)?$/i.test(sym)||this.sym&&this.sym!==sym)throw Error('Bitte nur ein MNQ-Instrument laden');this.sym=sym}
  const side=({Buy:1,Sell:-1,B:1,S:-1,U:0,Unknown:0})[a];
  if(!Number.isInteger(side)||!(p>0&&p<1e7&&Number.isInteger(p*4))||!Number.isInteger(+q)||q<=0||q>2147483647)throw Error('Preis, Volumen oder Seite ungültig');
  const j=this.n%N;
  if(!j)this.parts.push({t:new Float64Array(N),p:new Int32Array(N),q:new Int32Array(N),a:new Int8Array(N)});
  const z=this.parts.at(-1);
  z.t[j]=dt;z.p[j]=p*4;z.q[j]=q;z.a[j]=side;this.prev=dt;this.n++
 }
 time(i){return this.parts[Math.floor(i/N)].t[i%N]}
 ms(i){return this.base*1000+Math.floor(this.time(i)/10000)}
 price(i){return this.parts[Math.floor(i/N)].p[i%N]}
}
function bounds(o,old,d,r){return [(d<0?old:o)+r,(d>0?old:o)-r]}
class Bars{
 constructor(t,mode=4,scale=1){
  this.t=t;this.mode=mode;this.s=scale;this.r=scale*4;this.b=[];this.n=this.g=0;this.cold()
 }
 cold(){this.old=this.dir=0;this.cand=null;this.settled=-1;this.last=null}
 warm(p,i){
  if(this.settled>=0||this.last===p)return;
  this.last=p;
  if(!this.cand){
   this.cand=[[p,0,0]];
   for(let k=-6;k<=26;k++)for(let j=1;j<=20;j++)for(let d of [1,-1]){
    let o=p-d*k*this.s;this.cand.push([o,o-d*j*this.s,d])
   }
  }
  let m=new Map;
  for(let c of this.cand){
   let [o,old,d]=c,[u,l]=bounds(o,old,d,this.r);
   let v=p>u?[p,o,1]:p<l?[p,o,-1]:c;
   m.set(v.join('/'),v)
  }
  this.cand=[...m.values()];if(m.size===1)this.settled=i
 }
 push(i){
  const t=this.t,z=t.parts[Math.floor(i/N)],j=i%N,p=Math.floor(z.p[j]/this.s)*this.s;
  let b=this.cur;
  if(t.gaps[this.g]===i){this.g++;if(b){b.gap=true;b.end=i}this.cold();b=null}
  if(this.mode===4){
   this.warm(p,i);
   if(b){
    let [u,l]=bounds(b.o,this.old,this.dir,this.r);
    if(p>u||p<l){
     b.c=p>u?u:l;b.h=Math.max(b.h,p);b.l=Math.min(b.l,p);b.end=i;
     this.old=b.o;this.dir=b.c>b.o?1:-1;b=null
    }
   }
  }else if(b&&t.ms(i)>=b.until){b.end=i;b=null}
  if(!b){
   let width=this.mode*60000,ts=t.ms(i);
   this.cur=b={i,o:p,h:p,l:p,c:p,d:0,v:0,unknown:0,min:Infinity,max:-Infinity,
    start:this.mode===4?ts:ts-ts%width,until:ts-ts%width+width,
    settled:this.settled>=0,chain:this.settled,segment:this.g};
   this.b.push(b)
  }
  if(this.settled>=0&&b.chain<0)b.chain=this.settled;
  this.apply(b,i,p,z,j);this.n++
 }
 apply(b,i,p,z,j){
  b.c=p;b.h=Math.max(b.h,p);b.l=Math.min(b.l,p);b.j=i;b.v+=z.q[j];
  b.d+=z.q[j]*z.a[j];if(!z.a[j])b.unknown+=z.q[j];
  b.min=Math.min(b.min,b.d);b.max=Math.max(b.max,b.d)
 }
 extend(){while(this.n<this.t.n)this.push(this.n)}
 // Rebuild only the active candle when seeking. A trigger tick may change the older high/low.
 at(i){
  let l=0,h=this.b.length;
  while(l+1<h){let m=(l+h)>>1;if(this.b[m].i<=i)l=m;else h=m}
  let source=this.b[l],s=source.i,t=this.t;
  let b={i:s,o:source.o,h:source.o,l:source.o,v:0,d:0,min:Infinity,max:-Infinity,unknown:0,
   start:source.start,segment:source.segment,settled:source.settled,chain:source.chain<=i?source.chain:-1};
  for(let k=s;k<=i;k++){
   let z=t.parts[Math.floor(k/N)],j=k%N;
   this.apply(b,k,Math.floor(z.p[j]/this.s)*this.s,z,j)
  }
  return [l,b]
 }
 levels(b){
  let f=new Map,t=this.t;
  for(let i=b.i;i<=b.j;i++){
   let z=t.parts[Math.floor(i/N)],j=i%N,p=Math.floor(z.p[j]/this.s)*this.s;
   let a=f.get(p)||[0,0,0,0];a[z.a[j]+1]+=z.q[j];a[3]++;f.set(p,a)
  }
  return [...f].sort((a,b)=>b[0]-a[0])
 }
}
if(typeof module!=='undefined')module.exports={Tape,Bars};
