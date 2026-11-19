import { Nav } from "@/components/Nav";
import { Hero } from "@/components/Hero";
import { HowItWorks } from "@/components/HowItWorks";
import { Features } from "@/components/Features";
import { UseCases } from "@/components/UseCases";
import { Stealth } from "@/components/Stealth";
import { Privacy, Shortcuts } from "@/components/Privacy";
import { Pricing } from "@/components/Pricing";
import { FAQ, FinalCTA, Footer, GetStarted } from "@/components/GetStarted";
import { ScrollProgress } from "@/components/ui";

export default function Home() {
  return (
    <div className="overflow-x-clip">
      <ScrollProgress />
      <Nav />
      <main>
        <Hero />
        <HowItWorks />
        <Features />
        <UseCases />
        <Stealth />
        <Shortcuts />
        <Privacy />
        <Pricing />
        <GetStarted />
        <FAQ />
        <FinalCTA />
      </main>
      <Footer />
    </div>
  );
}
