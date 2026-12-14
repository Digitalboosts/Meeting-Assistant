import AuthForm from "@/components/app/AuthForm";

export const metadata = { title: "Create account | Meeting Assistant" };

export default function SignupPage() {
  return <AuthForm mode="signup" />;
}
