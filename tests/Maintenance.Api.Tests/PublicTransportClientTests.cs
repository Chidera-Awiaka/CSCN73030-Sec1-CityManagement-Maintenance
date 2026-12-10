using System.Net;
using System.Text.Json;
using Maintenance.Api.Integration;
using Maintenance.Api.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Tests;

public sealed class PublicTransportClientTests
{
    [Fact]
    public void RoadClosure_CreateAndResolve_UseStableExternalIdAndRegistrationToken()
    {
        var sent = new List<(string Path, string Auth, string Body)>();
        var http = new HttpClient(new Handler(request =>
        {
            sent.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization!.ToString(),
                request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()));
            return new HttpResponseMessage(sent.Count == 1 ? HttpStatusCode.Created : HttpStatusCode.OK);
        })) { BaseAddress = new Uri("https://transport.example/api/transport/v1/") };
        var client = new PublicTransportClient(http, "registration-token");

        var active = client.Send("RoadClosureNotice", """
            {"interventionId":42,"closureStatus":"Closed","location":"King St","address":{"StreetNumber":"123","StreetName":"King St N","City":"Waterloo","PostalCode":"N2J 2X7"}}
            """);
        var resolved = client.Send("RoadClosureNotice", """
            {"interventionId":42,"closureStatus":"Reopened","location":"King St","address":null}
            """);

        Assert.True(active.Success);
        Assert.True(resolved.Success);
        Assert.Equal("MNT-INTERVENTION-42", active.Reference);
        Assert.All(sent, s => { Assert.Equal("/api/transport/v1/road-closures", s.Path); Assert.Equal("Bearer registration-token", s.Auth); });
        using var first = JsonDocument.Parse(sent[0].Body);
        using var second = JsonDocument.Parse(sent[1].Body);
        Assert.Equal("123", first.RootElement.GetProperty("address").GetProperty("streetNumber").GetString());
        Assert.Equal("active", first.RootElement.GetProperty("status").GetString());
        Assert.Equal(first.RootElement.GetProperty("external_id").GetString(), second.RootElement.GetProperty("external_id").GetString());
        Assert.Equal("resolved", second.RootElement.GetProperty("status").GetString());
        Assert.False(second.RootElement.TryGetProperty("address", out _));
    }

    [Fact]
    public void ActiveClosureWithoutStructuredAddress_DoesNotCallTransport()
    {
        var calls = 0;
        var client = new PublicTransportClient(new HttpClient(new Handler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.Created);
        })) { BaseAddress = new Uri("https://transport.example/api/transport/v1/") }, "token");

        var result = client.Send("RoadClosureNotice", """
            {"interventionId":42,"closureStatus":"Closed","location":"King St","address":null}
            """);

        Assert.False(result.Success);
        Assert.Contains("address", result.Error);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task PublicClosureRead_UsesPublishedRouteWithoutToken()
    {
        Uri? called = null;
        bool authSent = false;
        var read = new PublicTransportReadClient(new HttpClient(new Handler(request =>
        {
            called = request.RequestUri;
            authSent = request.Headers.Authorization is not null;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
        })) { BaseAddress = new Uri("https://transport.example/api/transport/v1/") });

        var result = await new PublicTransportReadController(read).RoadClosures("active", default);

        Assert.Equal("/api/transport/v1/road-closures?status=active", called?.PathAndQuery);
        Assert.False(authSent);
        Assert.Equal("[]", Assert.IsType<ContentResult>(result).Content);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handle(request));
    }
}
