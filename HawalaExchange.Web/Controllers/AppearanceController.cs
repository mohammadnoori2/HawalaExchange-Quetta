using System.Security.Claims;
using HawalaExchange.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HawalaExchange.Web.Controllers;

[Authorize]
[Route("api/appearance")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AppearanceController(IAppearancePreferenceStore store, IAntiforgery antiforgery) : Controller
{
    private long? CurrentUserId => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id > 0 ? id : null;

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (CurrentUserId is not long id) return Unauthorized();
        var preference = await store.ReadAsync(id, cancellationToken);
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { preference.Font, preference.Size, requestToken = tokens.RequestToken, headerName = tokens.HeaderName });
    }

    [HttpPost]
    [RequestSizeLimit(2048)]
    public async Task<IActionResult> Save([FromBody] AppearancePreference? value, CancellationToken cancellationToken)
    {
        if (CurrentUserId is not long id) return Unauthorized();
        await antiforgery.ValidateRequestAsync(HttpContext);
        if (value?.IsValid != true) return BadRequest("تنظیم فونت یا اندازه معتبر نیست.");
        await store.SaveAsync(id, value, cancellationToken);
        return Ok();
    }
}
