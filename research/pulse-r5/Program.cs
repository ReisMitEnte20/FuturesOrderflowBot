using TradingBot.DevDashboard.Services.PulseLab;
using TradingBot.TickStore;
using System.Text.Json;

if (args is ["bars", var csv, var output]) { Study.Run(csv, output); return; }
if (args is ["serve", var dir])
{
    var builder = WebApplication.CreateBuilder();
    builder.Services.AddSingleton(new PulseFeed(() => dir, Directory.GetCurrentDirectory()));
    var app = builder.Build();
    PulseFeed.Map(app.MapGroup("/api/demo"));
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
        Path.GetFullPath("dashboard/public"))
    });
    app.Run("http://127.0.0.1:5919");
    return;
}
if (args is ["ticks", var previous, var path])
{
    var day = Tape.Day(Profile.Read(path).First().t);
    var tape = new Tape(Profile.Compute(Profile.Read(previous), day));
    foreach (var x in Profile.Read(path)) tape.Push(x);
    Console.WriteLine(JsonSerializer.Serialize(tape.View())); return;
}
Checks.Run();
string test = Directory.CreateTempSubdirectory("pulse-test-").FullName;
try
{
    var f = Path.Combine(test, "test.jsonl");
    var t = new DateTimeOffset(2026, 12, 21, 14, 30, 0, TimeSpan.Zero);
    var tape = new Tape(100000);
    var part = new PulseFeed.Part();
    var line = TickLine.Format(Tick.Utc(t.UtcDateTime, 25000, 2, Aggressor.Buy)) + "\n";
    void Read() => part.Append(f, tape, t.Date, t.AddMinutes(2));
    File.WriteAllText(f, line + line[..20]); Read(); Read();
    if (tape.Prints != 1) throw new Exception("incomplete or duplicated print");
    File.AppendAllText(f, line[20..]); Read();
    if (tape.Prints != 2) throw new Exception("same timestamp lost");
    File.WriteAllText(f, "");
    try { Read(); throw new Exception("truncation missed"); } catch (InvalidDataException) { }
    Console.WriteLine("Recorder: append, tie, truncation OK");
}
finally { Directory.Delete(test, true); }
