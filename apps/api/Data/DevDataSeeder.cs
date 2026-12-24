using Api.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public static class DevDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DevDataSeeder");

        await db.Database.MigrateAsync(ct);

        var alice = await EnsureUserAsync(userManager, "alice@test.local", "Alice (Test)", "TestPassword123!");
        var bob = await EnsureUserAsync(userManager, "bob@test.local", "Bob (Test)", "TestPassword123!");
        _ = await EnsureUserAsync(userManager, "carol@test.local", "Carol (Test)", "TestPassword123!");

        if (!await db.Documents.AnyAsync(ct))
        {
            var welcomeDoc = new Document
            {
                Title = "Welcome to WEB Tech Project",
                OwnerId = alice.Id,
                Visibility = DocumentVisibility.Private,
                PublicRole = DocumentRole.None
            };

            var sharedDoc = new Document
            {
                Title = "Team Planning Notes",
                OwnerId = alice.Id,
                Visibility = DocumentVisibility.Public,
                PublicRole = DocumentRole.Viewer
            };

            db.Documents.AddRange(welcomeDoc, sharedDoc);
            db.DocumentPermissions.Add(new DocumentPermission
            {
                DocumentId = sharedDoc.Id,
                UserId = bob.Id,
                Role = DocumentRole.Editor,
                GrantedById = alice.Id
            });

            await db.SaveChangesAsync(ct);
            logger.LogInformation("Seeded 3 test accounts and 2 sample documents for local development.");
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string displayName,
        string password)
    {
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            return existing;
        }

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = displayName
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Failed to seed dev user {email}: {errors}");
        }

        return user;
    }
}

