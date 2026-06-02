// Fox.PathServer — stub TCP server for fox::fs::impl::FallbackResolver
//
// Protocol (reverse-engineered from FallbackResolver::SetupPdu / Recvl):
//
//   PDU format (both directions):
//     bytes [0..3]  : 0x00000000  (four zero bytes; unused header field)
//     bytes [4..7]  : big-endian uint32 — JSON payload length
//     bytes [8..N]  : UTF-8 JSON payload  (N = 8 + json_length - 1)
//
//   IMPORTANT: the game calls recv(buf, 0x800) exactly once per PDU and
//   checks that the return value equals json_length + 8.  The entire PDU
//   must therefore arrive in a single TCP segment — always send it as one
//   combined buffer, never as separate header + body writes.
//
//   FallbackResolver sends queries; this server sends responses.
//
//   Query types (field "query" in the JSON):
//     1  GetCode          { query:1, title:"<str>", vpath:"<str>" }
//                          → { "code": <uint64> }
//
//     2  Resolve          { query:2, title:"<str>", code:<uint64> }
//                          → { "vpath": "<str>" }
//                          (empty vpath ⇒ not found)
//
//     3  UpdateDevExts    { query:3, title:"<str>" }
//                          → { "extensions": ["<ext>", …] }
//                          (null-terminated array consumed by RegisterPathExtensions)
//
//     4  ReserveCode      { query:4, title:"<str>", vpath:"<str>" }
//                          → { "code": <uint64> }
//
//   All other query values get an { "error": "…" } response that the client
//   ignores (it doesn't check for error fields).
//
// Usage:
//   Fox.PathServer [--port <n>] [--db <path-to-json-dict>]
//
//   --port  Listening port (default 9801, matches FallbackResolver::Bind).
//   --db    Optional path-dictionary JSON file for Resolve / GetCode queries.
//           Format: { "paths": { "<decimal-uint64>": "<vpath>", … } }
//           Keys are StrCode64 hashes as decimal strings.
//
// The game tries 10.184.137.207 first, then ENV_DEVHOST_IP.
// Set  ENV_DEVHOST_IP=127.0.0.1  (or your machine's LAN IP) so that the
// FallbackResolver::Bind call succeeds when running locally.

using System;
using System.Buffers.Binary;
using Fox.FileSystem;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Fox.PathServer;

static class Program
{
    const int Port = 9801;

    static async Task<int> Main(string[] args)
    {
        int port = Port;

        string[] explicitPaths = File.ReadAllLines("ExplicitPathDictionary.txt");
        PathCodeResolver.LoadExplicitDictionary(explicitPaths);
        
        string[] basePaths = File.ReadAllLines("PathDictionary.txt");
        PathCodeResolver.LoadDictionary(basePaths);

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Console.WriteLine($"FoxPath server listening on 0.0.0.0:{port}");
        Console.WriteLine("Press Ctrl+C to stop.\n");

        while (true)
        {
            var client = await listener.AcceptTcpClientAsync();
            _ = Task.Run(() => HandleClientAsync(client));
        }
    }

    // ── Client handler ───────────────────────────────────────────────────────

    static async Task HandleClientAsync(TcpClient client)
    {
        string ep = client.Client.RemoteEndPoint?.ToString() ?? "?";
        Console.WriteLine($"CONNECTED: [{ep}]");

        using (client)
        {
            var stream = client.GetStream();
            var header = new byte[8];

            try
            {
                while (true)
                {
                    if (!await ReadExactAsync(stream, header, 8))
                        break;

                    uint jsonLen = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
                    if (jsonLen == 0 || jsonLen > 65536)
                    {
                        Console.Error.WriteLine($"ERROR: [{ep}] bad payload length {jsonLen}");
                        break;
                    }

                    byte[] body = new byte[jsonLen];
                    if (!await ReadExactAsync(stream, body, jsonLen))
                        break;

                    string reqJson = Encoding.UTF8.GetString(body);
                    //Console.WriteLine($"[{ep}] << {reqJson.Trim()}");

                    string respJson = Dispatch(reqJson);
                    //Console.WriteLine($"[{ep}] >> {respJson}");

                    await SendMessageAsync(stream, respJson);
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is ObjectDisposedException)
            {
                /* normal disconnect */
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"ERROR: [{ep}] {ex.Message}");
            }
        }

        Console.WriteLine($"DISCONNECTED: [{ep}]");
    }

    // ── Request dispatcher ───────────────────────────────────────────────────

    static string Dispatch(string josnString)
    {
        try
        {
            var json = JsonNode.Parse(josnString);
            if (json is null)
                return ErrorResp("Null JSON");

            if (json["query"] is null)
                return ErrorResp("No query");

            if (json["title"] is null)
                return ErrorResp("No title");

            int query = json["query"].GetValue<int>();
            string title = json["title"].GetValue<string>();

            switch (query)
            {
                case 1:
                    if (json["vpath"] is null)
                        return ErrorResp("No vpath");
                    
                    return GetCode(title, json["vpath"].GetValue<string>());
                case 2:
                    if (json["code"] is null)
                        return ErrorResp("No code");
                    
                    return Resolve(title, json["code"].GetValue<ulong>());
                case 3:
                    return UpdateDevExtensions(title);
                case 4:
                    if (json["vpath"] is null)
                        return ErrorResp("No vpath");
                    
                    return ReserveCode(title, json["vpath"].GetValue<string>());
                default:
                    return ErrorResp($"unknown query type {query}");
            }
        }
        catch (Exception ex)
        {
            return ErrorResp(ex.Message);
        }
    }

    // ── Query handlers ───────────────────────────────────────────────────────

    // query=1  vpath → code
    // FallbackResolver::GetCode sends {query:1, vpath, title} and reads back "code".
    static string GetCode(string title, string vpath)
    {
        PathCode code = new PathCode(vpath);
        
        Console.WriteLine($"GetCode: {title} | {vpath} -> {code}");
        
        return CodeResp(HashingBitConverter.PathCodeToUInt64(code));
    }

    // query=2  code → vpath
    // FallbackResolver::Resolve sends {query:2, code, title} and reads back "vpath".
    static string Resolve(string title, ulong code)
    {
        PathCode pathCode = HashingBitConverter.ToPathCode(code);
        string? vpath = PathCodeResolver.ExplicitResolve(pathCode);
        
        Console.WriteLine($"Resolve: {title} | {pathCode} -> {vpath}{(vpath == null ? $" -> {PathCodeResolver.Resolve(pathCode)}" : "")}");
        
        return VpathResp(vpath ?? string.Empty); // empty → "not found" to the caller
    }

    // query=3  title → extension list
    // FallbackResolver::UpdateDevExtensions sends {query:3, title} and reads back
    // "extensions" (string array, null-terminated before passing to RegisterPathExtensions).
    static string UpdateDevExtensions(string title)
    {
        Console.WriteLine($"UpdateDevExtensions: {title} | -> {PathCodeResolver.Extensions.Length}");
        
        return JsonSerializer.Serialize(new { extensions = PathCodeResolver.Extensions });
    }

    // query=4  vpath → reserved code
    // FallbackResolver::ReserveCode sends {query:4, vpath, title} and reads back "code".
    static string ReserveCode(string title, string vpath)
    {
        // Stub: always returns 0 (caller checks only that it received a valid response).
        PathCode pathCode = HashingBitConverter.ToPathCode(0);
        
        Console.WriteLine($"ReserveCode: {title} | {vpath} -> {pathCode}");
        
        return CodeResp(HashingBitConverter.PathCodeToUInt64(pathCode));
    }

    // ── Response helpers ─────────────────────────────────────────────────────

    static string CodeResp(ulong code)   => JsonSerializer.Serialize(new { code });
    static string VpathResp(string path) => JsonSerializer.Serialize(new { vpath = path });
    static string ErrorResp(string msg)  => JsonSerializer.Serialize(new { error = msg });

    // ── Wire I/O ─────────────────────────────────────────────────────────────

    // Send one framed PDU:  [0x00000000][big-endian uint32 length][json bytes]
    // The game calls recv(buf, 0x800) once and validates by checking that the
    // return value equals json_length + 8, so the entire PDU must arrive in a
    // single TCP segment — write it as one buffer.
    static async Task SendMessageAsync(NetworkStream stream, string json)
    {
        byte[] body   = Encoding.UTF8.GetBytes(json);
        byte[] packet = new byte[8 + body.Length];                  // [0..3] stay zero
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), (uint)body.Length);
        body.CopyTo(packet, 8);

        await stream.WriteAsync(packet);
    }

    // Read exactly 'count' bytes, returning false on clean EOF.
    static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buf, uint count)
    {
        int offset = 0;
        int remaining = (int)count;
        while (remaining > 0)
        {
            int n = await stream.ReadAsync(buf.AsMemory(offset, remaining));
            if (n == 0) return false;
            offset    += n;
            remaining -= n;
        }
        return true;
    }
}
