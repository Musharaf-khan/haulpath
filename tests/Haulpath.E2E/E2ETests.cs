using System.Diagnostics;
using System.Net.Http.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Data.SqlClient;

namespace Haulpath.E2E;

// Requires `make up` (docker compose). Run with `make e2e`.
public class E2ETests
{
    const string Sb = "Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;";
    const string Sql = "Server=localhost,1433;Database=haulpath;User Id=sa;Password=Haulpath_Dev#1234;TrustServerCertificate=True";
    static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:8080") };

    static async Task<T> Eventually<T>(Func<Task<T>> f, Func<T, bool> ok, int seconds = 30)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds); T v = await f();
        while (!ok(v) && DateTime.UtcNow < end) { await Task.Delay(500); v = await f(); }
        return v;
    }

    static async Task<int> Count(string sql, params (string, object)[] p)
    {
        await using var c = new SqlConnection(Sql); await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        foreach (var (k, v) in p) cmd.Parameters.AddWithValue(k, v);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    static async Task<int> DlqCount()
    {
        await using var c = new ServiceBusClient(Sb);
        await using var r = c.CreateReceiver("load-posted", new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
        return (await r.PeekMessagesAsync(100)).Count;
    }

    [Fact]
    public async Task Posted_load_creates_one_match()
    {
        var r = await Http.PostAsJsonAsync("/loads", new { region = "TX", equipment = "reefer", weightLbs = 9000 });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<Dictionary<string, Guid>>())!["loadId"];
        var n = await Eventually(() => Count("select count(*) from Matches where LoadId=@id", ("@id", id)), x => x == 1);
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task Poison_message_lands_in_DLQ()
    {
        var before = await DlqCount();
        await using var c = new ServiceBusClient(Sb);
        await c.CreateSender("load-posted").SendMessageAsync(new ServiceBusMessage("{definitely not json"));
        var after = await Eventually(DlqCount, x => x > before);
        Assert.True(after > before);
    }

    [Fact]
    public async Task Replay_moves_dead_letters_back_to_main_queue()
    {
        await using var c = new ServiceBusClient(Sb);
        await c.CreateSender("load-posted").SendMessageAsync(new ServiceBusMessage("{poison for replay"));
        await Eventually(DlqCount, x => x > 0);
        var psi = new ProcessStartInfo("dotnet", "run --project ../../../../../tools/dlq-replay") { RedirectStandardOutput = true };
        psi.Environment["SERVICEBUS_CONNECTION_STRING"] = Sb;
        using var p = Process.Start(psi)!;
        var output = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        Assert.Matches(@"replayed [1-9]", output);
    }
}
