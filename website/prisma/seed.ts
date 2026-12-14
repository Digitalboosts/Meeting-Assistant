import { PrismaClient } from "@prisma/client";
import bcrypt from "bcryptjs";

const db = new PrismaClient();

async function main() {
  const email = (process.env.SEED_ADMIN_EMAIL || "admin@example.com").toLowerCase();
  const password = process.env.SEED_ADMIN_PASSWORD || "admin12345";

  const admin = await db.user.upsert({
    where: { email },
    update: { role: "ADMIN" },
    create: { email, name: "Super Admin", role: "ADMIN", passwordHash: await bcrypt.hash(password, 10) },
  });
  await db.subscription.upsert({
    where: { userId: admin.id },
    create: { userId: admin.id, tier: "FREE", status: "ACTIVE" },
    update: {},
  });
  await db.userConfig.upsert({ where: { userId: admin.id }, create: { userId: admin.id }, update: {} });
  console.log(`✔ Admin ready: ${email}`);

  // A few demo accounts so the admin console has something to show in dev.
  if (process.env.NODE_ENV !== "production") {
    const demo = [
      { email: "asha@example.com", name: "Asha Rao", tier: "MONTHLY", status: "ACTIVE" },
      { email: "vik@example.com", name: "Vikram S", tier: "YEARLY", status: "ACTIVE" },
      { email: "neha@example.com", name: "Neha K", tier: "FREE", status: "TRIAL" },
      { email: "sam@example.com", name: "Sam P", tier: "MONTHLY", status: "CANCELLED" },
    ] as const;
    const today = new Date().toISOString().slice(0, 10);
    for (const d of demo) {
      const u = await db.user.upsert({
        where: { email: d.email },
        update: {},
        create: { email: d.email, name: d.name, passwordHash: await bcrypt.hash("demo12345", 10) },
      });
      await db.subscription.upsert({
        where: { userId: u.id },
        create: {
          userId: u.id,
          tier: d.tier,
          status: d.status,
          currentPeriodEnd: d.status === "ACTIVE" ? new Date(Date.now() + 25 * 864e5) : null,
        },
        update: { tier: d.tier, status: d.status },
      });
      await db.usageRecord.upsert({
        where: { userId_day: { userId: u.id, day: today } },
        create: { userId: u.id, day: today, answerCount: Math.floor(Math.random() * 40), transcriptionSeconds: Math.random() * 3600 },
        update: {},
      });
    }
    // One demo captured payment so revenue is non-zero.
    await db.payment.upsert({
      where: { razorpayPaymentId: "pay_demo_0001" },
      create: { razorpayPaymentId: "pay_demo_0001", amount: 49900, currency: "INR", status: "captured" },
      update: {},
    });
    console.log("✔ Demo users + usage seeded (dev only)");
  }
}

main()
  .then(() => db.$disconnect())
  .catch(async (e) => {
    console.error(e);
    await db.$disconnect();
    process.exit(1);
  });
