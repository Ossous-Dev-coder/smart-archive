using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartArchive.Data;
using SmartArchive.Features.Identity;
using Xunit;

namespace SmartArchive.IntegrationTests;

public sealed class IdentityFoundationTests(ArchiveApiFactory factory) : IClassFixture<ArchiveApiFactory>
{
    [Fact]
    public async Task IdentityManagers_UseTheScopedPostgresContext()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        Assert.True(context.Database.IsNpgsql());
        Assert.True(await context.Database.CanConnectAsync());
        Assert.Same(context.Users, users.Users);
        Assert.Same(context.Roles, roles.Roles);

        await using var otherScope = factory.Services.CreateAsyncScope();
        Assert.NotSame(context, otherScope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    [Fact]
    public void IdentityModel_MapsUuidKeysAndAccountFieldsWithoutManagingLegacyChunks()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model;
        var user = model.FindEntityType(typeof(ApplicationUser))!;
        var role = model.FindEntityType(typeof(IdentityRole<Guid>))!;

        Assert.Equal("uuid", Assert.Single(user.FindPrimaryKey()!.Properties).GetColumnType());
        Assert.Equal("uuid", Assert.Single(role.FindPrimaryKey()!.Properties).GetColumnType());
        Assert.Equal("boolean", user.FindProperty(nameof(ApplicationUser.IsActive))!.GetColumnType());
        Assert.Equal("timestamp with time zone", user.FindProperty(nameof(ApplicationUser.CreatedAt))!.GetColumnType());
        Assert.DoesNotContain(model.GetEntityTypes(), entity => entity.GetTableName() == "document_chunks");
    }
}
