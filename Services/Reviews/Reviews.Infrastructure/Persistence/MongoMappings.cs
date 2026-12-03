using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using Reviews.Domain.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;

namespace Reviews.Infrastructure.Persistence;

/// <summary>BSON-мапінг без атрибутів у домені. Реєструється один раз при старті, до першого звернення до БД.</summary>
public static class MongoMappings
{
    private static int _registered;

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;

        // сутності мають лише приватні конструктори без параметрів → прибираємо ImmutableTypeClassMapConvention,
        // інакше драйвер обере публічний конструктор з параметрами як creator
        var defaults = new ConventionPack();
        defaults.AddRange(DefaultConventionPack.Instance.Conventions.Where(c => c is not ImmutableTypeClassMapConvention));
        ConventionRegistry.Remove("__defaults__");
        ConventionRegistry.Register("__defaults__", defaults, _ => true);

        ConventionRegistry.Register("reviews-conventions", new ConventionPack
        {
            new CamelCaseElementNameConvention(),          // camelCase, як у документах з Лаб. 01
            new IgnoreExtraElementsConvention(true),       // гнучка схема
            new EnumRepresentationConvention(BsonType.String)
        }, _ => true);

        BsonSerializer.TryRegisterSerializer(new DecimalSerializer(BsonType.Decimal128));
        BsonSerializer.TryRegisterSerializer(new DateTimeSerializer(DateTimeKind.Utc));

        BsonClassMap.TryRegisterClassMap<BaseEntity>(cm =>
        {
            cm.AutoMap();
            cm.MapIdMember(e => e.Id);
            cm.SetIsRootClass(false);
        });

        BsonClassMap.TryRegisterClassMap<Review>(cm =>
        {
            cm.AutoMap();
            cm.UnmapMember(r => r.Comments);                                        // публічна read-only обгортка
            cm.MapField("_comments").SetElementName("comments");                    // приватне поле
            cm.MapMember(r => r.Product).SetElementName("productSnapshot");
            cm.MapMember(r => r.Rating).SetSerializer(new RatingSerializer());      // VO ↔ число 1–5
        });

        BsonClassMap.TryRegisterClassMap<Comment>(cm => { cm.AutoMap(); cm.MapIdMember(c => c.Id); });
        BsonClassMap.TryRegisterClassMap<ReviewerProfile>(cm => cm.AutoMap());

        // незмінні Value Objects створюються через конструктор (з валідацією)
        BsonClassMap.TryRegisterClassMap<Author>(cm =>
        {
            cm.MapProperty(a => a.UserId).SetElementName("userId");
            cm.MapProperty(a => a.DisplayName).SetElementName("displayName");
            cm.MapCreator(a => new Author(a.UserId, a.DisplayName));
        });
        BsonClassMap.TryRegisterClassMap<ProductSnapshot>(cm =>
        {
            cm.MapProperty(p => p.Name).SetElementName("name");
            cm.MapProperty(p => p.Price).SetElementName("price");
            cm.MapCreator(p => new ProductSnapshot(p.Name, p.Price));
        });
    }

    /// <summary>Rating зберігається як число (поле rating у reviews), а не вкладений документ.</summary>
    private sealed class RatingSerializer : SerializerBase<Rating>
    {
        public override Rating Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
            => new(context.Reader.ReadInt32());

        public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, Rating value)
            => context.Writer.WriteInt32(value.Value);
    }
}
