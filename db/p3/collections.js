// Проєкт №3 · контекст Reviews · MongoDB (запуск: mongosh "mongodb://localhost:27017/ReviewsDb" collections.js)
// Колекції: reviews (embedding: comments[], productSnapshot), users (referencing з reviews.userId),
// productRatings (гібрид: денормалізований агрегат + масив останніх відгуків-посилань)
const db = db.getSiblingDB("ReviewsDb");

if (!db.getCollectionNames().includes("users")) {
  db.createCollection("users", { validator: { $jsonSchema: {
    bsonType: "object", required: ["_id", "displayName"],
    properties: { displayName: { bsonType: "string" }, customerId: { bsonType: ["long", "int"] } } } } });
}
if (!db.getCollectionNames().includes("reviews")) {
  db.createCollection("reviews", { validator: { $jsonSchema: {
    bsonType: "object", required: ["productId", "userId", "rating", "createdAt"],
    properties: {
      productId: { bsonType: ["long", "int"], description: "Id товару з Catalog (без FK між базами)" },
      userId: { bsonType: "objectId" },
      rating: { bsonType: "int", minimum: 1, maximum: 5 },
      productSnapshot: { bsonType: "object", description: "дубль назви товару з Catalog (знімок)" },
      comments: { bsonType: "array" } } } } });
}
if (!db.getCollectionNames().includes("productRatings")) db.createCollection("productRatings");

db.reviews.createIndex({ productId: 1, createdAt: -1 });           // відгуки товару, новіші першими
db.reviews.createIndex({ userId: 1, productId: 1 }, { unique: true }); // один відгук користувача на товар
db.users.createIndex({ customerId: 1 }, { unique: true, sparse: true });
