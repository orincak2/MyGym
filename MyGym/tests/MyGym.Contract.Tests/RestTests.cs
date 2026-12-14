using System.Net;
using System.Text;
using MyGym.Core;
using MyGym.Infrastructure.Rest;

namespace MyGym.Contract.Tests;

public sealed class RestTests
{
    private static readonly Uri Endpoint = new("https://mygym.example.test/v1/");

    [Fact]
    public async Task Progress_uses_the_authenticated_identity_and_no_owner_parameter()
    {
        var tokens = new MemoryTokens();
        using var handler = new Handler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/v1/me/progress", request.RequestUri!.PathAndQuery);
            Assert.Equal("access-1", request.Headers.Authorization?.Parameter);
            return Task.FromResult(Json(HttpStatusCode.OK, """
                {"today":"2026-12-14","sessions":1,"muscles":[],"trophies":[
                {"id":"start","grade":0,"title":"Prvý krok","description":"Tréning","value":1,
                "target":1,"unit":"","earnedOn":"2026-12-12","workoutId":null,"communityPercent":95.5}]}
                """));
        });
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var result = await service.GetProfileProgressAsync(TestContext.Current.CancellationToken);
        var trophy = Assert.Single(result.Trophies);
        Assert.Equal(new DateOnly(2026, 12, 12), trophy.EarnedOn);
        Assert.Equal(95.5m, trophy.CommunityPercent);
    }

    [Fact]
    public async Task Filter_index_and_search_keep_Slovak_labels_and_equipment_ids_over_REST()
    {
        var gym = Guid.NewGuid();
        var bar = Guid.NewGuid();
        var id = Guid.NewGuid();
        var tokens = new MemoryTokens();
        var ct = TestContext.Current.CancellationToken;
        using var handler = new Handler((request, _) =>
        {
            var uri = request.RequestUri!;
            var query = Uri.UnescapeDataString(uri.Query);
            Assert.Equal("access-1", request.Headers.Authorization?.Parameter);
            Assert.Contains("search=hlavou nadol", query);
            if (uri.AbsolutePath == $"/v1/gyms/{gym}/exercise-filters")
            {
                Assert.Contains("favoritesOnly=True", query);
                return Task.FromResult(Json(HttpStatusCode.OK, $$"""
                    {"rows":[{"exerciseId":"{{id}}","cardio":false,"group":"Hrudník","focus":["Dolná časť"],
                    "setups":[{"state":0,"equipmentIds":["{{bar}}"]}]}],
                    "equipment":[{"id":"{{bar}}","name":"Veľká činka","imageKey":"bar"}]}
                    """));
            }
            Assert.Equal($"/v1/gyms/{gym}/exercises", uri.AbsolutePath);
            Assert.Contains("targetGroup=Hrudník", query);
            Assert.Contains("focus=Dolná časť", query);
            Assert.Contains($"equipmentId={bar}", query);
            Assert.Contains("scope=3", query);
            return Task.FromResult(Json(HttpStatusCode.OK, "[]"));
        });
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var index = await service.GetCatalogFiltersAsync(gym, "hlavou nadol", true, ct);
        var selection = new CatalogSelection(false, "Hrudník", "Dolná časť", bar);
        Assert.Equal(1, index.Count(selection));
        Assert.Equal(bar, Assert.Single(index.EquipmentFor(selection)).Id);
        await service.SearchExercisesAsync(new(gym, "hlavou nadol", Scope: CatalogScope.Favorites, Cardio: false,
            EquipmentId: bar, TargetGroup: selection.Group, Focus: selection.Focus), ct);
    }

    [Theory]
    [InlineData(204, "", null)]
    [InlineData(200, "", null)]
    [InlineData(200, "null", null)]
    [InlineData(200, "\"Sedadlo 4, opierka 2.\"", "Sedadlo 4, opierka 2.")]
    public async Task MachineNoteReadsOldAndNewApiResponses(int status, string body, string? expected)
    {
        var tokens = new MemoryTokens();
        using var handler = new Handler((_, _) => Task.FromResult(Json((HttpStatusCode)status, body)));
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        Assert.Equal(expected, await service.GetExerciseNoteAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task BrokenNoteOrEmptyPlanResponseIsStillAnError()
    {
        var tokens = new MemoryTokens();
        using var handler = new Handler((request, _) => Task.FromResult(Json(HttpStatusCode.OK,
            request.RequestUri!.AbsolutePath.EndsWith("/plans", StringComparison.Ordinal) ? "" : "{")));
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var owner = Guid.NewGuid();
        await Assert.ThrowsAsync<GymException>(() => service.GetExerciseNoteAsync(owner, Guid.NewGuid(), Guid.NewGuid()));
        await Assert.ThrowsAsync<GymException>(() => service.GetPlansAsync(owner));
    }

    [Theory]
    [InlineData("https://mygym.example.test/v1/", false, true)]
    [InlineData("http://127.0.0.1:8123/v1/", true, true)]
    [InlineData("http://127.0.0.1:8123/v1/", false, false)]
    [InlineData("http://mygym.example.test/v1/", true, false)]
    [InlineData("http://user:pass@127.0.0.1:8123/v1/", true, false)]
    public void Http_is_available_only_for_explicit_loopback_testing(string address, bool local, bool supported) =>
        Assert.Equal(supported, ApiClient.SupportsEndpoint(new Uri(address), local));

    [Fact]
    public async Task T32_Refresh_rotates_tokens_and_reapplies_auth_and_version_headers()
    {
        var id = Guid.NewGuid();
        var gym = Guid.NewGuid();
        var tokens = new MemoryTokens();
        var refreshes = 0;
        var seen = new List<(string Path, string? Token, string? Version, string? Idem)>();
        using var handler = new Handler(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var token = request.Headers.Authorization?.Parameter;
            if (path == "/v1/auth/refresh")
            {
                refreshes++;
                Assert.Contains("refresh-1", await request.Content!.ReadAsStringAsync(ct), StringComparison.Ordinal);
                return Json(HttpStatusCode.OK, """{"accessToken":"access-2","refreshToken":"refresh-2"}""");
            }
            seen.Add((path, token, request.Headers.IfMatch.SingleOrDefault()?.Tag,
                request.Headers.GetValues("Idempotency-Key").Single()));
            if (token == "access-1") return Json(HttpStatusCode.Unauthorized, "{}");
            var data = await request.Content!.ReadAsStringAsync(ct);
            Assert.Contains(gym.ToString("D"), data, StringComparison.Ordinal);
            return Json(HttpStatusCode.PreconditionFailed, """{"code":"versionConflict"}""");
        });
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var result = await Assert.ThrowsAsync<GymException>(() => service.BookAsync(new(id, gym, 8, RequestKind.Normal)));
        Assert.Equal(ErrorCode.Conflict, result.Code);
        Assert.Equal(1, refreshes);
        Assert.Equal("access-2", tokens.Value!.AccessToken);
        Assert.Equal(2, seen.Count);
        Assert.All(seen, item =>
        {
            Assert.Equal($"/v1/slots/{gym}/bookings", item.Path);
            Assert.Equal("\"8\"", item.Version);
            Assert.Equal(id.ToString("D"), item.Idem);
        });
    }

    [Fact]
    public async Task T07_Timeout_after_commit_does_not_send_a_second_write_until_lookup()
    {
        var id = Guid.NewGuid();
        var gym = Guid.NewGuid();
        var workout = Guid.NewGuid();
        var calls = new List<string>();
        var tokens = new MemoryTokens();
        using var handler = new Handler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(path);
            if (path == "/v1/me/finish-workout-and-switch-gym")
            {
                Assert.Equal(id.ToString("D"), request.Headers.GetValues("Idempotency-Key").Single());
                throw new TaskCanceledException("Simulated response loss");
            }

            Assert.Equal($"/v1/operations/{id}", path);
            return Task.FromResult(Json(HttpStatusCode.OK,
                $$"""{"operationId":"{{id}}","gymId":"{{gym}}","workoutId":"{{workout}}"}"""));
        });
        using var http = new HttpClient(handler);
        var adapter = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var request = new SwitchRequest(id, gym, new(id, Guid.NewGuid(), 1, DateTimeOffset.UtcNow, gym, null, true));
        var failure = await Assert.ThrowsAsync<GymException>(() => adapter.SwitchAsync(request));
        Assert.Equal(ErrorCode.OperationPending, failure.Code);
        Assert.Single(calls);
        Assert.Equal(workout, (await adapter.FindOperationAsync(id))!.WorkoutId);
        Assert.Equal(2, calls.Count);
    }

    [Theory]
    [InlineData(403, "revoked", ErrorCode.Revoked)]
    [InlineData(403, "forbidden", ErrorCode.Forbidden)]
    [InlineData(409, "capacityChanged", ErrorCode.CapacityChanged)]
    [InlineData(429, "rateLimited", ErrorCode.RateLimited)]
    [InlineData(500, "serverError", ErrorCode.Unavailable)]
    public async Task T32_Typed_http_failures_are_bounded_and_never_return_demo_data(int status, string code, ErrorCode expected)
    {
        var tokens = new MemoryTokens();
        var calls = 0;
        using var handler = new Handler((_, _) =>
        {
            calls++;
            var response = Json((HttpStatusCode)status, $$"""{"code":"{{code}}"}""");
            if (status == 429) response.Headers.RetryAfter = new(TimeSpan.FromSeconds(15));
            return Task.FromResult(response);
        });
        using var http = new HttpClient(handler);
        var adapter = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        var error = await Assert.ThrowsAsync<GymException>(() => adapter.SearchGymsAsync(""));
        Assert.Equal(expected, error.Code);
        Assert.Equal(status == 500 ? 2 : 1, calls);
        if (status == 429) Assert.Equal(TimeSpan.FromSeconds(15), error.RetryAfter);
    }

    [Fact]
    public async Task T32_Absent_endpoint_and_cancellation_are_distinguishable()
    {
        var tokens = new MemoryTokens();
        using var handler = new Handler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("No request expected.");
        });
        using var http = new HttpClient(handler);
        var service = new RestService(new ApiClient(http, tokens, null), tokens);
        Assert.Equal(ErrorCode.NotConfigured,
            (await Assert.ThrowsAsync<GymException>(() => service.SearchGymsAsync(""))).Code);
        var adapter = new RestService(new ApiClient(http, tokens, Endpoint), tokens);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.SearchGymsAsync("", cancelled.Token));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class MemoryTokens : ITokenStore
    {
        public SessionTokens? Value { get; private set; } = new("access-1", "refresh-1");
        public Task<SessionTokens?> ReadAsync(CancellationToken ct) => Task.FromResult(Value);
        public Task WriteAsync(SessionTokens tokens, CancellationToken ct) { Value = tokens; return Task.CompletedTask; }
        public Task ClearAsync(CancellationToken ct) { Value = null; return Task.CompletedTask; }
    }
}
