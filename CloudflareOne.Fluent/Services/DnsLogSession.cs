using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using CloudflareOne.Core;

namespace CloudflareOne_Fluent.Services;

internal sealed class DnsLogSession(WarpClient client, string executable)
{
    private readonly Channel<string> _records = Channel.CreateBounded<string>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });
    private Process? _listener;
    private ChildProcessJob? _listenerJob;
    private Task? _readTask;
    private Task? _errorTask;
    internal bool IsActive { get; private set; }
    internal DateTimeOffset Deadline { get; private set; }

    internal async Task StartAsync(CancellationToken token)
    {
        while (_records.Reader.TryRead(out _)) { }
        await client.SetDnsLoggingAsync(true, token);
        IsActive = true;
        Deadline = DateTimeOffset.UtcNow.AddMinutes(10);
        _readTask = _errorTask = null;
        try
        {
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "--json", "--no-ansi", "--listen", "status" }) start.ArgumentList.Add(argument);
            _listener = Process.Start(start) ?? throw new IOException("The WARP DNS listener could not be started.");
            _listenerJob = ChildProcessJob.Attach(_listener);
            _readTask = ReadRecordsAsync(_listener.StandardOutput);
            _errorTask = DrainErrorsAsync(_listener.StandardError);
        }
        catch
        {
            try { await StopAsync(); }
            finally { await StopListenerAsync(); }
            throw;
        }
    }

    private async Task ReadRecordsAsync(StreamReader reader)
    {
        var line = new StringBuilder();
        var buffer = new char[4096];
        var oversized = false;
        int count;
        while ((count = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            for (var i = 0; i < count; i++)
            {
                var character = buffer[i];
                if (character == '\n')
                {
                    if (!oversized && line.Length > 0)
                    {
                        using var json = JsonDocument.Parse(line.ToString());
                        var root = json.RootElement;
                        if (root.ValueKind == JsonValueKind.Object && !root.TryGetProperty("status", out _))
                        {
                            if (root.TryGetProperty("error", out var error)) throw new WarpException("DnsLogFailed", error.ToString());
                            var record = root.ToString();
                            _records.Writer.TryWrite(record.Length <= 4096 ? record : record[..4096] + "…");
                        }
                    }
                    line.Clear();
                    oversized = false;
                }
                else if (!oversized)
                {
                    if (line.Length >= 65536) { line.Clear(); oversized = true; }
                    else line.Append(character);
                }
            }
    }

    private static async Task DrainErrorsAsync(StreamReader reader)
    {
        var buffer = new char[1024];
        while (await reader.ReadAsync(buffer).ConfigureAwait(false) > 0) { }
    }

    internal async Task<IReadOnlyList<string>> ReadAsync()
    {
        if (!IsActive) return [];
        if (_readTask?.IsFaulted == true) await _readTask;
        if (_listener?.HasExited == true) throw new WarpException("DnsLogStopped", "The WARP DNS listener stopped. Check the service and start a new logging session.");
        var records = new List<string>();
        while (records.Count < 200 && _records.Reader.TryRead(out var line)) records.Add(line);
        return records;
    }

    internal async Task StopAsync()
    {
        if (!IsActive) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        await client.SetDnsLoggingAsync(false, timeout.Token);
        IsActive = false;
        await StopListenerAsync();
    }

    private async Task StopListenerAsync()
    {
        _listenerJob?.Dispose();
        _listenerJob = null;
        if (_listener is { } process)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            try { if (_readTask is not null) await _readTask; }
            catch (Exception error) when (error is IOException or JsonException or WarpException) { Trace.TraceWarning($"DNS listener ended: {error.GetType().Name}"); }
            if (_errorTask is not null) await _errorTask;
            process.Dispose();
            _listener = null;
        }
    }
}
