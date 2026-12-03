// Проєкт №3 · seed (ідемпотентно: upsert за природними ключами)
const db = db.getSiblingDB("ReviewsDb");
const ivan = db.users.findOneAndUpdate({ customerId: NumberLong(1) },
  { $setOnInsert: { displayName: "Іван П.", customerId: NumberLong(1), joinedAt: new Date() } },
  { upsert: true, returnDocument: "after" });
const conor = db.users.findOneAndUpdate({ customerId: NumberLong(2) },
  { $setOnInsert: { displayName: "Conor O'Brien", customerId: NumberLong(2), country: "IE" } }, // інший набір полів
  { upsert: true, returnDocument: "after" });

db.reviews.updateOne({ userId: ivan._id, productId: NumberLong(1) }, { $setOnInsert: {
  rating: 5, text: "Чудовий ноутбук", createdAt: new Date(),
  productSnapshot: { name: "Ноутбук", price: 32000 },
  comments: [{ author: "Conor O'Brien", text: "Згоден!", at: new Date() }] } }, { upsert: true });
db.reviews.updateOne({ userId: conor._id, productId: NumberLong(1) }, { $setOnInsert: {
  rating: 4, text: "Good value", createdAt: new Date(), productSnapshot: { name: "Ноутбук", price: 32000 },
  pros: ["screen"], comments: [] } }, { upsert: true });

const last = db.reviews.find({ productId: NumberLong(1) }).sort({ createdAt: -1 }).limit(5).map(r => r._id);
db.productRatings.updateOne({ _id: NumberLong(1) }, { $set: {
  productName: "Ноутбук", reviewsCount: db.reviews.countDocuments({ productId: NumberLong(1) }),
  average: db.reviews.aggregate([{ $match: { productId: NumberLong(1) } }, { $group: { _id: null, a: { $avg: "$rating" } } }]).toArray()[0].a,
  lastReviewIds: last } }, { upsert: true });
