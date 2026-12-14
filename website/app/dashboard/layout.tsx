import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import Shell from "@/components/app/Shell";

export default async function DashboardLayout({ children }: { children: React.ReactNode }) {
  const user = await getCurrentUser();
  if (!user) redirect("/login");
  return (
    <Shell section="dashboard" user={{ name: user.name, email: user.email, role: user.role }}>
      {children}
    </Shell>
  );
}
