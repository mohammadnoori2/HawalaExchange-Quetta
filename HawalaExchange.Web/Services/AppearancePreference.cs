using System.Text.Json;
using HawalaExchange.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HawalaExchange.Web.Services;

public sealed record AppearancePreference(string Font, string Size)
{
    public static AppearancePreference Default { get; } = new("vazirmatn", "normal");
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Font is "vazirmatn" or "tahoma" or "arial" && Size is "small" or "normal" or "large" or "xlarge";
    public static AppearancePreference Parse(string? json)
    {
        try
        {
            var value = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<AppearancePreference>(json, JsonSerializerOptions.Web);
            return value?.IsValid == true ? value : Default;
        }
        catch (JsonException) { return Default; }
    }
}

public interface IAppearancePreferenceStore
{
    Task<AppearancePreference> ReadAsync(long userId, CancellationToken cancellationToken);
    Task SaveAsync(long userId, AppearancePreference value, CancellationToken cancellationToken);
}

// Existing Identity user tokens hold non-secret preferences without changing the database schema.
// Only this namespaced record is touched; passwords, security stamps and other tokens stay intact.
public sealed class AppearancePreferenceStore(ApplicationDbContext context) : IAppearancePreferenceStore
{
    private const string Provider = "Hawala.Appearance";
    private const string Name = "Typography.v1";

    public async Task<AppearancePreference> ReadAsync(long userId, CancellationToken cancellationToken)
    {
        var json = await context.UserTokens.AsNoTracking()
            .Where(x => x.UserId == userId && x.LoginProvider == Provider && x.Name == Name)
            .Select(x => x.Value).SingleOrDefaultAsync(cancellationToken);
        return AppearancePreference.Parse(json);
    }

    public async Task SaveAsync(long userId, AppearancePreference value, CancellationToken cancellationToken)
    {
        if (!value.IsValid) throw new ArgumentException("Unsupported appearance setting.", nameof(value));
        var token = await context.UserTokens.SingleOrDefaultAsync(
            x => x.UserId == userId && x.LoginProvider == Provider && x.Name == Name, cancellationToken);
        if (token is null)
        {
            token = new IdentityUserToken<long> { UserId = userId, LoginProvider = Provider, Name = Name };
            context.UserTokens.Add(token);
        }
        token.Value = JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
        await context.SaveChangesAsync(cancellationToken);
    }
}
