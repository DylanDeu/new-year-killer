using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Killer.Api.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Killer.Tests;

public sealed class GameApiTests
{
    [Fact]
    public async Task StartingGameAssignsUniqueTargetsAndChallenges()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        var startResponse = await client.PostAsync("/api/game/start", null);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var state = await client.GetFromJsonAsync<GameStatus>("/api/game/status");
        Assert.NotNull(state);
        Assert.True(state.ActiveCount == 8, JsonSerializer.Serialize(state.Players));

        var missions = await ReadAllMissions(client, state.Players);
        Assert.Equal(8, missions.Select(mission => mission.TargetName).Distinct().Count());
        Assert.All(missions, mission => Assert.NotEqual(mission.PlayerName, mission.TargetName));
        Assert.Equal(8, missions.Select(mission => mission.Challenge).Distinct().Count());
    }

    [Fact]
    public async Task EliminationTransfersMissionAndCannotBeRepeated()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        await client.PostAsync("/api/game/start", null);
        var state = (await client.GetFromJsonAsync<GameStatus>("/api/game/status"))!;
        var missions = await ReadAllMissions(client, state.Players);
        var killerMission = missions[0];
        var victimId = state.Players.Single(player => player.Name == killerMission.TargetName).Id;
        var victimMission = missions.Single(mission => mission.PlayerId == victimId);

        var response = await client.PostAsJsonAsync("/api/game/eliminations", new EliminationRequest(killerMission.PlayerId, victimId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var transferredMission = await client.GetFromJsonAsync<SecretMission>($"/api/game/mission/{killerMission.PlayerId}");
        Assert.Equal(victimMission.TargetName, transferredMission!.TargetName);
        Assert.Equal(victimMission.Challenge, transferredMission.Challenge);

        var duplicate = await client.PostAsJsonAsync("/api/game/eliminations", new EliminationRequest(killerMission.PlayerId, victimId));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task StatusNeverContainsMissionsAndMissionResponseIsNotCached()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        await client.PostAsync("/api/game/start", null);
        var status = await client.GetStringAsync("/api/game/status");
        Assert.DoesNotContain("Challenge", status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TargetPlayerId", status, StringComparison.OrdinalIgnoreCase);

        var missionResponse = await client.GetAsync("/api/game/mission/1");
        Assert.True(missionResponse.Headers.CacheControl!.NoStore);
        Assert.True(missionResponse.Headers.CacheControl.NoCache);
        Assert.True(missionResponse.Headers.CacheControl.MustRevalidate);
        var mission = await missionResponse.Content.ReadAsStringAsync();
        Assert.Contains("challenge", mission, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("targetPlayerId", mission, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DetectsWinnerAndPersistsGameAcrossServerRestart()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"killer-{Guid.NewGuid():N}.db");
        using (var firstFactory = new TestFactory(databasePath))
        using (var client = firstFactory.CreateClient())
        {
            await client.PostAsync("/api/game/start", null);
            var state = (await client.GetFromJsonAsync<GameStatus>("/api/game/status"))!;
            while (state.ActiveCount > 1)
            {
                var missions = await ReadAllMissions(client, state.Players.Where(player => player.Active).ToArray());
                var mission = missions[0];
                var victimId = state.Players.Single(player => player.Name == mission.TargetName).Id;
                var result = await client.PostAsJsonAsync("/api/game/eliminations", new EliminationRequest(mission.PlayerId, victimId));
                Assert.Equal(HttpStatusCode.OK, result.StatusCode);
                state = (await result.Content.ReadFromJsonAsync<GameStatus>())!;
            }
            Assert.True(state.Finished);
            Assert.Equal(1, state.ActiveCount);
        }

        using var restartedFactory = new TestFactory(databasePath);
        using var restartedClient = restartedFactory.CreateClient();
        var persisted = await restartedClient.GetFromJsonAsync<GameStatus>("/api/game/status");
        Assert.True(persisted!.Started);
        Assert.True(persisted.Finished);
        Assert.Equal(1, persisted.ActiveCount);
    }

    [Fact]
    public async Task AdminCanUndoLastEliminationButMustUnlockFirst()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        var denied = await client.PostAsync("/api/admin/undo", null);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        var unlock = await client.PostAsJsonAsync("/api/admin/unlock", new AdminUnlockRequest("test-pin"));
        var token = (await unlock.Content.ReadFromJsonAsync<AdminTokenResponse>())!.Token;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        await client.PostAsync("/api/game/start", null);
        var blockedRestart = await client.PostAsync("/api/game/start", null);
        Assert.Equal(HttpStatusCode.Conflict, blockedRestart.StatusCode);
        var state = (await client.GetFromJsonAsync<GameStatus>("/api/game/status"))!;
        var mission = (await ReadAllMissions(client, state.Players))[0];
        var victim = state.Players.Single(player => player.Name == mission.TargetName);
        await client.PostAsJsonAsync("/api/game/eliminations", new EliminationRequest(mission.PlayerId, victim.Id));

        var undone = await client.PostAsync("/api/admin/undo", null);
        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        var restored = (await undone.Content.ReadFromJsonAsync<GameStatus>())!;
        Assert.Equal(8, restored.ActiveCount);
    }

    [Fact]
    public async Task AdminPinAttemptsAreRateLimited()
    {
        using var factory = new TestFactory();
        using var client = factory.CreateClient();
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var denied = await client.PostAsJsonAsync("/api/admin/unlock", new AdminUnlockRequest("wrong-pin"));
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/admin/unlock", new AdminUnlockRequest("wrong-pin"));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static async Task<List<SecretMission>> ReadAllMissions(HttpClient client, IReadOnlyList<PlayerStatus> players)
    {
        var missions = new List<SecretMission>();
        foreach (var player in players.Where(player => player.Active))
        {
            var response = await client.GetAsync($"/api/game/mission/{player.Id}");
            if (response.IsSuccessStatusCode)
                missions.Add((await response.Content.ReadFromJsonAsync<SecretMission>())!);
        }
        return missions;
    }

    private sealed class TestFactory(string? databasePath = null) : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = databasePath ?? Path.Combine(Path.GetTempPath(), $"killer-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("KILLER_DB_PATH", _databasePath);
            builder.UseSetting("ADMIN_PIN", "test-pin");
            builder.UseSetting("ADMIN_TOKEN_SECRET", "integration-test-secret");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KILLER_DB_PATH"] = _databasePath,
                ["ADMIN_PIN"] = "test-pin",
                ["ADMIN_TOKEN_SECRET"] = "integration-test-secret"
            }));
        }
    }
}
