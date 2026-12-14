using Microsoft.Extensions.DependencyInjection;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;
using MyGym.Infrastructure.Rest;

namespace MyGym.Infrastructure;

public sealed record DataConfiguration(DataMode Mode, string AppDataDirectory, Uri? Endpoint = null);

public static class DependencyInjection
{
    public static IServiceCollection AddMyGymData(this IServiceCollection services, DataConfiguration configuration)
    {
        services.AddSingleton(configuration);
        if (configuration.Mode == DataMode.DemoLocal)
        {
            services.AddSingleton<DemoClock>();
            services.AddSingleton<TimeProvider>(provider => provider.GetRequiredService<DemoClock>());
            services.AddSingleton<DemoFaults>();
            services.AddSingleton(provider => new SqliteDatabase(Path.Combine(configuration.AppDataDirectory, "demo", "mygym.db"),
                true, DemoSeed.Create(provider.GetRequiredService<TimeProvider>())));
            services.AddSingleton<DemoService>();
            services.AddSingleton<IDemoTools>(provider => provider.GetRequiredService<DemoService>());
            services.AddSingleton<IEntrySimulation>(provider => provider.GetRequiredService<DemoService>());
            AddPorts<DemoService>(services);
        }
        else
        {
            var localApi = configuration.Mode == DataMode.LocalApi;
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(new SqliteDatabase(Path.Combine(configuration.AppDataDirectory,
                localApi ? "local-api" : "rest", "drafts.db")));
            services.AddSingleton(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
                { Timeout = TimeSpan.FromSeconds(12) });
            services.AddSingleton(provider => new ApiClient(provider.GetRequiredService<HttpClient>(),
                provider.GetRequiredService<ITokenStore>(), configuration.Endpoint, allowLoopbackHttp: localApi));
            services.AddSingleton(provider => new RestService(provider.GetRequiredService<ApiClient>(),
                provider.GetRequiredService<ITokenStore>(), simulateProviders: localApi));
            services.AddSingleton<ISocialSignInService>(provider => provider.GetRequiredService<RestService>());
            if (localApi)
                services.AddSingleton<IEntrySimulation>(provider => provider.GetRequiredService<RestService>());
            AddPorts<RestService>(services);
        }
        services.AddSingleton<IDataStartup>(provider => provider.GetRequiredService<SqliteDatabase>());
        services.AddSingleton<IWorkoutDraftStore>(provider => new DraftStore(provider.GetRequiredService<SqliteDatabase>(),
            provider.GetRequiredService<IIdentityService>(), configuration.Mode));
        services.AddSingleton<WorkoutRuntime>();
        return services;
    }

    private static void AddPorts<T>(IServiceCollection services) where T : class, IIdentityService, IGymContextService,
        IMembershipService, IVisitService, IBookingService, ICatalogService, ICatalogAdminService, IPlanService,
        IWorkoutService, ICoachingService, IDelegatedGymService, INotificationService
    {
        services.AddSingleton<IIdentityService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IGymContextService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IMembershipService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IVisitService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IBookingService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<ICatalogService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<ICatalogAdminService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IPlanService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IWorkoutService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<ICoachingService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<IDelegatedGymService>(provider => provider.GetRequiredService<T>());
        services.AddSingleton<INotificationService>(provider => provider.GetRequiredService<T>());
    }
}
