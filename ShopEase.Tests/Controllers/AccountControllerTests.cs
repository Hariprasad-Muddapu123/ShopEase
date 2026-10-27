using Microsoft.AspNetCore.Mvc;
using ShopEase.Controllers;

namespace ShopEase.Tests.Controllers;

public class AccountControllerTests
{
    [Fact]
    public void ExternalLogin_RejectsUnsupportedProvider()
    {
        var controller = new AccountController(null!, null!, null!);

        var result = controller.ExternalLogin("UnsupportedProvider");

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(
            "Unsupported authentication provider.",
            badRequest.Value);
    }
}
