using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Reviews.Domain.Entities;

namespace Reviews.Infrastructure.Persistence;

public class MongoDbOptions
{
    public const string Section = "MongoDb";
    public string ConnectionString { get; set; } = "";
    public string DatabaseName { get; set; } = "ReviewsDb";
    public bool SeedOnStartup { get; set; } = true;
}

public class MongoDbContext
{
    public MongoDbContext(IOptions<MongoDbOptions> options)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ConnectionString)) throw new InvalidOperationException("MongoDb:ConnectionString не задано");
        var settings = MongoClientSettings.FromConnectionString(o.ConnectionString);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);   // недоступна БД → швидкий 503, а не зависання
        settings.ClusterConfigurator = cb => cb.Subscribe(new MongoDB.Driver.Core.Extensions.DiagnosticSources.DiagnosticsActivityEventSubscriber(new() { CaptureCommandText = true }));   // spans MongoDB у trace (Лаб. 05)
        Client = new MongoClient(settings);
        Database = Client.GetDatabase(o.DatabaseName);
    }

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }
    public IMongoCollection<Review> Reviews => Database.GetCollection<Review>("reviews");
    public IMongoCollection<ReviewerProfile> Users => Database.GetCollection<ReviewerProfile>("users");
}
