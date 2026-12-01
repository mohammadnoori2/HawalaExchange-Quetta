using System.Security.Claims;
using HawalaExchange.Web.Controllers;
using HawalaExchange.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HawalaExchange.NavigationTests;

public class AppearanceTests
{
    [Theory]
    [InlineData("vazirmatn", "normal", true)]
    [InlineData("tahoma", "large", true)]
    [InlineData("arial", "small", true)]
    [InlineData("vazirmatn", "xlarge", true)]
    [InlineData("url(https://example.com)", "normal", false)]
    [InlineData("tahoma", "999", false)]
    [InlineData(null, null, false)]
    public void Only_supported_fonts_and_sizes_are_accepted(string? font, string? size, bool valid)
        => Assert.Equal(valid, new AppearancePreference(font!, size!).IsValid);

    [Theory]
    [InlineData(null)]
    [InlineData("broken json")]
    [InlineData("{\"font\":\"evil\",\"size\":\"large\"}")]
    public void Missing_or_old_invalid_settings_use_safe_defaults(string? json)
        => Assert.Equal(AppearancePreference.Default, AppearancePreference.Parse(json));

    [Fact]
    public async Task Save_uses_authenticated_id_and_validates_antiforgery()
    {
        var store = new Mock<IAppearancePreferenceStore>();
        var csrf = new Mock<IAntiforgery>();
        var controller = Controller(store, csrf, "42");
        var value = new AppearancePreference("tahoma", "large");
        Assert.IsType<OkResult>(await controller.Save(value, default));
        csrf.Verify(x => x.ValidateRequestAsync(controller.HttpContext), Times.Once);
        store.Verify(x => x.SaveAsync(42, value, It.IsAny<CancellationToken>()), Times.Once);
        store.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Invalid_preferences_and_missing_identity_do_not_write()
    {
        var store = new Mock<IAppearancePreferenceStore>();
        var csrf = new Mock<IAntiforgery>();
        Assert.IsType<BadRequestObjectResult>(await Controller(store, csrf, "42").Save(new("evil", "normal"), default));
        Assert.IsType<UnauthorizedResult>(await Controller(store, csrf, null).Save(AppearancePreference.Default, default));
        store.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Failed_antiforgery_never_writes()
    {
        var store = new Mock<IAppearancePreferenceStore>();
        var csrf = new Mock<IAntiforgery>();
        csrf.Setup(x => x.ValidateRequestAsync(It.IsAny<HttpContext>())).ThrowsAsync(new AntiforgeryValidationException("invalid"));
        await Assert.ThrowsAsync<AntiforgeryValidationException>(() => Controller(store, csrf, "42").Save(AppearancePreference.Default, default));
        store.VerifyNoOtherCalls();
        Assert.NotNull(typeof(AppearanceController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Single());
    }

    [Fact]
    public async Task Read_only_requests_the_current_users_settings()
    {
        var store = new Mock<IAppearancePreferenceStore>();
        var csrf = new Mock<IAntiforgery>();
        store.Setup(x => x.ReadAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(new AppearancePreference("arial", "large"));
        csrf.Setup(x => x.GetAndStoreTokens(It.IsAny<HttpContext>())).Returns(new AntiforgeryTokenSet("request", "cookie", "form", "X-CSRF"));
        var result = Assert.IsType<OkObjectResult>(await Controller(store, csrf, "42").Get(default));
        var json = System.Text.Json.JsonSerializer.Serialize(result.Value);
        Assert.Contains("arial", json);
        Assert.Contains("X-CSRF", json);
        store.Verify(x => x.ReadAsync(42, It.IsAny<CancellationToken>()), Times.Once);
        store.VerifyNoOtherCalls();
        Assert.IsType<UnauthorizedResult>(await Controller(store, csrf, null).Get(default));
    }

    private static AppearanceController Controller(Mock<IAppearancePreferenceStore> store, Mock<IAntiforgery> csrf, string? id)
        => new(store.Object, csrf.Object) { ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(id is null ? [] : [new Claim(ClaimTypes.NameIdentifier, id)], "test")) } } };
}
