using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

/// <summary>
/// HTTP-Endpunkte unter /api/research/nexus (PROJECT NEXUS). Lab: nur lesen. Blind: Protokoll mit serverseitigem Cursor.
/// Keine Orders, keine Broker-Anbindung, keine Kontodaten.
/// </summary>
public static class NexusEndpoints
{
    public static void MapNexus(this IEndpointRouteBuilder app, string corsPolicy)
    {
        var g = app.MapGroup("/api/research/nexus").RequireCors(corsPolicy);

        g.MapGet("/lab/sessions", (NexusLabService lab, NexusBlindService blind) => Json(lab.Sessions(blind.RevealedSessionIds())));
        g.MapGet("/lab/sessions/{id}", (string id, int? toMs, HttpContext ctx, NexusLabService lab) =>
        {
            var (st, json, err) = lab.LabWindow(id, toMs);
            return st == 200 ? Bytes(ctx, json!) : Results.Json(new { error = err }, statusCode: st);
        });
        g.MapGet("/lab/sessions/{id}/decisions", (string id, NexusLabService lab) =>
        {
            var (st, body) = lab.LabDecisions(id);
            return Json(body, st);
        });

        g.MapGet("/blind/status", (NexusBlindService b) => Guard(() => Json(b.Status())));
        g.MapGet("/blind/sessions", (NexusBlindService b) => Guard(() => Json(b.Sessions())));
        g.MapPost("/blind/start", (NexusStartRequest? req, HttpContext ctx, NexusBlindService b) =>
            Guard(() => Bytes(ctx, b.Start(req ?? new NexusStartRequest(null, null)))));
        g.MapPost("/blind/{runId}/advance", (string runId, NexusAdvanceRequest req, HttpContext ctx, NexusBlindService b) =>
            Guard(() => Bytes(ctx, b.Advance(runId, req))));
        g.MapGet("/blind/{runId}/window", (string runId, bool? full, HttpContext ctx, NexusBlindService b) =>
            Guard(() => Bytes(ctx, b.Window(runId, full ?? false))));
        g.MapPost("/blind/{runId}/decide", (string runId, NexusDecideRequest req, NexusBlindService b) => Guard(() => Json(b.Decide(runId, req))));
        g.MapPost("/blind/{runId}/finish", (string runId, NexusBlindService b) => Guard(() => Json(b.Finish(runId))));
        g.MapGet("/blind/{runId}/reveal", (string runId, NexusBlindService b) => Guard(() => Json(b.Reveal(runId))));
        g.MapGet("/blind/{runId}/verify", (string runId, NexusBlindService b) => Guard(() => Json(b.Verify(runId))));
    }

    private static IResult Json(JsonObject o, int status = 200) => Results.Content(o.ToJsonString(), "application/json", statusCode: status);

    private static IResult Guard(Func<IResult> f)
    {
        try { return f(); }
        catch (NexusBlindException ex) { return Results.Json(new { error = ex.Message }, statusCode: ex.Status); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { return Results.Json(new { error = "Speicher-/Datenfehler: " + ex.Message }, statusCode: 500); }
    }

    /// <summary>Große Fenster komprimiert senden (der Browser entpackt selbst).</summary>
    private static IResult Bytes(HttpContext ctx, byte[] json)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (json.Length > 128 * 1024 && ctx.Request.Headers.AcceptEncoding.ToString().Contains("gzip", StringComparison.OrdinalIgnoreCase))
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(json);
            ctx.Response.Headers.ContentEncoding = "gzip";
            ctx.Response.Headers.Vary = "Accept-Encoding";
            return Results.Bytes(ms.ToArray(), "application/json");
        }
        return Results.Bytes(json, "application/json");
    }
}
