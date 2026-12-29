using System.Security.Cryptography;
using Erp.Localization.BiH;
using Erp.Localization.BiH.Core;
using Erp.Localization.BiH.Vat;
using Erp.Modules.Core.Contracts.Vat;
using Erp.Modules.Core;
using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Contracts;
using Erp.Modules.Identity;
using Erp.Modules.Purchasing;
using Erp.Modules.Purchasing.Contracts;
using Erp.Modules.Sales;
using Erp.Modules.Sales.Contracts;
using Erp.Modules.Warehouse;
using Erp.Modules.Warehouse.Contracts;
using Erp.SharedKernel.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Erp.Seeder;

/// <summary>The modules composed as in Erp.Api, without HTTP. The outbox processors run while the host is started.</summary>
internal static class SeederHost
{
    /// <param name="settings">Added last, e.g. a test database's connection string.</param>
    /// <param name="clock">The modules' time; the system clock unless the caller simulates one.</param>
    public static IHost Build(IReadOnlyDictionary<string, string?>? settings = null, IClock? clock = null)
    {
        // appsettings.json is read from the build output, wherever the seeder is started from.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });

        // Registration signs the administrator in; the seeder discards those tokens, so any fresh key will do.
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:Jwt:SigningKey"] = RandomNumberGenerator.GetHexString(64),
        });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.Services.AddSingleton(clock ?? new SystemClock(BiHLocale.TimeZone));
        builder.Services.AddSingleton<ITaxIdentifierRules, BiHTaxIdentifierRules>();
        builder.Services.AddScoped<IVatCalculator, BiHVatCalculator>();
        builder.Services.AddIdentityModule(builder.Configuration, [.. CorePermissions.All, .. WarehousePermissions.All, .. PurchasingPermissions.All, .. SalesPermissions.All]);
        builder.Services.AddCoreModule(builder.Configuration);
        builder.Services.AddWarehouseModule(builder.Configuration);
        builder.Services.AddPurchasingModule(builder.Configuration);
        builder.Services.AddSalesModule(builder.Configuration);
        return builder.Build();
    }
}
