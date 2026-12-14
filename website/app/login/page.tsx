import AuthForm from "@/components/app/AuthForm";

export const metadata = { title: "Sign in | Meeting Assistant" };

export default function LoginPage() {
  return <AuthForm mode="login" />;
}
