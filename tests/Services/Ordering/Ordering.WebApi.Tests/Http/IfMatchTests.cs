using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Ordering.ApplicationService.Features.Orders.Commands;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// US5, FR-017, R4: the optional If-Match header of cancel and confirm becomes the command's <c>ExpectedVersion</c>. Only one
/// strong tag of a positive version is accepted; anything else is a 400 under "If-Match" and nothing is dispatched.
/// Whether the version matches is the handler's job (integration tests), not the endpoint's.
/// </summary>
public class IfMatchTests(ApiTestFactory factory) : IClassFixture<ApiTestFactory>
{
    private const string ValidationType = "urn:salesplatform:problem:validation";
    private const string MalformedIfMatch = "هدر If-Match باید یک ETag قوی از نسخه سفارش باشد، مثل \"3\".";
    private const string MalformedOrderId = "شناسه سفارش باید یک UUID معتبر باشد.";

    private readonly HttpClient _client = factory.CreateClient();

    public static TheoryData<string> Endpoints => new() { "cancel", "confirm" };

    /// <param name="ifMatch">One header line per value; none sends no header.</param>
    private async Task<HttpResponseMessage> PostAsync(string endpoint, string id, params string[] ifMatch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/orders/{id}/{endpoint}");

        // Without validation: the typed header would refuse the malformed values the API has to answer with 400.
        foreach (var value in ifMatch)
            Assert.True(request.Headers.TryAddWithoutValidation("If-Match", value));

        return await _client.SendAsync(request);
    }

    /// <summary>The <c>ExpectedVersion</c> of every command of <paramref name="endpoint"/> dispatched for <paramref name="id"/>.</summary>
    private List<long?> ExpectedVersionsFor(string endpoint, Guid id) => endpoint == "cancel"
        ? [.. factory.DispatchedCommands.OfType<CancelOrderCommand>().Where(c => c.OrderId == id).Select(c => c.ExpectedVersion)]
        : [.. factory.DispatchedCommands.OfType<ConfirmOrderCommand>().Where(c => c.OrderId == id).Select(c => c.ExpectedVersion)];

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Strong_tag_becomes_the_expected_version(string endpoint)
    {
        var id = Guid.NewGuid();

        using var response = await PostAsync(endpoint, $"{id}", "\"3\"");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([3L], ExpectedVersionsFor(endpoint, id));
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Largest_long_is_accepted(string endpoint)
    {
        var id = Guid.NewGuid();

        using var response = await PostAsync(endpoint, $"{id}", $"\"{long.MaxValue}\"");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([long.MaxValue], ExpectedVersionsFor(endpoint, id));
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_the_header_there_is_no_expected_version(string endpoint)
    {
        var id = Guid.NewGuid();

        using var response = await PostAsync(endpoint, $"{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([(long?)null], ExpectedVersionsFor(endpoint, id));
    }

    public static TheoryData<string, string[]> MalformedHeaders()
    {
        string[][] values =
        [
            ["W/\"3\""],                    // weak tag
            ["*"],
            ["\"1\", \"2\""],               // a list in one line
            ["\"1\"", "\"2\""],             // two header lines
            ["3"],                          // no quotes
            ["\"abc\""],
            ["\"0\""],
            ["\"01\""],                     // leading zero
            ["\"-1\""],
            ["\"9223372036854775808\""],    // long.MaxValue + 1: matches the shape, does not fit
            ["\"12345678901234567890\""],   // 20 digits
            ["\"\""]
        ];   // an empty value: see Empty_header_is_a_400_on_If_Match

        var data = new TheoryData<string, string[]>();
        foreach (var endpoint in new[] { "cancel", "confirm" })
            foreach (var value in values)
                data.Add(endpoint, value);
        return data;
    }

    [Theory]
    [MemberData(nameof(MalformedHeaders))]
    public async Task Malformed_header_is_a_400_on_If_Match_in_Persian_and_is_never_dispatched(string endpoint, string[] ifMatch)
    {
        var id = Guid.NewGuid();

        using var response = await PostAsync(endpoint, $"{id}", ifMatch);

        var errors = await AssertValidationProblemAsync(response);
        var error = Assert.Single(errors);
        Assert.Equal("If-Match", error.Key);   // the header name as sent, not camelCased
        Assert.Equal([MalformedIfMatch], error.Value);
        Assert.Empty(ExpectedVersionsFor(endpoint, id));
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Empty_header_is_a_400_on_If_Match(string endpoint)
    {
        // HttpClient drops a header with an empty value, so the request is built on the server side: this is what a
        // server sees for an "If-Match:" line without a value.
        var id = Guid.NewGuid();

        var context = await factory.Server.SendAsync(c =>
        {
            c.Request.Method = HttpMethods.Post;
            c.Request.Path = $"/api/orders/{id}/{endpoint}";
            c.Request.Headers.IfMatch = "";
        });

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        using var problem = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(ValidationType, problem.RootElement.GetProperty("type").GetString());
        var error = Assert.Single(problem.RootElement.GetProperty("errors").EnumerateObject());
        Assert.Equal("If-Match", error.Name);
        Assert.Equal(MalformedIfMatch, Assert.Single(error.Value.EnumerateArray()).GetString());
        Assert.Empty(ExpectedVersionsFor(endpoint, id));
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Malformed_id_and_If_Match_are_both_reported_in_one_response(string endpoint)
    {
        var before = factory.DispatchedCommands.Count;

        using var response = await PostAsync(endpoint, "abc", "W/\"3\"");

        var errors = await AssertValidationProblemAsync(response);
        Assert.Equal(["If-Match", "id"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([MalformedOrderId], errors["id"]);
        Assert.Equal([MalformedIfMatch], errors["If-Match"]);
        Assert.Equal(before, factory.DispatchedCommands.Count);
    }

    [Theory]
    [InlineData("\"3\"\n")]   // "$" would let a trailing newline through; "\z" does not
    [InlineData("\"3\"\r\n")]
    [InlineData("\n\"3\"")]
    public void Tag_with_a_line_break_is_refused(string value)
    {
        // HTTP clients cannot send a line break in a header, so this is checked on the parser itself.
        Assert.False(Ordering.WebApi.Http.OrderETag.TryParse(value, out _));
        Assert.True(Ordering.WebApi.Http.OrderETag.TryParse("\"3\"", out var version));
        Assert.Equal(3, version);
    }

    private static async Task<Dictionary<string, string[]>> AssertValidationProblemAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"Expected 400, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(text).RootElement;
        Assert.Equal(ValidationType, problem.GetProperty("type").GetString());
        return problem.GetProperty("errors").EnumerateObject()
            .ToDictionary(e => e.Name, e => e.Value.EnumerateArray().Select(v => v.GetString()!).ToArray());
    }
}
