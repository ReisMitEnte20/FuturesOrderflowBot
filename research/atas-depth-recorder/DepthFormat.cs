using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace FobDepth
{
    // Dateiformat „fob-depth-1“ (Beschreibung: README.md). Reiner .NET-Code OHNE ATAS-Typen: wird in den Indikator
    // eingebaut UND von tests/TradingBot.Tests direkt mitkompiliert (Link), damit Format und Schreiber ohne ATAS testbar sind.
    //
    // Datei:  "FOBDEPTH" | u16 Version=1 | u16 Flags=0 | u32 Kopf-Länge n | Kopf-JSON (UTF-8, n Bytes) | u32 CRC32(Kopf-JSON)
    // Blöcke: u32 "FBLK" | u8 Codec (0 roh, 1 Deflate RFC 1951) | u8 0 | u16 0 | u32 gespeicherte Länge | u32 Rohlänge
    //         | u32 Datensätze | u32 CRC32(Bytes 4..20 des Blockkopfs + gespeicherte Nutzdaten) | Nutzdaten
    // Datensatz (im entpackten Block): u8 Typ | u32 Länge L | L Bytes. Unbekannte Typen überspringt der Leser; längere
    // Datensätze bekannter Typen sind erlaubt (neue Felder nur hinten anhängen). Alles Little-Endian.
    // Zeiten: .NET-Ticks (100 ns seit 0001-01-01, UTC). Preis/Menge: Ganzzahl × 1e8 (exakt bis 8 Nachkommastellen).

    public enum DepthSide : byte { Bid = 0, Ask = 1 }

    /// <summary>Art der Änderung, abgeleitet aus dem Spiegel des Recorders (Preis/Menge selbst sind immer roh von ATAS).</summary>
    public enum DepthChange : byte { Add = 1, Update = 2, Delete = 3, Same = 4, DeleteUnknown = 5 }

    public enum TradeSide : byte { Unknown = 0, Buy = 1, Sell = 2 }

    public enum SnapshotReason : byte { Start = 1, Periodic = 2, AfterGap = 3, FileStart = 4, ProviderChanged = 5, Resume = 6, Retry = 7 }

    public enum GapReason : byte { RecorderStart = 1, NoDepthEvents = 2, ProviderChanged = 3, SpacePaused = 4, WriteError = 5 }

    public readonly record struct LevelE8(long Price, long Volume);

    public static class DepthFormat
    {
        public const string FormatName = "fob-depth-1";
        public const ushort Version = 1;
        public const uint BlockMagic = 0x4B4C4246;            // "FBLK" als Little-Endian-u32
        public const long Scale = 100_000_000L;              // Preis/Menge × 1e8
        public const int PreambleBytes = 16, BlockHeaderBytes = 24;
        public const int MaxHeaderBytes = 1 << 20, MaxBlockBytes = 16 << 20;
        public const string Extension = ".fobdepth", PartExtension = ".fobdepth.part", MetaExtension = ".meta.json";
        public const byte CodecRaw = 0, CodecDeflate = 1;
        public const byte RecDepth = 0x01, RecTrade = 0x02, RecBbo = 0x03, RecSnapshot = 0x10, RecGap = 0x20, RecHeartbeat = 0x30;
        public const int EventBody = 33, SnapshotFixedBody = 30, GapBody = 25, HeartbeatBody = 32;

        // Flags in DEPTH/TRADE/BBO
        public const byte FlagSide = 0x01;                   // DEPTH/BBO: 0 = Bid, 1 = Ask
        public const byte TradeSideMask = 0x03;              // TRADE: 0 unbekannt, 1 Kauf-Aggressor, 2 Verkauf-Aggressor
        public const byte ChangeMask = 0x0E;                 // DEPTH: Bits 1..3 = DepthChange
        public const byte FlagBatchEnd = 0x10;               // letzter Datensatz eines ATAS-Pakets (MarketDepthsChanged/OnNewTrades)
        public const byte FlagInexact = 0x20;                // Preis/Menge nicht exakt als Ganzzahl × 1e8 darstellbar
        // Flags in SNAPSHOT
        public const byte SnapUnavailable = 0x01;            // ATAS lieferte kein Orderbuch (Fehler/fehlender Anbieter) – Buch unbekannt
        public const byte SnapDuplicates = 0x02;             // ATAS lieferte doppelte Preise (letzter Wert behalten)

        public static ReadOnlySpan<byte> Magic => "FOBDEPTH"u8;

        /// <summary>Wert × 1e8 als Ganzzahl. Nicht exakt darstellbar oder außerhalb des Bereichs → <paramref name="inexact"/> = true (nie stillschweigend).</summary>
        public static long ToE8(decimal value, ref bool inexact)
        {
            const decimal Limit = 90_000_000_000m;           // 9e10 × 1e8 < long.MaxValue
            if (value > Limit || value < -Limit) { inexact = true; return value > 0 ? long.MaxValue : long.MinValue; }
            decimal s = value * Scale, r = decimal.Round(s, 0, MidpointRounding.AwayFromZero);
            if (r != s) inexact = true;
            return (long)r;
        }

        public static decimal FromE8(long v) => v / (decimal)Scale;

        public static long UtcTicks(DateTime t) => t == default ? 0 : (t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : t).Ticks;
    }

    /// <summary>CRC-32 (IEEE 802.3, Polynom 0xEDB88320) – identisch mit zlib.crc32 in Python.</summary>
    public static class Crc32
    {
        private static readonly uint[] Table = Build();

        private static uint[] Build()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public static uint Append(uint crc, ReadOnlySpan<byte> data)
        {
            uint c = ~crc;
            for (int i = 0; i < data.Length; i++) c = Table[(c ^ data[i]) & 0xFF] ^ (c >> 8);   // kein foreach über Span (älterer csc gegen .NET-10-Bibliotheken)
            return ~c;
        }

        public static uint Compute(ReadOnlySpan<byte> data) => Append(0, data);
    }

    /// <summary>
    /// Schreibt eine fob-depth-1-Datei nur vorwärts. Während des Schreibens heißt sie „*.fobdepth.part“; erst beim sauberen
    /// Schließen wird sie atomar in „*.fobdepth“ umbenannt. Datensätze sammeln sich im Speicher und gehen als Block mit CRC raus
    /// (ab <see cref="FlushBytes"/> oder bei <see cref="FlushBlock"/>, der Recorder ruft das jede Sekunde). Bei einem Absturz fehlt
    /// höchstens der letzte, noch nicht geschriebene Block; ein halb geschriebener Block wird beim Lesen an der CRC erkannt.
    /// Nicht threadsicher – der Aufrufer sperrt.
    /// </summary>
    public sealed class DepthFileWriter : IDisposable
    {
        private readonly FileStream _fs;
        private readonly bool _compress;
        private readonly IncrementalHash _sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private byte[] _buf = new byte[64 * 1024];
        private int _len, _pendingRecords;
        private bool _closed;

        public string PartPath { get; }
        public string FinalPath { get; }
        public int FlushBytes { get; }
        public long Records { get; private set; }
        public long Blocks { get; private set; }
        public long Bytes { get; private set; }
        public int PendingBytes => _len;
        public int PendingRecords => _pendingRecords;
        public string? Sha256 { get; private set; }

        public DepthFileWriter(string finalPath, string headerJson, bool compress = true, int flushBytes = 256 * 1024)
        {
            if (!finalPath.EndsWith(DepthFormat.Extension, StringComparison.Ordinal)) throw new ArgumentException("Dateiname muss auf .fobdepth enden", nameof(finalPath));
            FinalPath = finalPath;
            PartPath = finalPath + ".part";
            _compress = compress;
            FlushBytes = Math.Clamp(flushBytes, 1024, 4 << 20);
            var header = Encoding.UTF8.GetBytes(headerJson);
            if (header.Length > DepthFormat.MaxHeaderBytes) throw new ArgumentException("Kopf zu groß", nameof(headerJson));
            _fs = new FileStream(PartPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete, 64 * 1024);
            var pre = new byte[DepthFormat.PreambleBytes];
            DepthFormat.Magic.CopyTo(pre);
            BinaryPrimitives.WriteUInt16LittleEndian(pre.AsSpan(8), DepthFormat.Version);
            BinaryPrimitives.WriteUInt16LittleEndian(pre.AsSpan(10), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(pre.AsSpan(12), (uint)header.Length);
            var crc = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc32.Compute(header));
            Out(pre); Out(header); Out(crc);
            _fs.Flush();
        }

        public void Depth(byte flags, long recv, long atas, long price, long volume) => Event(DepthFormat.RecDepth, flags, recv, atas, price, volume);
        public void Trade(byte flags, long recv, long atas, long price, long volume) => Event(DepthFormat.RecTrade, flags, recv, atas, price, volume);
        public void Bbo(byte flags, long recv, long atas, long price, long volume) => Event(DepthFormat.RecBbo, flags, recv, atas, price, volume);

        private void Event(byte type, byte flags, long recv, long atas, long price, long volume)
        {
            var s = Begin(type, DepthFormat.EventBody);
            s[0] = flags;
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(1), recv);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(9), atas);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(17), price);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(25), volume);
            End();
        }

        /// <summary>Vollständiges Buch: ersetzt beim Lesen den ganzen Zustand. Bids absteigend, Asks aufsteigend (sortiert der Aufrufer).
        /// <paramref name="mismatch"/> = Ebenen, in denen der Spiegel des Recorders vom ATAS-Buch abwich (−1 = nicht verglichen).</summary>
        public void Snapshot(SnapshotReason reason, byte flags, long recv, long atas, IReadOnlyList<LevelE8> bids, IReadOnlyList<LevelE8> asks, int mismatch)
        {
            long body = DepthFormat.SnapshotFixedBody + 16L * (bids.Count + asks.Count);
            if (body > DepthFormat.MaxBlockBytes / 2) throw new ArgumentException("Snapshot zu groß");
            var s = Begin(DepthFormat.RecSnapshot, (int)body);
            s[0] = (byte)reason; s[1] = flags;
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(2), recv);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(10), atas);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(18), (uint)bids.Count);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(22), (uint)asks.Count);
            BinaryPrimitives.WriteInt32LittleEndian(s.Slice(26), mismatch);
            int o = DepthFormat.SnapshotFixedBody;
            foreach (var side in new[] { bids, asks })
                foreach (var l in side)
                {
                    BinaryPrimitives.WriteInt64LittleEndian(s.Slice(o), l.Price);
                    BinaryPrimitives.WriteInt64LittleEndian(s.Slice(o + 8), l.Volume);
                    o += 16;
                }
            End();
        }

        /// <summary>Lücke: ab hier ist das Buch beim Lesen ungültig, bis der nächste Snapshot kommt.</summary>
        public void Gap(GapReason reason, long recv, long since, long dropped)
        {
            var s = Begin(DepthFormat.RecGap, DepthFormat.GapBody);
            s[0] = (byte)reason;
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(1), recv);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(9), since);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(17), dropped);
            End();
        }

        /// <summary>Lebenszeichen: der Recorder lief (Stille im Markt ≠ Ausfall des Recorders).</summary>
        public void Heartbeat(long recv, long atas, int bidLevels, int askLevels, int depthCount, int tradeCount)
        {
            var s = Begin(DepthFormat.RecHeartbeat, DepthFormat.HeartbeatBody);
            BinaryPrimitives.WriteInt64LittleEndian(s, recv);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(8), atas);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(16), (uint)Math.Max(0, bidLevels));
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(20), (uint)Math.Max(0, askLevels));
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(24), (uint)Math.Max(0, depthCount));
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(28), (uint)Math.Max(0, tradeCount));
            End();
        }

        private Span<byte> Begin(byte type, int bodyLength)
        {
            if (_closed) throw new ObjectDisposedException(nameof(DepthFileWriter));
            int need = _len + 5 + bodyLength;
            if (need > _buf.Length) Array.Resize(ref _buf, Math.Max(need, _buf.Length * 2));
            _buf[_len] = type;
            BinaryPrimitives.WriteUInt32LittleEndian(_buf.AsSpan(_len + 1), (uint)bodyLength);
            var span = _buf.AsSpan(_len + 5, bodyLength);
            _len = need;
            return span;
        }

        private void End()
        {
            _pendingRecords++;
            Records++;
            if (_len >= FlushBytes) FlushBlock();
        }

        /// <summary>Gesammelte Datensätze als einen Block schreiben (Deflate, wenn kleiner als roh). <paramref name="toDisk"/> = bis auf die Platte.</summary>
        public void FlushBlock(bool toDisk = false)
        {
            if (_closed) return;
            if (_len > 0)
            {
                byte codec = DepthFormat.CodecRaw;
                ReadOnlySpan<byte> stored = _buf.AsSpan(0, _len);
                byte[]? packed = null;
                if (_compress)
                {
                    using var ms = new MemoryStream(_len / 2 + 64);
                    using (var ds = new DeflateStream(ms, CompressionLevel.Fastest, leaveOpen: true)) ds.Write(_buf, 0, _len);
                    if (ms.Length < _len) { packed = ms.ToArray(); stored = packed; codec = DepthFormat.CodecDeflate; }
                }
                var head = new byte[DepthFormat.BlockHeaderBytes];
                BinaryPrimitives.WriteUInt32LittleEndian(head, DepthFormat.BlockMagic);
                head[4] = codec;
                BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(8), (uint)stored.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(12), (uint)_len);
                BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(16), (uint)_pendingRecords);
                uint crc = Crc32.Append(Crc32.Compute(head.AsSpan(4, 16)), stored);
                BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(20), crc);
                // Kopf und Nutzdaten in EINEM Schreibaufruf, damit ein Absturz möglichst keinen halben Block hinterlässt.
                var whole = new byte[head.Length + stored.Length];
                head.CopyTo(whole, 0);
                stored.CopyTo(whole.AsSpan(head.Length));
                Out(whole);
                Blocks++;
                _len = 0;
                _pendingRecords = 0;
            }
            _fs.Flush(toDisk);
        }

        private void Out(byte[] data)
        {
            _fs.Write(data, 0, data.Length);
            _sha.AppendData(data);
            Bytes += data.Length;
        }

        /// <summary>Letzten Block schreiben, auf die Platte bringen, schließen und „.part“ entfernen. Gibt den endgültigen Pfad zurück
        /// (oder den .part-Pfad, falls das Umbenennen scheitert – dann bleibt die Datei als unvollständig markiert, nichts geht verloren).</summary>
        public string Close()
        {
            if (_closed) return File.Exists(FinalPath) ? FinalPath : PartPath;
            try { FlushBlock(toDisk: true); }
            finally
            {
                _closed = true;
                _fs.Dispose();
                Sha256 = Convert.ToHexString(_sha.GetHashAndReset()).ToLowerInvariant();
                _sha.Dispose();
            }
            if (File.Exists(FinalPath)) return PartPath;
            File.Move(PartPath, FinalPath);
            return FinalPath;
        }

        /// <summary>Ohne Umbenennen schließen (z. B. nach einem Schreibfehler): die Datei bleibt „.part“ und ist bis zum letzten ganzen Block lesbar.</summary>
        public void Abandon()
        {
            if (_closed) return;
            _closed = true;
            try { _fs.Dispose(); } catch (IOException) { }
            _sha.Dispose();
        }

        public void Dispose() { if (!_closed) Close(); }
    }

    public abstract record DepthRec(long RecvTicks);
    public sealed record DepthUpdateRec(long RecvTicks, long AtasTicks, DepthSide Side, DepthChange Change, bool BatchEnd, bool Inexact, long Price, long Volume) : DepthRec(RecvTicks);
    public sealed record TradeRec(long RecvTicks, long AtasTicks, TradeSide Side, bool BatchEnd, bool Inexact, long Price, long Volume) : DepthRec(RecvTicks);
    public sealed record BboRec(long RecvTicks, long AtasTicks, DepthSide Side, bool Inexact, long Price, long Volume) : DepthRec(RecvTicks);
    public sealed record SnapshotRec(long RecvTicks, long AtasTicks, SnapshotReason Reason, byte Flags, int Mismatch, IReadOnlyList<LevelE8> Bids, IReadOnlyList<LevelE8> Asks) : DepthRec(RecvTicks);
    public sealed record GapRec(long RecvTicks, GapReason Reason, long SinceTicks, long Dropped) : DepthRec(RecvTicks);
    public sealed record HeartbeatRec(long RecvTicks, long AtasTicks, int BidLevels, int AskLevels, int DepthCount, int TradeCount) : DepthRec(RecvTicks);
    public sealed record UnknownRec(byte Type, int Length) : DepthRec(0);

    /// <summary>Ergebnis des Lesens: Kopf und gefundene Probleme (abgeschnittenes Ende, CRC-Fehler). Die Datensätze kommen gestreamt.</summary>
    public sealed class DepthReadResult
    {
        public string HeaderJson { get; internal set; } = "";
        public bool TruncatedTail { get; internal set; }
        public List<string> Problems { get; } = new();
    }

    /// <summary>Lesen einer fob-depth-1-Datei, Block für Block (nie die ganze Datei im Speicher). Der maßgebliche Leser für die
    /// Forschung ist research/data-engine/depth_reader.py; dieser hier dient Tests und Prüfungen in .NET.</summary>
    public static class DepthFileReader
    {
        public static IEnumerable<DepthRec> Read(string path, DepthReadResult result)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            result.HeaderJson = ReadHeader(fs);
            var bh = new byte[DepthFormat.BlockHeaderBytes];
            while (true)
            {
                long at = fs.Position;
                int got = ReadUpTo(fs, bh);
                if (got == 0) yield break;
                if (got < bh.Length) { result.TruncatedTail = true; yield break; }
                var data = ReadBlock(fs, bh, at, result);
                if (data is null) yield break;
                int o = 0;
                while (o < data.Length) yield return Next(data, ref o);
            }
        }

        /// <summary>Vorspann + Kopf-JSON prüfen (Kennung, Version, Länge, CRC). Fehler = keine fob-depth-Datei → Ausnahme (fail closed).</summary>
        public static string ReadHeader(Stream fs)
        {
            var pre = new byte[DepthFormat.PreambleBytes];
            if (!ReadExact(fs, pre)) throw new InvalidDataException("Datei zu kurz für den Kopf");
            if (!pre.AsSpan(0, 8).SequenceEqual(DepthFormat.Magic)) throw new InvalidDataException("Keine fob-depth-Datei");
            if (BinaryPrimitives.ReadUInt16LittleEndian(pre.AsSpan(8)) != DepthFormat.Version) throw new InvalidDataException("Unbekannte Formatversion");
            uint hl = BinaryPrimitives.ReadUInt32LittleEndian(pre.AsSpan(12));
            if (hl > DepthFormat.MaxHeaderBytes) throw new InvalidDataException("Kopf zu groß");
            var header = new byte[hl + 4];
            if (!ReadExact(fs, header)) throw new InvalidDataException("Kopf abgeschnitten");
            if (Crc32.Compute(header.AsSpan(0, (int)hl)) != BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan((int)hl))) throw new InvalidDataException("Kopf-CRC falsch");
            return Encoding.UTF8.GetString(header, 0, (int)hl);
        }

        /// <summary>Einen Block lesen und prüfen. null = Ende der lesbaren Daten (abgeschnitten oder beschädigt, steht in <paramref name="result"/>).</summary>
        private static byte[]? ReadBlock(Stream fs, byte[] bh, long at, DepthReadResult result)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bh) != DepthFormat.BlockMagic) { result.Problems.Add($"Blockkennung fehlt bei {at}"); return null; }
            uint stored = BinaryPrimitives.ReadUInt32LittleEndian(bh.AsSpan(8)), raw = BinaryPrimitives.ReadUInt32LittleEndian(bh.AsSpan(12));
            if (stored > DepthFormat.MaxBlockBytes || raw > DepthFormat.MaxBlockBytes) { result.Problems.Add($"Blocklänge ungültig bei {at}"); return null; }
            var payload = new byte[stored];
            if (!ReadExact(fs, payload)) { result.TruncatedTail = true; return null; }
            uint crc = Crc32.Append(Crc32.Compute(bh.AsSpan(4, 16)), payload);
            if (crc != BinaryPrimitives.ReadUInt32LittleEndian(bh.AsSpan(20))) { result.Problems.Add($"Block-CRC falsch bei {at}"); return null; }
            byte[] data;
            if (bh[4] == DepthFormat.CodecRaw) data = payload;
            else if (bh[4] == DepthFormat.CodecDeflate) data = Inflate(payload, (int)raw);
            else { result.Problems.Add($"Unbekannter Codec {bh[4]} bei {at}"); return null; }
            if (data.Length != raw) { result.Problems.Add($"Rohlänge falsch bei {at}"); return null; }
            return data;
        }

        private static byte[] Inflate(byte[] packed, int raw)
        {
            var outBuf = new byte[raw];
            using var ds = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            int o = 0, n;
            while (o < raw && (n = ds.Read(outBuf, o, raw - o)) > 0) o += n;
            if (o != raw || ds.ReadByte() != -1) throw new InvalidDataException("Deflate-Länge passt nicht");
            return outBuf;
        }

        private static DepthRec Next(byte[] d, ref int o)
        {
            if (o + 5 > d.Length) throw new InvalidDataException("Datensatzkopf abgeschnitten");
            byte type = d[o];
            long len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o + 1));
            if (o + 5 + len > d.Length) throw new InvalidDataException("Datensatz länger als Block");
            var body = d.AsSpan(o + 5, (int)len).ToArray();
            o += 5 + (int)len;
            return Decode(type, body);
        }

        private static DepthRec Decode(byte type, byte[] b)
        {
            long I64(int at) => BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at));
            int U32(int at) => (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
            void Need(int n) { if (b.Length < n) throw new InvalidDataException($"Datensatz Typ {type} zu kurz"); }
            switch (type)
            {
                case DepthFormat.RecDepth:
                    Need(DepthFormat.EventBody);
                    return new DepthUpdateRec(I64(1), I64(9), (DepthSide)(b[0] & DepthFormat.FlagSide), (DepthChange)((b[0] & DepthFormat.ChangeMask) >> 1),
                        (b[0] & DepthFormat.FlagBatchEnd) != 0, (b[0] & DepthFormat.FlagInexact) != 0, I64(17), I64(25));
                case DepthFormat.RecTrade:
                    Need(DepthFormat.EventBody);
                    return new TradeRec(I64(1), I64(9), (TradeSide)(b[0] & DepthFormat.TradeSideMask), (b[0] & DepthFormat.FlagBatchEnd) != 0,
                        (b[0] & DepthFormat.FlagInexact) != 0, I64(17), I64(25));
                case DepthFormat.RecBbo:
                    Need(DepthFormat.EventBody);
                    return new BboRec(I64(1), I64(9), (DepthSide)(b[0] & DepthFormat.FlagSide), (b[0] & DepthFormat.FlagInexact) != 0, I64(17), I64(25));
                case DepthFormat.RecSnapshot:
                    {
                        Need(DepthFormat.SnapshotFixedBody);
                        long nb = (uint)U32(18), na = (uint)U32(22);
                        if (b.Length < DepthFormat.SnapshotFixedBody + 16 * (nb + na)) throw new InvalidDataException("Snapshot zu kurz");
                        var bids = new List<LevelE8>((int)nb); var asks = new List<LevelE8>((int)na);
                        int o = DepthFormat.SnapshotFixedBody;
                        for (int i = 0; i < nb; i++, o += 16) bids.Add(new LevelE8(I64(o), I64(o + 8)));
                        for (int i = 0; i < na; i++, o += 16) asks.Add(new LevelE8(I64(o), I64(o + 8)));
                        return new SnapshotRec(I64(2), I64(10), (SnapshotReason)b[0], b[1], BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(26)), bids, asks);
                    }
                case DepthFormat.RecGap:
                    Need(DepthFormat.GapBody);
                    return new GapRec(I64(1), (GapReason)b[0], I64(9), I64(17));
                case DepthFormat.RecHeartbeat:
                    Need(DepthFormat.HeartbeatBody);
                    return new HeartbeatRec(I64(0), I64(8), U32(16), U32(20), U32(24), U32(28));
                default:
                    return new UnknownRec(type, b.Length);
            }
        }

        private static bool ReadExact(Stream s, byte[] buf) => ReadUpTo(s, buf) == buf.Length;

        private static int ReadUpTo(Stream s, byte[] buf)
        {
            int o = 0, n;
            while (o < buf.Length && (n = s.Read(buf, o, buf.Length - o)) > 0) o += n;
            return o;
        }
    }
}
