using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Resturanto.Data;

namespace Resturanto.Tests;

/// <summary>
/// Boots the real MVC application against a dedicated SQL Server database
/// (ResturantoTestDb) so tests never touch development data.
/// </summary>
public class ResturantoFactory : WebApplicationFactory<Program>
{
    private const string TestConnection =
        "Server=localhost;Database=ResturantoTestDb;Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            services.AddDbContext<AppDbContext>(options => options.UseSqlServer(TestConnection));
        });
    }
}
