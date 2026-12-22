namespace PulseSim;
public record DemoGateResult(bool OrdersAllowed,IReadOnlyList<string> Blockers,string SimulatorId);
public record Br0Signal(string Id,string Kind,string Session,string Day,bool Long,DateTimeOffset DecidedAt,decimal RefPrice,decimal Stop,string Reason);
static class Br0Core {
 public static decimal RoundToTick(decimal x,decimal t)=>Math.Round(x/t,MidpointRounding.AwayFromZero)*t;
 public static bool StopOnLossSide(bool buy,decimal x,decimal stop,decimal t)=>stop>0 && (buy?x-stop:stop-x)>=t;
 public static decimal Target(bool buy,decimal x,decimal stop,decimal t)=>RoundToTick(x+2*(x-stop),t);
}
/// <summary>Tagesbuch (risk.json). Regeln unverändert aus 1.0.0 (Codex): 125 USD Planrisiko, 6 Ticks Reserve, 1 USD Roundturn, max. 5 MNQ,
/// 10 Einstiege / 3 London, +350 / −250 USD realisiert, Pause bis zur übernächsten Minute nach dem Ausstieg.
/// 1.1.0: <see cref="Locked"/> sperrt den Rest des Handelstags, wenn das Ergebnis eines früheren Laufs unbekannt ist (fail-closed).</summary>
sealed class Risk {
 public const decimal PlanRisk=125m, DayTarget=350m, DayLoss=-250m, ReserveTicks=6m, FeePerRoundturn=1m; public const int MaxQty=5, MaxTrades=10, MaxLondon=3;
 public string Day {get;set;}="";
 public int Trades {get;set;}
 public int London {get;set;}
 public decimal Net {get;set;}
 public long LastExit {get;set;}=-600;
 public bool Busy {get;set;}
 public int Open {get;set;}
 /// <summary>1.1.0: gesetzt = an diesem Handelstag keine neuen Einstiege (z. B. Ausgang eines abgebrochenen Laufs unbekannt).</summary>
 public string? Locked {get;set;}
 /// <summary>Grund, warum <see cref="Size"/> 0 liefert (null = Größe &gt; 0). Gleiche Bedingungen und Reihenfolge wie Size.</summary>
 public string? Why(Br0Signal s){
  if(Locked!=null)return "Tagessperre: "+Locked;
  if(Busy||Open!=0)return "Position oder Order offen";
  if(Day!=s.Day)return "Tagesbuch gehört zu "+Day;
  if(Trades>=MaxTrades)return $"Tageslimit {MaxTrades} Einstiege erreicht";
  if(s.Session=="London"&&London>=MaxLondon)return $"London-Limit {MaxLondon} Einstiege erreicht";
  if(Net>=DayTarget)return $"Tagesziel +{DayTarget:0} USD erreicht";
  if(Net<=DayLoss)return $"Tagesverlust {DayLoss:0} USD erreicht";
  if(s.DecidedAt.ToUnixTimeSeconds()/60-LastExit/60<=1)return "Pause nach Ausstieg (bis zur übernächsten Minute)";
  decimal dist=(s.RefPrice-s.Stop)*(s.Long?4:-4);
  if(dist<=0)return "Stop liegt nicht auf der Verlustseite des Minuten-Opens";
  return Size(s)==0?$"Kein MNQ passt ins Budget ({PerContract(s):0.00} USD je MNQ > {Budget:0.00} USD)":null;
 }
 public decimal Budget=>Math.Min(PlanRisk,250+Net);
 public static decimal PerContract(Br0Signal s)=>((s.RefPrice-s.Stop)*(s.Long?4:-4)+ReserveTicks)*.5m+FeePerRoundturn;
 public int Size(Br0Signal s){
  if(Locked!=null||Busy||Open!=0||Day!=s.Day||Trades>=10||s.Session=="London"&&London>=3||Net>=350||Net<=-250||s.DecidedAt.ToUnixTimeSeconds()/60-LastExit/60<=1)return 0;
  decimal dist=(s.RefPrice-s.Stop)*(s.Long?4:-4);
  return dist<=0?0:Math.Min(5,(int)(Math.Min(125m,250+Net)/((dist+6)*.5m+1)));
 }
 public void Apply(DemoEvent e){
  if(e.Type=="entry-send")Busy=true;
  if(e.Type=="fill"){
   bool entry=e.Tag!.EndsWith(":E");
   if(entry&&Open==0){Trades++;if(e.Session=="London")London++;}
   int q=e.Qty!.Value;
   bool buySide=entry||e.Tag.EndsWith(":R");
   Open+=buySide?q:-q;
   Net+=(buySide?-1:1)*(e.Side=="Long"?1:-1)*q*e.Px!.Value*2-q*.5m;
   if(!entry)LastExit=DateTimeOffset.Parse(e.Mt??e.T).ToUnixTimeSeconds();
  }
  if(e.Type is "exit" or "no-trade")Busy=Open!=0;
 }
}
sealed class Engine {
 public static readonly RollCalendar Calendar=RollCalendar.Parse(new StreamReader(typeof(Engine).Assembly.GetManifestResourceStream("rolls.json")!).ReadToEnd());
 static readonly TimeZoneInfo NY=TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), UK=TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
 public static DateOnly Day(DateTimeOffset t)=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t,NY).DateTime.AddHours(6));
 public static (string session,int index,int end) Window(DateTimeOffset t){
  var ny=TimeZoneInfo.ConvertTime(t,NY);var uk=TimeZoneInfo.ConvertTime(t,UK);
  if(ny.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)return ("Pause",-1,0);
  int n=ny.Hour*60+ny.Minute-570,l=uk.Hour*60+uk.Minute-480;
  return n>=0&&n<150?("NewYork",n,145):l>=0&&l<180?("London",l,175):("Pause",-1,0);
 }
 /// <summary>1.1.0: Am CME-Rolltag stammt das NY-Vortagsprofil aus dem alten Kontrakt. Die R5-Studie handelt dort nicht (prior = 0) –
 /// der Adapter jetzt ebenso. Ohne diese Sperre erzeugte 1.0.0 am 16.03.2026 zwei Trades, die es in der Studie nicht gibt.</summary>
 public static bool IsRollDay(DateOnly day)=>Calendar.Entries.Any(e=>e.RollDate==day);
 DateOnly profileDay; int count; Dictionary<int,long> volume=new();
 Detector? det; string key="";
 public int Poc; public string Note="Vorlauf";
 // ---- 1.1.0: nur lesende Telemetrie (keine Regeländerung) ----
 public string PocReason="noch kein Handelsfenster";
 public DateOnly? PocDay; public DateOnly? WindowDay; public string WindowSession="";
 public int WindowIndex=-1, WindowEnd;
 public int ProfileCount=>count; public DateOnly ProfileDay=>profileDay;
 public Detector? Detector=>det;
 public AnchorSignal? LastSignal;
 public AnchorSignal? Add(Bar b,IEnumerable<(int p,long v)> levels){
  var t=DateTimeOffset.FromUnixTimeSeconds(b.T);
  var (s,i,end)=Window(t);WindowSession=s;WindowIndex=i;WindowEnd=end;if(i<0){Note="Außerhalb der Fenster";return null;}
  var day=Day(t);
  if(key!=day.ToString("O")+s){
   key=day.ToString("O")+s;
   var prev=day.AddDays(day.DayOfWeek==DayOfWeek.Monday?-3:-1);
   bool roll=IsRollDay(day);
   Poc=!roll&&profileDay==prev&&count==150?volume.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key).FirstOrDefault().Key:0;
   PocDay=prev;WindowDay=day;
   PocReason=roll?$"CME-Rolltag {day:dd.MM.yyyy}: Vortagsprofil stammt aus dem alten Kontrakt – heute keine Einstiege (wie Studie)"
    :profileDay!=prev?$"NY-Profil vom {prev:dd.MM.yyyy} nicht im Chart (Feiertag oder zu wenig Historie)"
    :count!=150?$"NY-Profil vom {prev:dd.MM.yyyy} unvollständig ({Math.Max(count,0)}/150 Minuten mit passendem Footprint)"
    :"NY-Profil vollständig (150/150 Minuten)";
   det=new(Poc);
  }
  if(s=="NewYork"){
   if(profileDay!=day){profileDay=day;volume.Clear();count=0;}
   long total=0;
   foreach(var (p,v) in levels){volume[p]=volume.GetValueOrDefault(p)+v;total+=v;}
   count=count==i&&total>0&&total==b.V?count+1:-1;
  }
  if(det==null||i!=det.Bars.Count||b.V<=0){det=null;Note="M1-Lücke";return null;}
  var signal=det.Add(b);Note=det.Note;
  var r=i+1<end?signal:null;
  if(r!=null)LastSignal=r;
  return r;
 }
}
