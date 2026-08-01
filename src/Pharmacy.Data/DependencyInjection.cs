using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Core.Auth;
using Pharmacy.Data.Context;
using Pharmacy.Data.Repositories;

namespace Pharmacy.Data;

public static class DependencyInjection
{
    /// <summary>
    /// The MariaDB version the schema is scaffolded against. Pinned rather
    /// than auto-detected so startup does not pay a round-trip and so the
    /// generated SQL is deterministic across machines.
    /// </summary>
    public static readonly MariaDbServerVersion ServerVersion = new(new Version(10, 11, 14));

    /// <summary>
    /// Registers <see cref="PharmacyDbContext"/> against the shared MariaDB
    /// instance that also backs the Laravel web app.
    ///
    /// The Laravel side owns the schema: it runs the migrations, this side
    /// only reads and writes rows. Never add EF migrations to this project —
    /// re-run the scaffold instead after a Laravel migration.
    /// </summary>
    public static IServiceCollection AddPharmacyData(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContextFactory<PharmacyDbContext>(options =>
            options.UseMySql(connectionString, ServerVersion, mySql =>
            {
                // A till on shop wifi drops packets; retry the transient ones
                // rather than surfacing them to the cashier mid-sale.
                mySql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(2), null);
            }));

        services.AddSingleton<IUserAuthRepository, UserAuthRepository>();
        services.AddSingleton<AuthService>();

        return services;
    }
}
