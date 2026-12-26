using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Services.Caching;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_Internal;

public sealed class BackendStateTests
{
    [Fact]
    public void GetRequiresConfiguredAccessKey()
    {
        var state = new InternalSingleton { ActiveExportTasks = 2 };
        var controller = new BackendState(
            Options.Create(new ServerConfig { InternalAccessKey = "secret" }),
            state);

        var denied = Assert.IsType<ObjectResult>(controller.Get("wrong"));
        Assert.Equal(StatusCodes.Status400BadRequest, denied.StatusCode);

        var accepted = Assert.IsType<OkObjectResult>(controller.Get("secret"));
        Assert.Same(state, accepted.Value);
    }
}
