using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reviews.Application.Common.Interfaces;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.Seeding;

namespace Reviews.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        MongoMappings.Register();   // один раз, до першого звернення до БД

        services.Configure<MongoDbOptions>(config.GetSection(MongoDbOptions.Section));
        // Aspire передає рядок підключення як ConnectionStrings:ReviewsDb — він має пріоритет
        services.PostConfigure<MongoDbOptions>(o =>
        {
            var cs = config.GetConnectionString("ReviewsDb");
            if (!string.IsNullOrWhiteSpace(cs)) o.ConnectionString = cs;
        });

        services.AddSingleton<MongoDbContext>();               // MongoClient — потокобезпечний, один на застосунок
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IReviewerRepository, ReviewerRepository>();
        services.AddScoped<IReviewQueries, ReviewQueries>();
        services.AddScoped<IndexCreationService>();
        services.AddScoped<IDataSeeder, ReviewSeeder>();
        return services;
    }
}
