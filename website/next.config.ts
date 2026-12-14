import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  reactStrictMode: true,
  // These run only on the server; let Node load them from node_modules at runtime
  // instead of bundling (pdfjs/mammoth/razorpay don't bundle cleanly otherwise).
  serverExternalPackages: ["pdfjs-dist", "mammoth", "razorpay", "@prisma/client"],
};

export default nextConfig;
