using System.Net;
using Maintenance.Api.Controllers;
using Maintenance.Api.Integration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Tests;

public sealed class StaffHrIntegrationTests
{
    [Fact]
    public async Task Search_WithoutToken_UsesContractQueryAndReturnsDirectory()
    {
        Uri? called = null;
        var client = Client(request =>
        {
            called = request.RequestUri;
            Assert.Null(request.Headers.Authorization);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"items\":[],\"page\":2}") };
        });
        var controller = Controller(client);

        var result = await controller.Search("Alex & Sam", "MNT", 2, 10);

        Assert.Equal("/staff?Page=2&PageSize=10&Q=Alex%20%26%20Sam&Department=MNT", called?.PathAndQuery);
        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal(200, content.StatusCode);
        Assert.Equal("{\"items\":[],\"page\":2}", content.Content);
    }

    [Fact]
    public async Task StaffReads_PreserveStaffNumberAndNeverForwardMaintenanceCredentials()
    {
        var paths = new List<string>();
        var controller = Controller(Client(request =>
        {
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            paths.Add(request.RequestUri!.PathAndQuery);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }), "Bearer maintenance-only");
        controller.Request.Headers.Cookie = "demo=value";

        await controller.Profile("STF-0000001", default);
        await controller.Eligibility("STF-0000001", 3, default);
        await controller.Rosters(3, null, null, default);
        Assert.Equal(new[] { "/staff/STF-0000001", "/staff/STF-0000001/eligibility?service=3", "/rosters?service=3" }, paths);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task RejectsInvalidNumbersAndPreservesUpstreamAccessErrors(HttpStatusCode status)
    {
        var calls = 0;
        var controller = Controller(Client(_ =>
        {
            calls++;
            return new HttpResponseMessage(status) { Content = new StringContent("sensitive upstream detail") };
        }));

        Assert.IsType<BadRequestObjectResult>(await controller.Profile("../staff", default));
        Assert.Equal(0, calls);
        var denied = Assert.IsType<ObjectResult>(await controller.Eligibility("STF-0000001", null, default));
        Assert.Equal((int)status, denied.StatusCode);
        Assert.DoesNotContain("sensitive upstream detail", System.Text.Json.JsonSerializer.Serialize(denied.Value));
        Assert.Equal(1, calls);
    }

    private static StaffHrController Controller(StaffHrClient client, string? authorization = null)
    {
        var context = new DefaultHttpContext();
        if (authorization is not null) context.Request.Headers.Authorization = authorization;
        return new StaffHrController(client) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private static StaffHrClient Client(Func<HttpRequestMessage, HttpResponseMessage> handle) =>
        new(new HttpClient(new Handler(handle)) { BaseAddress = new Uri("https://staff.example/") });

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handle(request));
    }
}
