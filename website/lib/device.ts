import "server-only";
import { randomBytes, createHash } from "node:crypto";
import { db } from "./db";
import type { Subscription, User } from "@prisma/client";

function sha256(s: string): string {
  return createHash("sha256").update(s).digest("hex");
}

/** Mint a new opaque device token. The raw value is returned ONCE; we store only its hash. */
export async function issueDeviceToken(userId: string, label = "Desktop app"): Promise<string> {
  const raw = "ma_" + randomBytes(32).toString("base64url");
  await db.deviceToken.create({ data: { userId, label, tokenHash: sha256(raw) } });
  return raw;
}

export interface DeviceAuth {
  user: User;
  subscription: Subscription | null;
}

/** Resolve a bearer token from the desktop app to its user. Returns null if invalid/revoked. */
export async function verifyDeviceToken(raw: string | null | undefined): Promise<DeviceAuth | null> {
  if (!raw) return null;
  const rec = await db.deviceToken.findUnique({
    where: { tokenHash: sha256(raw) },
    include: { user: { include: { subscription: true } } },
  });
  if (!rec || rec.revoked) return null;
  // Best-effort touch; don't block the request on it.
  db.deviceToken.update({ where: { id: rec.id }, data: { lastSeenAt: new Date() } }).catch(() => {});
  const { subscription, ...user } = rec.user;
  return { user: user as User, subscription: subscription ?? null };
}

/** Parse "Authorization: Bearer <token>". */
export function bearer(req: Request): string | null {
  const h = req.headers.get("authorization") || "";
  const m = /^Bearer\s+(.+)$/i.exec(h.trim());
  return m ? m[1] : null;
}
