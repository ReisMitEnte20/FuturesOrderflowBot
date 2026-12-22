using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using ATAS.DataFeedsCore;
using ATAS.Indicators;
using ATAS.Strategies.Chart;
using System.Text.Json;
using AtasOrder = ATAS.DataFeedsCore.Order;
using MarketDataType = ATAS.Indicators.MarketDataType;
namespace PulseSim;
[DisplayName("FOB · PULSE R5 Guard 125 · SIM")]
[Description("NY-Vortags-POC | M1 | London + NY | nur ATAS Sim. Standard: AUS.")]
public sealed class FobPulseGuard : ChartStrategy {
 readonly object _lk=new();
 readonly DateTime _createdUtc=DateTime.UtcNow;
 readonly Dictionary<string, PulseSim.ModifyOrder> changes=new();
 readonly Dictionary<string, PulseSim.CancelOrder> cancels=new();
 readonly Dictionary<string,AtasOrder> _orders=new();
 readonly HashSet<string> _acked=new(),_seenMyTrades=new();
 readonly string run=DemoJournal.NewRunId(DateTimeOffset.UtcNow);
 DemoOrderController? _ctl; DemoOrderLock? _lock; DemoJournal? _journal;
 System.Threading.Timer? timer;
 Engine engine=new(); Risk book=new();
 string pinned="",contract="",history="",reason="Beobachtung",fault="";
 int last=-1; bool armed,stopped;
 DateTimeOffset tick,armedAt;
 AnchorSignal? pending;
 decimal latest;
 static DateTimeOffset Now=>DateTimeOffset.UtcNow;
 static DateTimeOffset Utc(DateTime t)=>new(t.Kind==DateTimeKind.Unspecified?DateTime.SpecifyKind(t,DateTimeKind.Utc):t.ToUniversalTime());
 static string Hash(string id)=>"sim-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..10].ToLowerInvariant();
 static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"FOB","pulse-guard");
 string AccountRoot=>Path.Combine(Root,Hash(pinned));
 string FileRisk=>Path.Combine(AccountRoot,"risk.json");
 bool Started=>State==ATAS.Strategies.StrategyStates.Started;
 [Display(Name="Freigegebenes ATAS-Sim-Portfolio (exakt)",GroupName="PULSE")]
 public string ApprovedPortfolio {get;set;}="";
 [Display(Name="Einstiege erlauben (einmal klicken)",GroupName="PULSE")]
 public bool EnableEntry {get=>false;set{if(value)ActionOnce(Arm);}}
 [Display(Name="Neue Einstiege stoppen",GroupName="PULSE")]
 public bool StopEntry {get=>false;set{if(value)ActionOnce(()=>Off("Manuell gesperrt"));}}
 [Display(Name="Eigene Position schließen + sperren",GroupName="PULSE")]
 public bool ExitPulse {get=>false;set{if(value)ActionOnce(()=>{Off("Glattstellen");if(_ctl!=null&&Identity())Exec(_ctl.FlattenOwn(Now,ReportedNet()));});}}
 void ActionOnce(Action action){lock(_lk){try{action();}catch(Exception e){Fail(e);}}}
 void Off(string why){armed=false; pending=null;reason=why;}
 void Fail(Exception e){fault=e.GetType().Name+": "+e.Message;Off(fault);}
 bool Sim(){
  var p=Portfolio;
  return p!=null && !string.IsNullOrWhiteSpace(p.AccountID) && !p.IsRealAccount && !ATAS.DataFeedsCore.Extensions.IsReplay(p)
   && (p.AccountKind==null||p.AccountKind.ToString()=="Simulator") && Connector?.GetType().FullName=="OFT.Sbe.SbeConnector"
   && Connector.IsConnected && Connector.IsSupportedStopOrders;
 }
 bool Identity()=>_lock!=null&&Sim()&&Portfolio?.AccountID==pinned&&Security?.Code==contract;
 string? Gate(){
  if(!Started)return "Strategie nicht gestartet";
  if(fault!="")return fault;
  if(!Sim()||Portfolio?.AccountID!=ApprovedPortfolio?.Trim())return "ATAS Sim / Freigabe prüfen";
  if(_lock!=null&&!Identity())return "Konto oder Kontrakt gewechselt";
  var front=Engine.Calendar.Front("MNQ",Engine.Day(Now))?.Code;
  if(front==null||Security?.Code!=front||InstrumentInfo?.Instrument!=front||history!=front)return "Monatskontrakt / Historie prüfen: "+front;
  if(Security.TickSize!=.25m||Security.TickCost!=.5m||InstrumentInfo.TickSize!=.25m||ChartInfo?.ChartType!="TimeFrame"||ChartInfo.TimeFrame!="M1")return "M1 · Scale 1 · MNQ erforderlich";
  if((Now-tick).TotalSeconds>15||latest<=0)return "Keine frischen Trades";
  if(TradingManager?.Orders==null)return "Orderliste fehlt";
  if(TradingManager.Orders.Any(o=>o.State==OrderStates.Active&&o.Portfolio?.AccountID==Portfolio?.AccountID&&!Mine(o)))return "Fremde Order im Konto";
  if((_ctl==null||_ctl.Phase==DemoPhase.Flat)&&ReportedNet()!=0)return "Position nicht flach";
  if(_ctl?.Phase==DemoPhase.Halted)return "Ordercontroller gesperrt";
  return null;
 }
 void Arm(){
  if((DateTime.UtcNow-_createdUtc).TotalSeconds<5||armed)return;
  var why=Gate();if(why!=null){Off(why);return;}
  if(_ctl!=null&&_ctl.Phase!=DemoPhase.Flat){Off("Order offen");return;}
  pinned=Portfolio!.AccountID!;contract=Security!.Code!;
  string id=Hash(pinned);
  _lock??=DemoOrderLock.TryAcquire(DemoJournal.DefaultRoot,id,run);
  if(_lock==null){Off("Sim-Portfolio belegt (B/R0?)");return;}
  Directory.CreateDirectory(AccountRoot);
  book=File.Exists(FileRisk)?JsonSerializer.Deserialize<Risk>(File.ReadAllText(FileRisk))??throw new InvalidDataException():new();
  if(book.Busy||book.Open!=0||File.Exists(Path.Combine(AccountRoot,"open-position.json")))throw new InvalidOperationException("Ungeklärter vorheriger Lauf: ATAS prüfen");
  _journal??=new DemoJournal(AccountRoot,new DemoRunInfo{RunId=run,StrategyId="Guard125",Contract=contract,SimulatorId=id,TickSize=.25m,StartedUtc=DemoJson.Iso(Now)});
  _ctl??=new DemoOrderController(.25m,1,id,contract,run,_journal.TryClaim,Write,r=>{try{_journal.SaveOpenPosition(r);}catch(Exception e){Fail(e);}});
  armedAt=Now;pending=null;armed=true;reason="Freigegeben";Log("arm",reason);
 }
 void Write(DemoEvent e){
  try{
   if(e.Type is "order-reject" or "overfill" or "halt" or "cancel-failed" or "modify-failed")Off(e.Type);
   if(e.Type is "entry-send" or "fill" or "exit" or "no-trade"){
    book.Apply(e);File.WriteAllText(FileRisk+".tmp",JsonSerializer.Serialize(book));File.Move(FileRisk+".tmp",FileRisk,true);
   }
   _journal?.Write(e);
  }catch(Exception ex){Fail(ex);}
 }
 void Log(string type,string msg)=>Write(new DemoEvent{T=DemoJson.Iso(Now),Type=type,Text=msg});
 bool Mine(AtasOrder o)=>o.Comment!=null&&_orders.ContainsKey(o.Comment)&&o.Portfolio?.AccountID==pinned&&o.Security?.Code==contract;
 int ReportedNet(){try{return (int)(TradingManager?.Position?.Volume??0m);}catch{return int.MinValue;}}
 protected override void OnRecalculate(){
  lock(_lk){engine=new();history="";last=-1;pending=null;tick=default;}
 }
 protected override void OnCalculate(int bar,decimal value){
  ActionOnce(()=>{
   stopped=false;timer??=new System.Threading.Timer(_=>Beat(),null,1000,1000);
   if(last<0)history=InstrumentInfo?.Instrument??"";
   if(history!=InstrumentInfo?.Instrument){Off("Chart gewechselt");return;}
   while(last<CurrentBar-2){
    var c=GetCandle(++last);var t=Utc(c.Time);
    if(ChartInfo?.TimeFrame!="M1"||t.Second!=0||(c.LastTime-c.Time).TotalSeconds>=60)throw new InvalidDataException("M1-Zeiten prüfen");
    var levels=new List<(int,long)>();
    if(Engine.Window(t).session=="NewYork")foreach(var p in c.GetAllPriceLevels())levels.Add(((int)(p.Price*4),(long)(p.Bid+p.Ask)));
    var b=new Bar(t.ToUnixTimeSeconds(),(int)(c.Open*4),(int)(c.High*4),(int)(c.Low*4),(int)(c.Close*4),(long)c.Volume,(long)(c.Ask-c.Bid),0,0,0,0);
    pending=engine.Add(b,levels);
   }
   Enter();
  });
 }
 protected override void OnNewTrade(MarketDataArg trade){
  if(trade.DataType!=MarketDataType.Trade)return;
  ActionOnce(()=>{
   var at=Utc(trade.Time);if(at<tick||Math.Abs((Now-at).TotalSeconds)>3)return;
   tick=at;latest=trade.Price;Enter();
  });
 }
 void Enter(){
  if(!armed||pending is not {} a||tick.ToUnixTimeSeconds()<a.T)return;
  pending=null;var at=DateTimeOffset.FromUnixTimeSeconds(a.T);
  var now=Now;var (s,i,end)=Engine.Window(at);
  if(at<=armedAt||i<0||i>=end||(now-at).TotalSeconds>5||last!=CurrentBar-2)return;
  var why=Gate();if(why!=null){Off(why);return;}
  if(_ctl!.Phase!=DemoPhase.Flat)return;
  var candle=GetCandle(CurrentBar-1);if(Utc(candle.Time)!=at||candle.Open<=0)return;
  var day=Engine.Day(at).ToString("O");if(book.Day!=day&&!book.Busy&&book.Open==0)book=new Risk{Day=day};
  var sig=new Br0Signal("G"+a.T,"V"+a.Setup,s,day,a.Side>0,at,candle.Open,a.Stop/4m,"NY-POC "+a.Poc/4m);
  var qty=Math.Min(book.Size(sig),book.Size(sig with {RefPrice=latest}));
  if(qty==0){Log("risk-block","Budget, Pause, Stop oder Tageslimit");return;}
  Exec(_ctl.OnSignal(sig,now,at.AddMinutes(end-i),new(true,Array.Empty<string>(),Hash(pinned)),latest,latest,qty));
 }
 void Beat(){
  lock(_lk){
   try{
    if(stopped)return;
    if(_ctl!=null&&Identity()){
     _ctl.OnReportedPosition(ReportedNet(),Now);Exec(_ctl.OnClock(Now));
    }
    var why=Gate();if(armed&&why!=null)Off(why);
    if(!armed&&_lock!=null&&_ctl?.Phase==DemoPhase.Flat&&!book.Busy&&ReportedNet()==0){
      _lock.Dispose();_lock=null;_ctl=null;_journal?.Dispose();_journal=null;
    }
    Directory.CreateDirectory(Root);
    string file=Path.Combine(Root,run+".json");
    File.WriteAllText(file+".tmp",JsonSerializer.Serialize(new{utc=DemoJson.Iso(Now),started=Started,armed,reason,blocker=why,contract=Security?.Code,lastTick=DemoJson.Iso(tick),phase=_ctl?.Phase.ToString(),setup=engine.Note,poc=engine.Poc/4m,net=book.Open==0?(decimal?)book.Net:null,day=book.Day,trades=book.Trades}));
    File.Move(file+".tmp",file,true);
   }catch(Exception e){Fail(e);}
  }
 }
 protected override void OnStopping(){
  lock(_lk){Off("Gestoppt");stopped=true;Log("stop","ATAS gestoppt");if(_ctl?.Phase==DemoPhase.Flat||_ctl==null){_lock?.Dispose();_lock=null;_ctl=null;_journal?.Dispose();_journal=null;}}
  base.OnStopping();
 }
 protected override void OnDispose(){
  lock(_lk){Off("Entfernt");stopped=true;timer?.Dispose();_journal?.Dispose();_lock?.Dispose();_lock=null;}
  base.OnDispose();
 }
        private void Exec(IReadOnlyList<DemoCmd> cmds)
        {
            if (cmds.Count > 0 && _lock is null)
            {
                foreach (var c in cmds) Log("cmd-dropped", $"{c.GetType().Name} {c.Tag} verworfen – Instanz nicht orderfähig");
                foreach (var c in cmds) if (c is PlaceMarket or PlaceStop or PlaceLimit) _ctl?.OnRejected(c.Tag, Now, "Instanz nicht orderfähig");
                return;
            }
            foreach (var c in cmds)
            {
                try
                {
                    if(!Identity()){Off("Sim-Verbindung fehlt");return;}
                    if(c is PlaceStop or PlaceLimit && !_ctl!.ActiveOwnTags.Contains(c.Tag))continue;
                    switch (c)
                    {
                        case PlaceMarket m: Send(new AtasOrder { Type = OrderTypes.Market, Direction = m.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = m.Qty }, m.Tag, null); break;
                        case PlaceStop s: Send(new AtasOrder { Type = OrderTypes.Stop, Direction = s.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = s.Qty, TriggerPrice = s.Trigger }, s.Tag, s.Oco); break;
                        case PlaceLimit l: Send(new AtasOrder { Type = OrderTypes.Limit, Direction = l.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = l.Qty, Price = l.Price }, l.Tag, l.Oco); break;
                        case PulseSim.ModifyOrder md when _orders.TryGetValue(md.Tag, out var o) && o.State == OrderStates.Active:
                            var n = o.Clone(); n.QuantityToFill = md.Qty;
                            if (o.Type == OrderTypes.Stop) n.TriggerPrice = md.Price; else n.Price = md.Price;
                            ModifyOrder(o, n); break;
                        case PulseSim.CancelOrder cc when _orders.TryGetValue(cc.Tag, out var o2) && o2.State == OrderStates.Active:
                            CancelOrder(o2); break;
                        case PulseSim.ModifyOrder update:
                            if(!cancels.ContainsKey(update.Tag))changes[update.Tag]=update;
                            break;
                        case PulseSim.CancelOrder cancel:
                            changes.Remove(cancel.Tag);cancels[cancel.Tag]=cancel;
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Log("error", $"{c.GetType().Name} {c.Tag}: {ex.Message}");
                    Off("Orderfehler");
                    if (c is PlaceMarket or PlaceStop or PlaceLimit) Exec(_ctl!.OnRejected(c.Tag, Now, "ATAS-Ausnahme: " + ex.Message));
                }
            }
        }

        private void Send(AtasOrder o, string tag, string? oco)
        {
            // Letzte, harte Prüfung direkt vor jeder neuen Order – unabhängig vom Controller.
            if (_lock is null) throw new InvalidOperationException("diese Instanz ist nicht die orderfähige (keine Order-Sperre)");
            if(!Identity() || (tag.EndsWith(":E") && (!armed || Gate()!=null))) throw new InvalidOperationException("Sim-Gate gesperrt");
            o.Portfolio = Portfolio; o.Security = Security; o.Comment = tag;
            if (oco is not null) o.OCOGroup = oco;
            _orders[tag] = o;
            Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "order-send", Sig = _ctl!.CurrentSignalId, Tag = tag, Qty = (int)o.QuantityToFill, Px = o.Type == OrderTypes.Stop ? o.TriggerPrice : o.Type == OrderTypes.Limit ? o.Price : null, Text = $"{o.Type} {o.Direction}" + (oco is null ? "" : " OCO") });
            if(tag.EndsWith(":E")&&!armed)throw new InvalidOperationException("Journal");
            OpenOrder(o);
        }

        // ---------- ATAS-Rückmeldungen ----------
        protected override void OnOrderChanged(AtasOrder order)
        {
            base.OnOrderChanged(order);
            lock (_lk)
            {
                if (_ctl is null || !Mine(order)) return;
                var tag = order.Comment!;
                _orders[tag] = order;
                if (order.State == OrderStates.Active && _acked.Add(tag)) _ctl.OnAccepted(tag, Now);
                if (order.State == OrderStates.Active) {
                    if(cancels.Remove(tag,out var cancel))Exec([cancel]);
                    else if(changes.Remove(tag,out var change))Exec([change]);
                }
                if (order.State == OrderStates.Done && order.Canceled) Exec(_ctl.OnCanceled(tag, Now));
                else if (order.State == OrderStates.Failed) Exec(_ctl.OnRejected(tag, Now, order.BrokerCancellationReason ?? "Failed"));
                if (order.State == OrderStates.Done && !order.Canceled && order.Unfilled > 0 && order.Unfilled < order.QuantityToFill)
                    Exec(_ctl.OnCanceled(tag, Now));   // Rest verfallen nach Teilfill
            }
        }

        protected override void OnOrderRegisterFailed(AtasOrder order, string message)
        {
            base.OnOrderRegisterFailed(order, message);
            lock (_lk) { if (_ctl is not null && Mine(order)) Exec(_ctl.OnRejected(order.Comment!, Now, message)); }
        }

        protected override void OnOrderCancelFailed(AtasOrder order, string message)
        {
            base.OnOrderCancelFailed(order, message);
            lock (_lk) { if (_ctl is not null && Mine(order)) Log("cancel-failed", order.Comment + ": " + message); }
        }

        protected override void OnOrderModifyFailed(AtasOrder order, AtasOrder newOrder, string error)
        {
            base.OnOrderModifyFailed(order, newOrder, error);
            lock (_lk)
            {
                if (_ctl is null || !Mine(order)) return;
                Log("modify-failed", order.Comment + ": " + error);
                Exec(_ctl.FlattenOwn(Now, ReportedNet()));   // Schutz passt nicht zur Menge → eigene Position schließen
            }
        }

        protected override void OnNewMyTrade(MyTrade myTrade)
        {
            base.OnNewMyTrade(myTrade);
            lock (_lk)
            {
                var tag = myTrade.Order?.Comment;
                if (_ctl is null || myTrade.Order==null || !Mine(myTrade.Order) || !_seenMyTrades.Add(myTrade.Id ?? (tag + myTrade.Time.Ticks))) return;
                if (Utc(myTrade.Time) < Utc(_createdUtc).AddMinutes(-1) && !_orders.ContainsKey(tag!)) return;   // alte Ausführungen aus der Historie
                bool done = myTrade.Order is { } o && (o.Unfilled <= 0 || o.State == OrderStates.Done);
                decimal? fee = myTrade.Commission;
                Exec(_ctl.OnFill(tag!, (int)myTrade.Volume, myTrade.Price, Utc(myTrade.Time), Now, fee, fee is null ? "nicht gemeldet" : "ATAS (MyTrade.Commission)", done));
            }
        }

        protected override void OnCurrentPositionChanged()
        {
            base.OnCurrentPositionChanged();
            lock (_lk) { int n = ReportedNet(); if (_ctl is not null && n != int.MinValue && Identity()) _ctl.OnReportedPosition(n, Now); }
        }
}
