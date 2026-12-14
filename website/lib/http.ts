import { NextResponse } from "next/server";
import { AuthError } from "./auth";

export function json(data: unknown, status = 200) {
  return NextResponse.json(data, { status });
}
export function fail(message: string, status = 400) {
  return NextResponse.json({ error: message }, { status });
}

/** Wrap a route handler so thrown AuthErrors become clean 401/403 responses. */
export function handle<T extends (...a: any[]) => Promise<Response>>(fn: T): T {
  return (async (...args: any[]) => {
    try {
      return await fn(...args);
    } catch (e) {
      if (e instanceof AuthError) return fail(e.message, e.status);
      console.error("route error:", e);
      return fail("Something went wrong.", 500);
    }
  }) as T;
}
