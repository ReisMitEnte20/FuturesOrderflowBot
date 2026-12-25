using PulseSim;
int n=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine(++n+" OK "+s);}
var t=DateTimeOffset.Parse("2026-12-21T08:08:00Z");
Check(Engine.Calendar.Front("MNQ",Engine.Day(t))?.Code=="MNQH7","Roll");
Check(Engine.Window(t)==("London",8,175)&&Engine.Window(t.AddHours(6.5))==("NewYork",8,145),"Fenster");
AnchorSignal? Pattern(bool gap){
 var e=new Engine();var f=DateTimeOffset.Parse("2026-12-18T14:30:00Z").ToUnixTimeSeconds();
 for(int i=0;i<150;i++){if(gap&&i==33)continue;e.Add(new(f+i*60,400,400,400,400,10,0,0,0,0,0),[(400,10L)]);}
 AnchorSignal? a=null;
 for(int i=0;i<8;i++){int p=i==5?400:i==7?410:405;
 a=e.Add(new(t.ToUnixTimeSeconds()+(i-8)*60,p,p+1,p-1,p,10,0,0,0,0,0),[]);}
 return a;
}
Check(Pattern(false) is {Stop:398,Side:1,Setup:"A"},"Freitag POC -> Montag A");
Check(Pattern(true)==null,"NY-Lücke blockiert");
var s=new Br0Signal("G1","VA","London","2026-12-21",true,t,100,90,"Test");
var b=new Risk{Day=s.Day};
Check(b.Size(s)==5&&b.Size(s with{Stop=80})==2,"Sizing");
b.Net=-230;Check(b.Size(s)==0,"Restbudget");
b.Net=350;Check(b.Size(s)==0,"Tagesziel");
b.Net=0;b.London=3;Check(b.Size(s)==0,"London");b.London=0;
var c=new DemoOrderController(.25m,1,"sim","MNQH7","run",(_,_)=>true,b.Apply,_=>{});
IReadOnlyList<DemoCmd> Signal(bool arm,int sec=0)=>c.OnSignal(s,t.AddSeconds(sec),t.AddHours(2),new(arm,[],"sim"),100,100,5);
Check(Signal(false).Count==0&&Signal(true,6).Count==0,"unscharf / stale");
var m=(PlaceMarket)Signal(true).Single();
Check(m.Qty==5&&Signal(true).Count==0&&b.Busy,"ein Einstieg");
var cmds=c.OnFill(m.Tag,5,100.25m,t,t,null,"sim",true);
var stop=cmds.OfType<PlaceStop>().Single();var target=cmds.OfType<PlaceLimit>().Single();
Check(stop.Trigger==90&&target.Price==120.75m&&stop.Oco==target.Oco,"2R ab Fill + OCO");
c.OnFill(target.Tag,5,target.Price,t,t,null,"sim",true);c.OnCanceled(stop.Tag,t);
Check(!b.Busy&&b.Net==200&&b.Trades==1&&b.London==1,"Netto & Ledger");
Check(b.Size(s with{DecidedAt=t.AddMinutes(1)})==0&&b.Size(s with{DecidedAt=t.AddMinutes(2)})==5,"Pause");
var root=Directory.CreateTempSubdirectory().FullName;
using(var l=DemoOrderLock.TryAcquire(root,"test","a"))Check(l!=null&&DemoOrderLock.TryAcquire(root,"test","b")==null,"Portfolio-Lock");
Directory.Delete(root,true);
var partialBook=new Risk{Day=s.Day};
var pc=new DemoOrderController(.25m,1,"sim","MNQH7","run",(_,_)=>true,partialBook.Apply,_=>{});
var order=(PlaceMarket)pc.OnSignal(s,t,t.AddMinutes(2),new(true,[],"sim"),100,100,5).Single();
var first=pc.OnFill(order.Tag,2,100,t,t,null,"sim",false);
Check(first.OfType<PlaceStop>().Single().Qty==2,"Teilfill sofort geschützt");
var rest=pc.OnFill(order.Tag,3,100,t,t,null,"sim",true);
Check(rest.OfType<ModifyOrder>().Count(x=>x.Qty==5)==2&&partialBook.Trades==1,"Teilfill-Erweiterung");
var reaction=pc.OnRejected(first.OfType<PlaceStop>().Single().Tag,t,"Test");
Check(reaction.Any(x=>x is CancelOrder)&&pc.Phase==DemoPhase.Closing,"Stop abgelehnt: Schließung beginnt");
var flatten=pc.OnCanceled(first.OfType<PlaceLimit>().Single().Tag,t);
Check(flatten.OfType<PlaceMarket>().Any(x=>!x.Buy&&x.Qty==5)||reaction.OfType<PlaceMarket>().Any(x=>!x.Buy&&x.Qty==5),"Schließung 5 MNQ");
// ---- 1.1.0 ----
var xTag=(flatten.OfType<PlaceMarket>().FirstOrDefault()??reaction.OfType<PlaceMarket>().First()).Tag;
pc.OnFill(xTag,5,99,t,t,null,"sim",true);
Check(pc.Phase==DemoPhase.Halted&&pc.HaltReason!=null,"1.1.0 Schutz abgelehnt: nach Glattstellung gesperrt (1.0.0: wieder Flat)");
Check(!pc.TryClearHalt(1,t)&&pc.TryClearHalt(0,t)&&pc.Phase==DemoPhase.Flat,"1.1.0 Sperre nur nach Abgleich aufhebbar");
var rollMon=DateOnly.Parse("2027-03-15");
Check(Engine.IsRollDay(rollMon)&&!Engine.IsRollDay(rollMon.AddDays(1)),"1.1.0 Rolltag aus Kalender");
{
 var e=new Engine();var fri=DateTimeOffset.Parse("2027-03-12T14:30:00Z").ToUnixTimeSeconds();
 for(int i=0;i<150;i++)e.Add(new(fri+i*60,400,400,400,400,10,0,0,0,0,0),[(400,10L)]);
 var mon=DateTimeOffset.Parse("2027-03-15T08:00:00Z").ToUnixTimeSeconds();
 e.Add(new(mon,400,401,399,400,10,0,0,0,0,0),[]);
 Check(e.Poc==0&&e.PocReason.Contains("Rolltag"),"1.1.0 Rolltag: kein POC, keine Einstiege (wie Studie)");
 var tue=new Engine();var thu=DateTimeOffset.Parse("2027-03-18T13:30:00Z").ToUnixTimeSeconds();
 for(int i=0;i<150;i++)tue.Add(new(thu+i*60,400,400,400,400,10,0,0,0,0,0),[(400,10L)]);
 tue.Add(new(DateTimeOffset.Parse("2027-03-19T08:00:00Z").ToUnixTimeSeconds(),400,401,399,400,10,0,0,0,0,0),[]);
 Check(tue.Poc==400&&tue.PocReason.Contains("150/150"),"1.1.0 Normaltag nach Rolltag: POC gültig (Sommerzeit-Woche)");
}
var lk=new Risk{Day=s.Day,Locked="Test"};
Check(lk.Size(s)==0&&lk.Why(s)!.StartsWith("Tagessperre"),"1.1.0 Tagessperre");
var w=new Risk{Day=s.Day,Net=-230};
Check(w.Size(s)==0&&w.Why(s)!.Contains("Budget"),"1.1.0 Begründung Restbudget");
Check(new Risk{Day=s.Day}.Why(s)==null,"1.1.0 Why null wenn Größe > 0");
{
 var e=new Engine();var f2=DateTimeOffset.Parse("2026-12-18T14:30:00Z").ToUnixTimeSeconds();
 for(int i=0;i<150;i++)e.Add(new(f2+i*60,400,400,400,400,10,0,0,0,0,0),[(400,10L)]);
 for(int i=0;i<3;i++)e.Add(new(t.ToUnixTimeSeconds()+(i-8)*60,405,406,404,405,10,0,0,0,0,0),[]);
 var cs=PulseTelemetry.Conditions(e,new Risk(),101.25m,t,t.AddSeconds(-2),false,null);
 string St(string id)=>cs.Single(c=>c.Id==id).State;
 Check(St("profile.poc")=="PASSED"&&St("setup.warmup")=="WAITING"&&St("atas.armed")=="FAILED"&&St("data.fresh")=="PASSED","1.1.0 Telemetrie-Bedingungen");
 Check(cs.All(c=>!c.Name.Contains("Wahrscheinlich")&&!c.Name.Contains("Confidence")),"1.1.0 keine Wahrscheinlichkeiten");
}
